using CrochetSweett.Domain.Content;
using CrochetSweett.Web.Localization;

namespace CrochetSweett.Web.Content;

/// <summary>Bir yasal sayfanın dile göre adresi ve başlığı.</summary>
public sealed record LegalPage(LegalDocumentKind Kind, string SlugTr, string SlugEn, string TitleKey, string AdminTitle)
{
    public string SlugIn(string culture) =>
        string.Equals(culture, SiteCultures.Turkish, StringComparison.Ordinal) ? SlugTr : SlugEn;
}

/// <summary>Yasal sayfaların kataloğu: tür ↔ adres (dil başına) ↔ başlık anahtarı.</summary>
public static class LegalPages
{
    public static IReadOnlyList<LegalPage> All { get; } =
    [
        new(LegalDocumentKind.PreInformation, "on-bilgilendirme-formu", "pre-information-form", "Legal.Title.PreInformation", "Ön Bilgilendirme Formu"),
        new(LegalDocumentKind.DistanceSales, "mesafeli-satis-sozlesmesi", "distance-sales-agreement", "Legal.Title.DistanceSales", "Mesafeli Satış Sözleşmesi"),
        new(LegalDocumentKind.Returns, "iade-ve-degisim", "returns", "Legal.Title.Returns", "İade ve Değişim"),
        new(LegalDocumentKind.Privacy, "kvkk-aydinlatma-metni", "privacy-notice", "Legal.Title.Privacy", "KVKK Aydınlatma Metni"),
        new(LegalDocumentKind.Cookies, "cerez-politikasi", "cookie-policy", "Legal.Title.Cookies", "Çerez Politikası"),
    ];

    public static LegalPage For(LegalDocumentKind kind) => All.First(p => p.Kind == kind);

    /// <summary>Bu dildeki adresle sayfayı bulur (sıra duyarlı karşılaştırma).</summary>
    public static LegalPage? Find(string culture, string? slug) =>
        slug is null ? null : All.FirstOrDefault(p => string.Equals(p.SlugIn(culture), slug, StringComparison.Ordinal));

    /// <summary>Herhangi bir dildeki adresle sayfayı bulur (yanlış dildeki adresi yönlendirmek için).</summary>
    public static LegalPage? FindInAnyLanguage(string? slug) =>
        slug is null
            ? null
            : All.FirstOrDefault(p => string.Equals(p.SlugTr, slug, StringComparison.Ordinal) || string.Equals(p.SlugEn, slug, StringComparison.Ordinal));
}
