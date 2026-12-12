using CrochetSweett.Application.Common;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Engagement;

namespace CrochetSweett.Application.Engagement;

/// <summary>Müşterinin yüklediği dosya. Akış okunabilir olmalı; servis içeriği doğrular (tür, boyut).</summary>
public sealed record UploadFile(Stream Content, string FileName, long Length);

/// <summary>
/// Müşteri formu sonucu. Errors: alan adı → resx anahtarı (Validation.*); alan adı boşsa form geneli.
/// Number: oluşan kaydın müşteriye gösterilecek numarası (özel sipariş).
/// </summary>
public sealed record SubmitResult(bool Succeeded, string? Number, IReadOnlyDictionary<string, string> Errors)
{
    public static SubmitResult Ok(string? number = null) => new(true, number, new Dictionary<string, string>());

    public static SubmitResult Fail(string field, string errorKey) => new(false, null, new Dictionary<string, string> { [field] = errorKey });
}

/// <summary>Formlarda ortak sınırlar.</summary>
public static class UploadLimits
{
    public const int MaxFiles = CustomerPhoto.MaxPerSubmission;
    public const long MaxFileBytes = 8 * 1024 * 1024;

    /// <summary>Formun tamamı (3 fotoğraf + metin) için istek sınırı.</summary>
    public const long MaxRequestBytes = (MaxFiles * MaxFileBytes) + (256 * 1024);
}

// ---- İletişim

public interface IContactService
{
    Task<SubmitResult> SubmitAsync(ContactInput input, string culture, CancellationToken cancellationToken = default);
}

public sealed class ContactInput
{
    public string? Name { get; set; }

    public string? Email { get; set; }

    public string? OrderNumber { get; set; }

    public string? Message { get; set; }
}

// ---- Özel sipariş

public interface ICustomRequestService
{
    /// <summary>Talebi kaydeder; fotoğrafları yükler. Başarılıysa Number = talep numarası (OS-...).</summary>
    Task<SubmitResult> SubmitAsync(CustomRequestInput input, IReadOnlyList<UploadFile> photos, string culture, CancellationToken cancellationToken = default);
}

public sealed class CustomRequestInput
{
    public string? Name { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? CountryCode { get; set; }

    /// <summary>İlham alınan ürün (ürün sayfasından gelindiyse).</summary>
    public int? ProductId { get; set; }

    public string? Description { get; set; }

    public string? Colors { get; set; }

    public string? Size { get; set; }

    public string? Budget { get; set; }

    public string? NeededBy { get; set; }
}

// ---- Yorumlar

public interface IReviewService
{
    /// <summary>Ürün sayfası: onaylı yorumlar (en yeni önce) ve özet.</summary>
    Task<ProductReviewsView> ListForProductAsync(int productId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ana sayfa: tüm onaylı yorumların özeti ve öne çıkan yorumlar (4-5 yıldız, en yeni önce, yayındaki ürünlerden).
    /// </summary>
    Task<ReviewHighlights> ListHighlightsAsync(string culture, int take, CancellationToken cancellationToken = default);

    /// <summary>Sipariş sayfası: her satırın yorum durumu. Sipariş/anahtar yanlışsa boş liste.</summary>
    Task<IReadOnlyList<ReviewableLine>> ListReviewableAsync(string orderNumber, string? accessToken, CancellationToken cancellationToken = default);

    Task<SubmitResult> SubmitAsync(
        string orderNumber,
        string? accessToken,
        int orderLineId,
        ReviewInput input,
        IReadOnlyList<UploadFile> photos,
        string culture,
        CancellationToken cancellationToken = default);
}

public sealed record RatingSummary(double Average, int Count)
{
    public static RatingSummary None { get; } = new(0, 0);

    /// <summary>Yarım yıldıza yuvarlanmış ortalama (gösterim için).</summary>
    public double Rounded => Math.Round(Average * 2, MidpointRounding.AwayFromZero) / 2;
}

/// <summary>Yorum listesi. Distribution: index 0 = 1 yıldız ... 4 = 5 yıldız.</summary>
public sealed record ProductReviewsView(RatingSummary Summary, IReadOnlyList<int> Distribution, IReadOnlyList<ReviewView> Items);

public sealed record ReviewView(
    int Id,
    int Rating,
    string AuthorName,
    string? CountryCode,
    string Body,
    DateTimeOffset PublishedAt,
    string? SellerReply,
    IReadOnlyList<ReviewPhotoView> Photos);

public sealed record ReviewHighlights(RatingSummary Summary, IReadOnlyList<ReviewHighlight> Items);

/// <summary>Ana sayfa yorum kartı: yorum + hangi ürün için yazıldığı (ad ve adres ziyaretçinin dilinde).</summary>
public sealed record ReviewHighlight(
    int Rating,
    string AuthorName,
    string? CountryCode,
    string Body,
    string ProductName,
    string ProductSlug,
    ReviewPhotoView? Photo);

/// <summary>ThumbUrl: küçük kare; Url: büyük görsel.</summary>
public sealed record ReviewPhotoView(string ThumbUrl, string Url, int Width, int Height);

public enum ReviewState
{
    /// <summary>Sipariş henüz kargoya verilmedi.</summary>
    NotYet,
    CanReview,

