using System.Globalization;
using CrochetSweett.Web.Localization;

namespace CrochetSweett.Web.Content;

public enum SitePage
{
    About,
    Faq,
    Contact,
    CustomOrder,
    Favorites,
}

/// <summary>
/// Bilgi sayfalarının dile göre adresleri: /en/about ↔ /tr/hakkimizda. Aynı eylemin iki adresi olduğu için
/// bağlantılar Url.Action ile değil buradan üretilir.
/// </summary>
public static class SitePages
{
    public const string AboutEn = "about";
    public const string AboutTr = "hakkimizda";
    public const string FaqEn = "faq";
    public const string FaqTr = "sss";
    public const string ContactEn = "contact";
    public const string ContactTr = "iletisim";
    public const string CustomOrderEn = "custom-order";
    public const string CustomOrderTr = "ozel-siparis";
    public const string FavoritesEn = "favorites";
    public const string FavoritesTr = "favoriler";

    public static string Slug(SitePage page, string culture)
    {
        var turkish = string.Equals(culture, SiteCultures.Turkish, StringComparison.Ordinal);
        return page switch
        {
            SitePage.About => turkish ? AboutTr : AboutEn,
            SitePage.Faq => turkish ? FaqTr : FaqEn,
            SitePage.Contact => turkish ? ContactTr : ContactEn,
            SitePage.CustomOrder => turkish ? CustomOrderTr : CustomOrderEn,
            SitePage.Favorites => turkish ? FavoritesTr : FavoritesEn,
            _ => throw new ArgumentOutOfRangeException(nameof(page), page, null),
        };
    }

    /// <summary>Kök göreli yol: /tr/hakkimizda.</summary>
    public static string Path(SitePage page, string culture) => "/" + culture + "/" + Slug(page, culture);

    public static string Path(SitePage page) => Path(page, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    public const string QuoteEn = "quote";
    public const string QuoteTr = "teklif";

    /// <summary>Özel sipariş teklif sayfası: /tr/ozel-siparis/teklif/OS-2612-K7Q2M?key=... (gizli bağlantı).</summary>
    public static string QuotePath(string culture, string number, string key)
    {
        var turkish = string.Equals(culture, SiteCultures.Turkish, StringComparison.Ordinal);
        var lang = turkish ? SiteCultures.Turkish : SiteCultures.English;
        return "/" + lang + "/" + Slug(SitePage.CustomOrder, lang) + "/" + (turkish ? QuoteTr : QuoteEn) + "/"
            + Uri.EscapeDataString(number) + "?key=" + Uri.EscapeDataString(key);
    }

    /// <summary>WhatsApp sohbet bağlantısı (numara sadece rakam, ülke koduyla); metin önceden yazılı gelir.</summary>
    public static string WhatsApp(string number, string? text = null) =>
        "https://wa.me/" + number + (string.IsNullOrEmpty(text) ? string.Empty : "?text=" + Uri.EscapeDataString(text));
}
