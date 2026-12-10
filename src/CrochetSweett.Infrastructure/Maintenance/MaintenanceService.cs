using CrochetSweett.Application.Maintenance;
using CrochetSweett.Application.Payments;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Maintenance;

/// <summary>
/// Sıra önemli: önce bekleyen ödemeler sağlayıcıya sorulur (sonradan onaylanan bir ödeme iptal edilmesin), sonra
/// ödenmemiş eski siparişler iptal edilir, en son terk edilmiş sepetler silinir.
/// </summary>
internal sealed partial class MaintenanceService(
    AppDbContext db,
    IPaymentService payments,
    ICartService carts,
    TimeProvider time,
    ILogger<MaintenanceService> logger) : IMaintenanceService
{
    /// <summary>Sepet çerezinin ömrüyle aynı: bu süre dokunulmayan sepet zaten müşteriye ulaşamaz.</summary>
    public static readonly TimeSpan CartRetention = TimeSpan.FromDays(30);

    /// <summary>Bu süre ödenmeyen sipariş iptal edilir (müşteri sipariş sayfasından o zamana kadar tekrar ödeyebilir).</summary>
    public static readonly TimeSpan UnpaidOrderLifetime = TimeSpan.FromDays(3);

    private const int CancelBatch = 200;

    public async Task<MaintenanceReport> RunAsync(CancellationToken cancellationToken = default)
    {
        var reconciliation = await payments.ReconcilePendingAsync(cancellationToken);
        var cancelled = await CancelUnpaidOrdersAsync(cancellationToken);
        var cartsDeleted = await carts.PurgeAbandonedAsync(time.GetUtcNow() - CartRetention, cancellationToken);

        var report = new MaintenanceReport(cartsDeleted, reconciliation.Confirmed, reconciliation.Failed, reconciliation.Unresolved, cancelled);
        LogReport(logger, report.CartsDeleted, report.PaymentsConfirmed, report.PaymentsFailed, report.PaymentsUnresolved, report.OrdersCancelled);
        return report;
    }

    private async Task<int> CancelUnpaidOrdersAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var placedBefore = now - UnpaidOrderLifetime;

        // Sonucu belli olmayan (bekleyen) ödeme denemesi olan sipariş iptal edilmez: para çekilmiş olabilir.
        db.ChangeTracker.Clear();
        var orders = await db.Orders
            .Where(o => o.Status == OrderStatus.PendingPayment
                && o.CreatedAt < placedBefore
                && !o.Payments.Any(p => p.Status == PaymentStatus.Pending))
            .OrderBy(o => o.CreatedAt)
            .Take(CancelBatch)
            .ToListAsync(cancellationToken);

        var cancelled = 0;
        foreach (var order in orders)
        {
            order.ChangeStatus(OrderStatus.Cancelled, now, "Ödeme yapılmadığı için otomatik iptal edildi.");
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                cancelled++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Bu arada değişti (ör. müşteri tam şimdi ödedi): bu sefer atla.
                db.Entry(order).State = EntityState.Detached;
            }
        }

        return cancelled;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Bakım: {CartsDeleted} sepet silindi, {Confirmed} ödeme onaylandı, {Failed} ödeme başarısız, {Unresolved} ödeme belirsiz, {Cancelled} sipariş iptal edildi.")]
    private static partial void LogReport(ILogger logger, int cartsDeleted, int confirmed, int failed, int unresolved, int cancelled);
}
