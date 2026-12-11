using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Engagement;

public enum ReviewStatus
{
    /// <summary>Satıcı onayı bekliyor; vitrinde görünmez.</summary>
    Pending,
    Approved,
    Rejected,
}

/// <summary>
/// Ürün yorumu. Sadece gerçek alıcılar yazabilir: sipariş kargoya verildikten sonra sipariş sayfasından, her sipariş satırı için bir kez.
/// Satıcı onaylayınca yayınlanır; satıcı herkese açık bir cevap da yazabilir.
/// </summary>
public sealed class ProductReview : Entity, IAuditable
{
    public const int AuthorMaxLength = 60;
    public const int BodyMaxLength = 2000;
    public const int ReplyMaxLength = 1000;

    private readonly List<CustomerPhoto> _photos = [];

    private ProductReview()
    {
        AuthorName = string.Empty;
        Body = string.Empty;
        Culture = string.Empty;
    }

    public int ProductId { get; private set; }

    public int OrderId { get; private set; }

    /// <summary>Benzersiz: aynı satıra ikinci yorum yazılamaz.</summary>
    public int OrderLineId { get; private set; }

    /// <summary>1-5.</summary>
    public int Rating { get; private set; }

    public string AuthorName { get; private set; }

    /// <summary>Teslimat ülkesi (siparişten): "Ayşe · Almanya".</summary>
    public string? CountryCode { get; private set; }

    public string Body { get; private set; }

    public string Culture { get; private set; }

    public ReviewStatus Status { get; private set; }

    public string? SellerReply { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public IReadOnlyList<CustomerPhoto> Photos => _photos;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static ProductReview Create(
        int productId,
        int orderId,
        int orderLineId,
        int rating,
        string? authorName,
        string? body,
        string? countryCode,
        string culture,
        IReadOnlyCollection<CustomerPhoto> photos)
    {
        ArgumentNullException.ThrowIfNull(photos);
        if (rating is < 1 or > 5)
        {
            throw new DomainException(EngagementErrors.Rating);
        }

        var review = new ProductReview
        {
            ProductId = productId,
            OrderId = orderId,
            OrderLineId = orderLineId,
            Rating = rating,
            AuthorName = Text.Required(authorName, AuthorMaxLength, EngagementErrors.Name),
            Body = Text.Required(body, BodyMaxLength, EngagementErrors.ReviewBody),
            CountryCode = countryCode,
            Culture = EngagementErrors.Culture(culture),
            Status = ReviewStatus.Pending,
        };
        CustomerPhoto.AddAll(review._photos, photos);
        return review;
    }

    public void Approve(DateTimeOffset now)
    {
        Status = ReviewStatus.Approved;
        PublishedAt ??= now;
    }

    public void Reject() => Status = ReviewStatus.Rejected;

    public void Reply(string? reply) =>
        SellerReply = Text.Optional(reply, ReplyMaxLength, $"Cevap en fazla {ReplyMaxLength:N0} karakter olabilir.");
}