    /// <summary>Yorum yazıldı, onay bekliyor.</summary>
    Pending,
    Published,

    /// <summary>Yorum yazıldı ama yayınlanmadı ya da ürün artık yok: tekrar yazılamaz.</summary>
    Closed,
}

public sealed record ReviewableLine(int OrderLineId, string ProductName, string Options, string? ImageUrl, ReviewState State);

public sealed class ReviewInput
{
    public int Rating { get; set; }

    public string? AuthorName { get; set; }

    public string? Body { get; set; }
}

// ---- Admin

/// <summary>Admin: mesajlar, özel sipariş talepleri, yorum onayı. Metinler doğrudan Türkçe.</summary>
public interface IEngagementAdminService
{
    /// <summary>Menüdeki rozetler ve panel kartları.</summary>
    Task<EngagementCounts> CountsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContactMessageView>> ListMessagesAsync(bool handled, CancellationToken cancellationToken = default);

    Task<ContactMessageView?> GetMessageAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult> SetMessageHandledAsync(int id, bool handled, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CustomRequestListItem>> ListRequestsAsync(CustomRequestFilter filter, CancellationToken cancellationToken = default);

    Task<CustomRequestDetail?> GetRequestAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult> UpdateRequestAsync(int id, CustomRequestStatus status, string? sellerNote, string? version, CancellationToken cancellationToken = default);

    /// <summary>Fiyat teklifini kaydeder; Notify ise müşteriye teklif e-postası kuyruğa girer.</summary>
    Task<OperationResult> SaveQuoteAsync(int id, QuoteInput input, string? version, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReviewAdminItem>> ListReviewsAsync(ReviewStatus status, CancellationToken cancellationToken = default);

    Task<OperationResult> ApproveReviewAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult> RejectReviewAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Herkese açık satıcı cevabı; boş bırakılırsa cevap kaldırılır.</summary>
    Task<OperationResult> ReplyToReviewAsync(int id, string? reply, CancellationToken cancellationToken = default);

    /// <summary>Yorumu ve fotoğraflarını kalıcı siler.</summary>
    Task<OperationResult> DeleteReviewAsync(int id, CancellationToken cancellationToken = default);
}

public sealed record EngagementCounts(int UnhandledMessages, int OpenRequests, int NewRequests, int PendingReviews);

public sealed record ContactMessageView(
    int Id,
    string Name,
    string Email,
    string? OrderNumber,
    string Message,
    string Culture,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HandledAt);

public enum CustomRequestFilter
{
    /// <summary>Yeni, görüşülüyor ve anlaşıldı.</summary>
    Open,
    Closed,
    All,
}

public sealed record CustomRequestListItem(
    int Id,
    string Number,
    string Name,
    string? CountryCode,
    string Summary,
    CustomRequestStatus Status,
    int PhotoCount,
    DateTimeOffset CreatedAt);

public sealed record CustomRequestDetail(
    int Id,
    string Number,
    string Name,
    string Email,
    string? Phone,
    string? CountryCode,
    string Culture,
    int? ProductId,
    string? ProductName,
    string Description,
    string? Colors,
    string? Size,
    string? Budget,
    string? NeededBy,
    CustomRequestStatus Status,
    string? SellerNote,
    IReadOnlyList<ReviewPhotoView> Photos,
    DateTimeOffset CreatedAt,
    string Version)
{
    public Money? QuotePrice { get; init; }

    public int? QuoteProductionDays { get; init; }

    public string? QuoteMessage { get; init; }

    public DateTimeOffset? QuotedAt { get; init; }

    /// <summary>Teklif bağlantısının anahtarı (satıcı kopyalayıp WhatsApp'tan gönderebilsin).</summary>
    public string? QuoteKey { get; init; }

    public bool IsQuotePaid { get; init; }

    public int? OrderId { get; init; }

    public string? OrderNumber { get; init; }
}

public sealed record ReviewAdminItem(
    int Id,
    int ProductId,
    string ProductName,
    string OrderNumber,
    int Rating,
    string AuthorName,
    string? CountryCode,
    string Body,
    string Culture,
    ReviewStatus Status,
    string? SellerReply,
    IReadOnlyList<ReviewPhotoView> Photos,
    DateTimeOffset CreatedAt);
