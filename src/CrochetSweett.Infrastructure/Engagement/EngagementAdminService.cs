using CrochetSweett.Application.Common;
using CrochetSweett.Application.Engagement;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Engagement;

internal sealed class EngagementAdminService(AppDbContext db, CustomerPhotoUploader photos, AccessKeyProtector keys, TimeProvider time) : IEngagementAdminService
{
    private const int SummaryLength = 120;

    public async Task<EngagementCounts> CountsAsync(CancellationToken cancellationToken = default)
    {
        var messages = await db.ContactMessages.CountAsync(m => m.HandledAt == null, cancellationToken);
        var open = await db.CustomRequests.CountAsync(r => r.Status != CustomRequestStatus.Closed, cancellationToken);
        var fresh = await db.CustomRequests.CountAsync(r => r.Status == CustomRequestStatus.New, cancellationToken);
        var reviews = await db.ProductReviews.CountAsync(r => r.Status == ReviewStatus.Pending, cancellationToken);
        return new EngagementCounts(messages, open, fresh, reviews);
    }

    // ---- Mesajlar

    public async Task<IReadOnlyList<ContactMessageView>> ListMessagesAsync(bool handled, CancellationToken cancellationToken = default)
    {
        var query = db.ContactMessages.AsNoTracking();
        query = handled ? query.Where(m => m.HandledAt != null) : query.Where(m => m.HandledAt == null);
        var items = await query.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(200).ToListAsync(cancellationToken);
        return [.. items.Select(ToView)];
    }

    public async Task<ContactMessageView?> GetMessageAsync(int id, CancellationToken cancellationToken = default)
    {
        var message = await db.ContactMessages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        return message is null ? null : ToView(message);
    }

