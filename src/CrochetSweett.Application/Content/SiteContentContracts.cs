using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Common;
using CrochetSweett.Domain.Content;

namespace CrochetSweett.Application.Content;

/// <summary>
/// Hakkımızda, SSS ve iletişim bilgileri. Vitrin okumaları önbelleklidir (her sayfada başlık/alt bilgi kullanır);
/// admin kaydı önbelleği boşaltır.
/// </summary>
public interface ISiteContentService
{
    // ---- Vitrin

    /// <summary>Başlık/alt bilgi için: hangi sayfalar var, iletişim kanalları.</summary>
    Task<SiteInfo> GetSiteInfoAsync(CancellationToken cancellationToken = default);

    /// <summary>Hakkımızda sayfası; metin iki dilde de dolu değilse null (sayfa gösterilmez).</summary>
    Task<AboutPageView?> GetAboutAsync(string culture, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FaqEntry>> ListFaqAsync(string culture, CancellationToken cancellationToken = default);

    // ---- Admin

    Task<SiteProfileAdminView> GetProfileAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> SaveAboutAsync(string? aboutTr, string? aboutEn, string? version, CancellationToken cancellationToken = default);

    /// <summary>Hakkımızda fotoğrafını yükler (varsa eskisinin yerine; eskisi depodan silinir).</summary>
    Task<OperationResult> SetAboutImageAsync(Stream content, string fileName, string? version, CancellationToken cancellationToken = default);

    /// <summary>Fotoğrafı yükler ve odak noktasını (yüzde) birlikte kaydeder.</summary>
    Task<OperationResult> SetAboutImageAsync(Stream content, string fileName, string? version, int focusX, int focusY, CancellationToken cancellationToken = default);

    Task<OperationResult> RemoveAboutImageAsync(string? version, CancellationToken cancellationToken = default);

    /// <summary>Hakkımızda fotoğrafının odak noktasını (yüzde) kaydeder.</summary>
    Task<OperationResult> SetAboutFocusAsync(int x, int y, string? version, CancellationToken cancellationToken = default);

    /// <summary>WhatsApp numarası, e-posta ve Instagram; boş bırakılan kanal sitede gösterilmez.</summary>
    Task<OperationResult> SaveContactAsync(string? whatsApp, string? email, string? instagram, string? version, CancellationToken cancellationToken = default);

    /// <summary>İşletme bilgileri: iletişim sayfasında ve yasal metinlerde kullanılır.</summary>
    Task<OperationResult> SaveBusinessAsync(BusinessInfo business, string? version, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FaqAdminItem>> ListFaqForAdminAsync(CancellationToken cancellationToken = default);

    Task<FaqAdminItem?> GetFaqAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>id null ise yeni soru ekler.</summary>
    Task<OperationResult> SaveFaqAsync(int? id, FaqInput input, CancellationToken cancellationToken = default);

    Task<OperationResult> DeleteFaqAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Soruyu listede bir sıra yukarı/aşağı taşır (komşuyla yer değiştirir; uçta değişiklik olmaz).</summary>
    Task<OperationResult> MoveFaqAsync(int id, MoveDirection direction, CancellationToken cancellationToken = default);
}

/// <summary>Başlık/alt bilgi verisi. WhatsAppNumber: sadece rakam, ülke koduyla (905321234567).</summary>
public sealed record SiteInfo(bool HasAbout, bool HasFaq, string? WhatsAppNumber, string? ContactEmail, string? InstagramHandle)
{
    public static SiteInfo Empty { get; } = new(false, false, null, null, null);

    public BusinessInfo Business { get; init; } = BusinessInfo.Empty;

    public string? InstagramUrl => InstagramHandle is null ? null : "https://www.instagram.com/" + InstagramHandle + "/";
}

/// <summary>Body: düz metin (LegalText biçimi).</summary>
public sealed record AboutPageView(string Body, string? ImageUrl, int? ImageWidth, int? ImageHeight)
{
    /// <summary>Fotoğrafın odak noktası (yüzde); vitrinde object-position olarak kullanılır.</summary>
    public int FocusX { get; init; } = 50;

    public int FocusY { get; init; } = 50;
}

public sealed record FaqEntry(int Id, string Question, string Answer);

public sealed record SiteProfileAdminView(
    string AboutTr,
    string AboutEn,
    string? AboutImageUrl,
    string? WhatsAppNumber,
    string? ContactEmail,
    string? InstagramHandle,
    DateTimeOffset? UpdatedAt,
    string Version)
{
    public bool HasAbout => AboutTr.Length > 0 && AboutEn.Length > 0;

    public int AboutFocusX { get; init; } = 50;

    public int AboutFocusY { get; init; } = 50;

    public BusinessInfo Business { get; init; } = BusinessInfo.Empty;

    public bool HasContact => WhatsAppNumber is not null || ContactEmail is not null;
}

public sealed record FaqAdminItem(int Id, string QuestionTr, string QuestionEn, string AnswerTr, string AnswerEn, int SortOrder);

public sealed class FaqInput
{
    public string QuestionTr { get; set; } = string.Empty;

    public string QuestionEn { get; set; } = string.Empty;

    public string AnswerTr { get; set; } = string.Empty;

    public string AnswerEn { get; set; } = string.Empty;

    /// <summary>Formda gösterilmez; gönderilmezse (null) yeni soru sona eklenir, mevcut sorunun sırası korunur.</summary>
    public int? SortOrder { get; set; }
}
