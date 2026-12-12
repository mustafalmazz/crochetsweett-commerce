using CrochetSweett.Application.Engagement;
using CrochetSweett.Application.Images;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Engagement;

/// <summary>Domain hata kodunu (Validation.*) formdaki alan adına eşler.</summary>
internal static class SubmitErrors
{
    public static SubmitResult From(DomainException ex)
    {
        var field = ex.Message switch
        {
            EngagementErrors.Name => "Name",
            EngagementErrors.Email => "Email",
            EngagementErrors.OrderNumber => "OrderNumber",
            EngagementErrors.Message => "Message",
            EngagementErrors.Description => "Description",
            EngagementErrors.Phone => "Phone",
            EngagementErrors.Rating => "Rating",
            EngagementErrors.ReviewBody => "Body",
            EngagementErrors.Photos => "Photos",
            _ => string.Empty,
        };

        // Kod değilse (beklenmeyen kural) genel hata anahtarı.
        var key = ex.Message.StartsWith("Validation.", StringComparison.Ordinal) ? ex.Message : "Validation.Generic";
        return SubmitResult.Fail(field, key);
    }
}

internal sealed class ContactService(AppDbContext db, TimeProvider time) : IContactService
{
    public async Task<SubmitResult> SubmitAsync(ContactInput input, string culture, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        ContactMessage message;
        try
        {
            message = ContactMessage.Create(input.Name, input.Email, input.OrderNumber, input.Message, culture, time.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return SubmitErrors.From(ex);
        }

        db.ContactMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);

        // Kimlik kayıttan sonra belli olur; bildirim ikinci kayıtta kuyruğa girer.
        db.EnqueueForSeller(EmailKind.SellerNewMessage, message.Id, time.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return SubmitResult.Ok();
    }
}

internal sealed class CustomRequestService(AppDbContext db, CustomerPhotoUploader uploader, TimeProvider time) : ICustomRequestService
{
    private const int NumberAttempts = 3;

    public async Task<SubmitResult> SubmitAsync(CustomRequestInput input, IReadOnlyList<UploadFile> photos, string culture, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(photos);

        // İlham ürünü: sadece yayındaki ürün; adı müşterinin dilinde kopyalanır.
        string? productName = null;
        int? productId = null;
        if (input.ProductId is { } id)
        {
            var name = await db.Products.AsNoTracking()
                .Where(p => p.Id == id && p.Status == ProductStatus.Published)
                .Select(p => culture == "tr" ? p.Name.Tr : p.Name.En)
                .FirstOrDefaultAsync(cancellationToken);
            if (name is not null)
            {
                productId = id;
                productName = name;
            }
        }

        var draft = new CustomRequestDraft(
            input.Name, input.Email, input.Phone, productId, productName, input.Description,
            input.Colors, input.Size, input.Budget, input.NeededBy,
            Application.Shopping.Countries.Find(input.CountryCode?.Trim().ToUpperInvariant())?.Code,
            culture);

        // Önce metni doğrula (fotoğraf yüklemeden): hatalı formda depoya boşuna dosya gitmesin.
        try
        {
            CustomRequest.Create(draft, [], time.GetUtcNow());
        }
        catch (DomainException ex)
        {
            return SubmitErrors.From(ex);
        }

        var (uploaded, error) = await uploader.UploadAsync(photos, cancellationToken);
        if (uploaded is null)
        {
            return SubmitResult.Fail("Photos", error ?? EngagementErrors.Photos);
        }

        var request = CustomRequest.Create(draft, uploaded, time.GetUtcNow());
        db.CustomRequests.Add(request);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                db.EnqueueForSeller(EmailKind.SellerNewCustomRequest, request.Id, time.GetUtcNow());
                await db.SaveChangesAsync(cancellationToken);
                return SubmitResult.Ok(request.Number);
            }
            catch (DbUpdateException) when (attempt < NumberAttempts)
            {
                request.RegenerateNumber(time.GetUtcNow());
            }
            catch (DbUpdateException)
            {
                await uploader.DeleteAsync(uploaded);
                throw;
            }
        }
    }
}

internal sealed class ReviewService(AppDbContext db, CustomerPhotoUploader uploader, IImageService images, TimeProvider time) : IReviewService
{
    public async Task<ProductReviewsView> ListForProductAsync(int productId, CancellationToken cancellationToken = default)
    {
        var reviews = await db.ProductReviews.AsNoTracking()
            .Where(r => r.ProductId == productId && r.Status == ReviewStatus.Approved)
            .OrderByDescending(r => r.PublishedAt).ThenByDescending(r => r.Id)
            .ToListAsync(cancellationToken);

        var distribution = new int[5];
        foreach (var review in reviews)
        {
            distribution[review.Rating - 1]++;
        }

        var summary = reviews.Count == 0 ? RatingSummary.None : new RatingSummary(reviews.Average(r => r.Rating), reviews.Count);
        return new ProductReviewsView(
            summary,
            distribution,
            [.. reviews.Select(r => new ReviewView(
                r.Id,
                r.Rating,
                r.AuthorName,
                r.CountryCode,
                r.Body,
                r.PublishedAt ?? r.CreatedAt,
                r.SellerReply,
                [.. r.Photos.OrderBy(p => p.SortOrder).Select(uploader.View)]))]);
    }

