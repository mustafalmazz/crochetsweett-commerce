using System.Globalization;

namespace CrochetSweett.Web.Localization;

/// <summary>Sitenin desteklediği diller. URL'deki ilk segment (/en, /tr) bunlardan biridir.</summary>
public static class SiteCultures
{
    public const string English = "en";
    public const string Turkish = "tr";

    /// <summary>Varsayılan dil İngilizce (müşterilerin çoğu yurt dışından).</summary>
    public const string Default = English;

    /// <summary>Admin paneli her zaman Türkçe.</summary>
    public const string Admin = Turkish;

    /// <summary>Route'larda kullanılan kısıt.</summary>
    public const string RouteConstraint = "regex(^(en|tr)$)";

    public const string RouteKey = "culture";

    public static readonly IReadOnlyList<CultureInfo> Supported =
    [
        CultureInfo.GetCultureInfo(English),
        CultureInfo.GetCultureInfo(Turkish),
    ];

    public static bool IsSupported(string? culture) =>
        culture is English or Turkish;
}