    public async Task<OperationResult> SetMessageHandledAsync(int id, bool handled, CancellationToken cancellationToken = default)
    {
        var message = await db.ContactMessages.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (message is null)
        {
            return OperationResult.NotFound();
        }

        message.MarkHandled(handled, time.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(id);
    }

    // ---- Özel sipariş talepleri

    public async Task<IReadOnlyList<CustomRequestListItem>> ListRequestsAsync(CustomRequestFilter filter, CancellationToken cancellationToken = default)
    {
        var query = db.CustomRequests.AsNoTracking();
        query = filter switch
        {
            CustomRequestFilter.Open => query.Where(r => r.Status != CustomRequestStatus.Closed),
            CustomRequestFilter.Closed => query.Where(r => r.Status == CustomRequestStatus.Closed),
            _ => query,
        };

        var rows = await query
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Take(200)
            .Select(r => new { r.Id, r.Number, r.Name, r.CountryCode, r.Description, r.Status, PhotoCount = r.Photos.Count, r.CreatedAt })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => new CustomRequestListItem(r.Id, r.Number, r.Name, r.CountryCode, Shorten(r.Description), r.Status, r.PhotoCount, r.CreatedAt))];
    }

    public async Task<CustomRequestDetail?> GetRequestAsync(int id, CancellationToken cancellationToken = default)
    {
        var r = await db.CustomRequests.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (r is null)
        {
            return null;
        }

        // İptal edilmiş (eski) teklif siparişi gösterilmez.
        var orderNumber = r.OrderId is { } orderId
            ? await db.Orders.AsNoTracking().Where(o => o.Id == orderId && o.Status != OrderStatus.Cancelled).Select(o => o.Number).FirstOrDefaultAsync(cancellationToken)
            : null;

        return new CustomRequestDetail(
            r.Id, r.Number, r.Name, r.Email, r.Phone, r.CountryCode, r.Culture, r.ProductId, r.ProductName,
            r.Description, r.Colors, r.Size, r.Budget, r.NeededBy, r.Status, r.SellerNote,
            [.. r.Photos.OrderBy(p => p.SortOrder).Select(photos.View)],
            r.CreatedAt,
            RowVersions.Encode(db.Entry(r)))
        {
            QuotePrice = r.QuotePrice,
            QuoteProductionDays = r.QuoteProductionDays,
            QuoteMessage = r.QuoteMessage,
            QuotedAt = r.QuotedAt,
            QuoteKey = keys.TryUnprotect(r.ProtectedQuoteToken),
            IsQuotePaid = r.IsQuotePaid,
            OrderId = r.OrderId,
            OrderNumber = orderNumber,
        };
    }

    public async Task<OperationResult> SaveQuoteAsync(int id, QuoteInput input, string? version, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Amount is not { } amount)
        {
            return OperationResult.Fail("Amount", "Fiyatı yazın.");
        }

        if (amount <= 0 || amount > 1_000_000 || decimal.Round(amount, Money.Decimals) != amount)
        {
            return OperationResult.Fail("Amount", "Fiyat sıfırdan büyük olmalı ve en fazla 2 ondalık içermeli.");
        }

        if (input.ProductionDays is not { } days)
        {
            return OperationResult.Fail("ProductionDays", "Hazırlama süresini (gün) yazın.");
        }

        if (!Enum.IsDefined(input.Currency))
        {
            return OperationResult.Fail("Currency", "Para birimini seçin.");
        }

        var request = await db.CustomRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(request), version))
        {
            return OperationResult.Conflict();
        }

        var now = time.GetUtcNow();
        try
        {
            var token = request.SetQuote(new Money(amount, input.Currency), days, input.Message, now);
            if (token is not null)
            {
                request.KeepProtectedQuoteToken(keys.Protect(token));
            }
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }

        // Müşteri eski teklifle sipariş açıp ödemediyse o sipariş eski fiyatla ödenmesin: iptal edilir, müşteri bağlantıdan
        // yenisini açar. Ödeme denemesi sürüyorsa dokunulmaz (para çekilmiş olabilir).
        if (request.OrderId is { } linkedId)
        {
            var linked = await db.Orders.Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == linkedId, cancellationToken);
            if (linked?.Status == OrderStatus.PendingPayment && !linked.Payments.Any(p => p.Status == PaymentStatus.Pending))
            {
                linked.ChangeStatus(OrderStatus.Cancelled, now, "Teklif güncellendi; eski teklifle açılan ödenmemiş sipariş iptal edildi.");
            }
        }

        if (input.Notify)
        {
            db.Enqueue(EmailKind.CustomQuoteReady, request.Id, request.Culture, request.Email, now);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult.Conflict();
        }

        return OperationResult.Success(id);
    }

    public async Task<OperationResult> UpdateRequestAsync(int id, CustomRequestStatus status, string? sellerNote, string? version, CancellationToken cancellationToken = default)
    {
        var request = await db.CustomRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(request), version))
        {
            return OperationResult.Conflict();
        }

        try
        {
            request.UpdateBySeller(status, sellerNote);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail("SellerNote", ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult.Conflict();
        }

        return OperationResult.Success(id);
    }

    // ---- Yorumlar

    public async Task<IReadOnlyList<ReviewAdminItem>> ListReviewsAsync(ReviewStatus status, CancellationToken cancellationToken = default)
    {
        var reviews = await db.ProductReviews.AsNoTracking()
            .Where(r => r.Status == status)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Take(200)
            .ToListAsync(cancellationToken);

        var productIds = reviews.Select(r => r.ProductId).Distinct().ToList();
        var orderIds = reviews.Select(r => r.OrderId).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .Select(p => new { p.Id, Name = p.Name.Tr }).ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var orders = await db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Number }).ToDictionaryAsync(o => o.Id, o => o.Number, cancellationToken);

        return [.. reviews.Select(r => new ReviewAdminItem(
            r.Id,
            r.ProductId,
            products.GetValueOrDefault(r.ProductId) ?? "(silinmiş ürün)",
            orders.GetValueOrDefault(r.OrderId) ?? string.Empty,
            r.Rating,
            r.AuthorName,
            r.CountryCode,
            r.Body,
            r.Culture,
            r.Status,
            r.SellerReply,
            [.. r.Photos.OrderBy(p => p.SortOrder).Select(photos.View)],
            r.CreatedAt))];
    }

    public Task<OperationResult> ApproveReviewAsync(int id, CancellationToken cancellationToken = default) =>
        MutateReviewAsync(id, r => r.Approve(time.GetUtcNow()), cancellationToken);

    public Task<OperationResult> RejectReviewAsync(int id, CancellationToken cancellationToken = default) =>
        MutateReviewAsync(id, r => r.Reject(), cancellationToken);

    public Task<OperationResult> ReplyToReviewAsync(int id, string? reply, CancellationToken cancellationToken = default) =>
        MutateReviewAsync(id, r => r.Reply(reply), cancellationToken);

    public async Task<OperationResult> DeleteReviewAsync(int id, CancellationToken cancellationToken = default)
    {
        var review = await db.ProductReviews.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (review is null)
        {
            return OperationResult.NotFound();
        }

        var stored = review.Photos.ToList();
        db.ProductReviews.Remove(review);
        await db.SaveChangesAsync(cancellationToken);
        await photos.DeleteAsync(stored);
        return OperationResult.Success(id);
    }

    private async Task<OperationResult> MutateReviewAsync(int id, Action<ProductReview> change, CancellationToken cancellationToken)
    {
        var review = await db.ProductReviews.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (review is null)
        {
            return OperationResult.NotFound();
        }

        try
        {
            change(review);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail("Reply", ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
        return OperationResult.Success(id);
    }

    private static ContactMessageView ToView(ContactMessage m) =>
        new(m.Id, m.Name, m.Email, m.OrderNumber, m.Message, m.Culture, m.CreatedAt, m.HandledAt);

    private static string Shorten(string text)
    {
        var flat = text.ReplaceLineEndings(" ");
        return flat.Length <= SummaryLength ? flat : string.Concat(flat.AsSpan(0, SummaryLength).TrimEnd(), "…");
    }
}