    public async Task<ReviewHighlights> ListHighlightsAsync(string culture, int take, CancellationToken cancellationToken = default)
    {
        var turkish = string.Equals(culture, "tr", StringComparison.OrdinalIgnoreCase);
        var published = db.Products.Where(p => p.Status == ProductStatus.Published).Select(p => p.Id);
        var approved = db.ProductReviews.AsNoTracking()
            .Where(r => r.Status == ReviewStatus.Approved && published.Contains(r.ProductId));

        var stats = await approved
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Average = g.Average(r => (double)r.Rating) })
            .FirstOrDefaultAsync(cancellationToken);
        if (stats is null || take <= 0)
        {
            return new ReviewHighlights(RatingSummary.None, []);
        }

        var reviews = await approved
            .Where(r => r.Rating >= 4 && r.Body != string.Empty)
            .OrderByDescending(r => r.PublishedAt).ThenByDescending(r => r.Id)
            .Take(take)
            .ToListAsync(cancellationToken);

        var productIds = reviews.Select(r => r.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .Select(p => new { p.Id, Name = turkish ? p.Name.Tr : p.Name.En, Slug = turkish ? p.Slug.Tr : p.Slug.En })
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        return new ReviewHighlights(
            new RatingSummary(stats.Average, stats.Count),
            [.. reviews
                .Where(r => products.ContainsKey(r.ProductId) && products[r.ProductId].Slug.Length > 0)
                .Select(r => new ReviewHighlight(
                    r.Rating,
                    r.AuthorName,
                    r.CountryCode,
                    r.Body,
                    products[r.ProductId].Name,
                    products[r.ProductId].Slug,
                    r.Photos.OrderBy(p => p.SortOrder).Select(uploader.View).FirstOrDefault()))]);
    }

    public async Task<IReadOnlyList<ReviewableLine>> ListReviewableAsync(string orderNumber, string? accessToken, CancellationToken cancellationToken = default)
    {
        var order = await FindOrderAsync(orderNumber, accessToken, cancellationToken);
        if (order is null)
        {
            return [];
        }

        var lineIds = order.Lines.Select(l => l.Id).ToList();
        var reviews = await db.ProductReviews.AsNoTracking()
            .Where(r => lineIds.Contains(r.OrderLineId))
            .Select(r => new { r.OrderLineId, r.Status })
            .ToListAsync(cancellationToken);

        return [.. order.Lines.OrderBy(l => l.Id).Select(line =>
        {
            var review = reviews.FirstOrDefault(r => r.OrderLineId == line.Id);
            var state = review?.Status switch
            {
                ReviewStatus.Pending => ReviewState.Pending,
                ReviewStatus.Approved => ReviewState.Published,
                ReviewStatus.Rejected => ReviewState.Closed,
                _ => StateWithoutReview(order, line),
            };
            return new ReviewableLine(line.Id, line.ProductName, line.OptionsText, line.ImagePublicId is null ? null : images.GetUrl(line.ImagePublicId, ImageSize.Thumb), state);
        })];
    }

    public async Task<SubmitResult> SubmitAsync(
        string orderNumber,
        string? accessToken,
        int orderLineId,
        ReviewInput input,
        IReadOnlyList<UploadFile> photos,
        string culture,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(photos);

        var order = await FindOrderAsync(orderNumber, accessToken, cancellationToken);
        var line = order?.Lines.FirstOrDefault(l => l.Id == orderLineId);
        if (order is null || line is null)
        {
            return SubmitResult.Fail(string.Empty, "Validation.Generic");
        }

        var alreadyReviewed = await db.ProductReviews.AnyAsync(r => r.OrderLineId == orderLineId, cancellationToken);
        if (alreadyReviewed || StateWithoutReview(order, line) != ReviewState.CanReview || line.ProductId is not { } productId)
        {
            return SubmitResult.Fail(string.Empty, "Validation.ReviewClosed");
        }

        try
        {
            ProductReview.Create(productId, order.Id, line.Id, input.Rating, input.AuthorName, input.Body, order.ShippingAddress.CountryCode, culture, []);
        }
        catch (DomainException ex)
        {
            return SubmitErrors.From(ex);
        }

        var (uploaded, error) = await uploader.UploadAsync(photos, cancellationToken);
        if (uploaded is null)
        {
            return SubmitResult.Fail("Photos", error ?? EngagementErrors.Photos);
        }

        var review = ProductReview.Create(productId, order.Id, line.Id, input.Rating, input.AuthorName, input.Body, order.ShippingAddress.CountryCode, culture, uploaded);
        db.ProductReviews.Add(review);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Aynı satıra aynı anda ikinci yorum (benzersiz index).
            await uploader.DeleteAsync(uploaded);
            return SubmitResult.Fail(string.Empty, "Validation.ReviewClosed");
        }

        db.EnqueueForSeller(EmailKind.SellerNewReview, review.Id, time.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return SubmitResult.Ok();
    }

    /// <summary>Yorum yazılmamış bir satır: kargoya verildiyse yazılabilir; ürün silindiyse ya da sipariş iptalse kapalı.</summary>
    private static ReviewState StateWithoutReview(Order order, OrderLine line) => order.Status switch
    {
        OrderStatus.Shipped or OrderStatus.Delivered => line.ProductId is null ? ReviewState.Closed : ReviewState.CanReview,
        OrderStatus.Cancelled or OrderStatus.Refunded => ReviewState.Closed,
        _ => ReviewState.NotYet,
    };

    private async Task<Order?> FindOrderAsync(string orderNumber, string? accessToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(orderNumber) || string.IsNullOrEmpty(accessToken))
        {
            return null;
        }

        var normalized = orderNumber.Trim().ToUpperInvariant();
        var order = await db.Orders.AsNoTracking().Include(o => o.Lines).FirstOrDefaultAsync(o => o.Number == normalized, cancellationToken);
        return order is not null && order.HasAccessToken(accessToken) ? order : null;
    }
}
