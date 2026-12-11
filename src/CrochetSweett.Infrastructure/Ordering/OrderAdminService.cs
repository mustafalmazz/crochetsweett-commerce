using CrochetSweett.Application.Common;
using CrochetSweett.Application.Images;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Application.Ordering;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Ordering;

internal sealed class OrderAdminService(AppDbContext db, IImageService images, TimeProvider time) : IOrderAdminService
{
    private const int ListLimit = 200;

    private static readonly OrderStatus[] ToPrepare = [OrderStatus.Paid, OrderStatus.InProduction];
    private static readonly OrderStatus[] Closed = [OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Refunded];

    public async Task<IReadOnlyList<OrderListItem>> ListAsync(OrderFilter filter, CancellationToken cancellationToken = default)
    {
        var query = db.Orders.AsNoTracking();
        query = filter switch
        {
            OrderFilter.ToPrepare => query.Where(o => ToPrepare.Contains(o.Status)),
            OrderFilter.Shipped => query.Where(o => o.Status == OrderStatus.Shipped),
            OrderFilter.PendingPayment => query.Where(o => o.Status == OrderStatus.PendingPayment),
            OrderFilter.Closed => query.Where(o => Closed.Contains(o.Status)),
            _ => query,
        };

        // Hazırlanacaklarda en eski sipariş üstte (önce o yapılır); diğerlerinde en yeni üstte.
        query = filter == OrderFilter.ToPrepare ? query.OrderBy(o => o.CreatedAt) : query.OrderByDescending(o => o.CreatedAt);

        var rows = await query
            .Take(ListLimit)
            .Select(o => new
            {
                o.Id,
                o.Number,
                o.CreatedAt,
                o.Status,
                o.ShippingAddress.FullName,
                o.ShippingAddress.CountryCode,
                ItemCount = o.Lines.Sum(l => l.Quantity),
                o.Total,
                o.Currency,
                ProductionDaysMax = o.Lines.Max(l => (int?)l.ProductionDaysMax) ?? 0,
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => new OrderListItem(r.Id, r.Number, r.CreatedAt, r.Status, r.FullName, r.CountryCode, r.ItemCount, new Money(r.Total, r.Currency), r.ProductionDaysMax))];
    }

    public async Task<OrderCounts> CountsAsync(CancellationToken cancellationToken = default)
    {
        var counts = await db.Orders.AsNoTracking()
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int Count(params OrderStatus[] statuses) => counts.Where(c => statuses.Contains(c.Status)).Sum(c => c.Count);
        return new OrderCounts(Count(ToPrepare), Count(OrderStatus.Shipped), Count(OrderStatus.PendingPayment));
    }

    public async Task<OrderAdminDetail?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        db.ChangeTracker.Clear(); // başarısız POST sonrası yeniden çizimde kaydedilmemiş değişiklik görünmesin
        var order = await LoadAsync(id, cancellationToken);
        if (order is null)
        {
            return null;
        }

        var currency = order.Currency;
        return new OrderAdminDetail(
            order.Id,
            order.Number,
            RowVersions.Encode(db.Entry(order)),
            order.CreatedAt,
            order.Status,
            order.NextStatuses,
            order.Culture,
            order.Email,
            order.ShippingAddress,
            order.CustomerNote,
            order.Carrier,
            order.TrackingNumber,
            [.. order.Lines.OrderBy(l => l.Id).Select(l => new OrderAdminLine(
                l.ProductId,
                l.ProductName,
                l.OptionsText,
                l.ImagePublicId is null ? null : images.GetUrl(l.ImagePublicId, ImageSize.Thumb),
                l.Quantity,
                new Money(l.UnitPrice, currency),
                new Money(l.UnitPrice, currency) * l.Quantity))],
            order.SubtotalMoney,
            order.ShippingMoney,
            order.TotalMoney,
            order.ProductionDaysMax,
            [.. order.StatusChanges.OrderBy(c => c.At).ThenBy(c => c.Id).Select(c => new OrderStatusChangeView(c.From, c.To, c.At, c.Note))],
            [.. order.Payments.OrderBy(p => p.Id).Select(p => new PaymentView(p.Provider, p.Status, new Money(p.Amount, p.Currency), p.ProviderPaymentId, p.CreatedAt))]);
    }

    public Task<OperationResult> ChangeStatusAsync(int id, OrderStatus target, string? note, string? version, CancellationToken cancellationToken = default)
    {
        if (target == OrderStatus.Shipped)
        {
            return Task.FromResult(OperationResult.Fail("Kargoya verildi için kargo firması ve takip numarası girin."));
        }

        if (target == OrderStatus.Paid)
        {
            // Ödendi durumu sadece ödeme sağlayıcısının doğrulanmış onayıyla gelir, elle verilmez.
            return Task.FromResult(OperationResult.Fail("\"Ödendi\" durumu elle verilemez; ödeme onayıyla otomatik gelir."));
        }

        return MutateAsync(id, version, order =>
        {
            order.ChangeStatus(target, time.GetUtcNow(), note);
            if (target == OrderStatus.InProduction)
            {
                db.Enqueue(EmailKind.OrderInProduction, order.Id, order.Culture, order.Email, time.GetUtcNow());
            }
        }, cancellationToken);
    }

    public Task<OperationResult> MarkShippedAsync(int id, string? carrier, string? trackingNumber, string? version, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(carrier))
        {
            return Task.FromResult(OperationResult.Fail("Carrier", "Kargo firmasını yazın (ör. PTT, Yurtiçi, DHL)."));
        }

        if (string.IsNullOrWhiteSpace(trackingNumber))
        {
            return Task.FromResult(OperationResult.Fail("TrackingNumber", "Takip numarasını yazın."));
        }

        if (carrier.Trim().Length > 100 || trackingNumber.Trim().Length > 100)
        {
            return Task.FromResult(OperationResult.Fail("Kargo firması ve takip numarası en fazla 100 karakter olabilir."));
        }

        return MutateAsync(id, version, order =>
        {
            order.MarkShipped(carrier, trackingNumber, time.GetUtcNow());
            db.Enqueue(EmailKind.OrderShipped, order.Id, order.Culture, order.Email, time.GetUtcNow());
        }, cancellationToken);
    }

    private async Task<OperationResult> MutateAsync(int id, string? version, Action<Order> change, CancellationToken cancellationToken)
    {
        var order = await LoadAsync(id, cancellationToken);
        if (order is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(order), version))
        {
            return OperationResult.Conflict();
        }

        try
        {
            change(order);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult.Conflict();
        }

        return OperationResult.Success(order.Id);
    }

    private Task<Order?> LoadAsync(int id, CancellationToken cancellationToken) =>
        db.Orders
            .Include(o => o.Lines)
            .Include(o => o.StatusChanges)
            .Include(o => o.Payments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
}
