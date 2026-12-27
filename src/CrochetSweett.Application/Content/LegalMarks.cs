using System.Text.RegularExpressions;
using CrochetSweett.Domain.Content;

namespace CrochetSweett.Application.Content;

/// <summary>
/// Yasal metinlerdeki {{SATICI_ADI}} gibi işaretlerin yerine satıcının panelde yazdığı bilgileri koyar. Metin veritabanında işaretli durur;
/// bilgi değişince bütün metinler kendiliğinden güncellenir. Müşteri hiçbir zaman ham işaret görmez.
/// </summary>
public static partial class LegalMarks
{
    /// <summary>İşaret → panelde eksikse gösterilecek ad. MERSİS isteğe bağlıdır (yoksa satırı kalkar), kargo firması genel ifadeyle yazılır.</summary>
    private static readonly Dictionary<string, string> Required = new(StringComparer.Ordinal)
    {
        ["SATICI_ADI"] = "ad soyad ya da unvan",
        ["SATICI_ADRESI"] = "adres",
        ["SATICI_TELEFONU"] = "telefon",
        ["SATICI_EPOSTASI"] = "iletişim e-postası",
        ["VERGI_DAIRESI_NO"] = "vergi dairesi ve numarası",
        ["HOSTING_FIRMASI"] = "hosting firması",
        ["IADE_KARGO_KOSULU"] = "iade kargo firması",
        ["IADE_KARGO_KOSULU_EN"] = "iade kargo firması",
    };

    public static string Fill(string body, BusinessInfo business, string? contactEmail, string siteHost, bool turkish)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(business);
        if (!body.Contains("{{", StringComparison.Ordinal))
        {
            return body;
        }

        if (business.MersisNumber is null)
        {
            body = string.Join('\n', body.Split('\n').Where(line => !line.Contains("{{MERSIS_NO}}", StringComparison.Ordinal)));
        }

        return Mark().Replace(body, match =>
            Value(match.Groups[1].Value, business, contactEmail, siteHost, turkish) ?? (turkish ? "(eklenecek)" : "(to be added)"));
    }

    /// <summary>Metinlerde geçen ama henüz girilmemiş bilgilerin adları; tanınmayan işaretler olduğu gibi döner.</summary>
    public static IReadOnlyList<string> Missing(IEnumerable<string> bodies, BusinessInfo business, string? contactEmail)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(business);
        return [.. bodies
            .SelectMany(body => Mark().Matches(body).Select(m => m.Groups[1].Value))
            .Distinct(StringComparer.Ordinal)
            .Where(mark => mark != "MERSIS_NO" && Value(mark, business, contactEmail, "site", turkish: true) is null)
            .Select(mark => Required.GetValueOrDefault(mark, "{{" + mark + "}}"))
            .Distinct(StringComparer.Ordinal)];
    }

    private static string? Value(string mark, BusinessInfo business, string? contactEmail, string siteHost, bool turkish) => mark switch
    {
        "SATICI_ADI" => business.LegalName,
        "SATICI_ADRESI" => business.Address,
        "SATICI_TELEFONU" => business.Phone,
        "SATICI_EPOSTASI" => contactEmail,
        "VERGI_DAIRESI_NO" => business.TaxOffice is null || business.TaxNumber is null ? null : business.TaxOffice + " / " + business.TaxNumber,
        "MERSIS_NO" => business.MersisNumber,
        "SITE_ADRESI" => siteHost,
        "HOSTING_FIRMASI" => business.HostingCompany,
        "KARGO_FIRMASI" => turkish ? "satıcının seçtiği kargo firması" : "a carrier chosen by the seller",
        "IADE_KARGO_KOSULU" => business.ReturnCarrier is { } carrier
            ? $"Türkiye içinden iadelerde ürünü {carrier} ile gönderirsiniz, kargo ücretini satıcı öder. Yurt dışından yapılan iadelerin kargo ücreti alıcıya aittir."
            : null,
        "IADE_KARGO_KOSULU_EN" => business.ReturnCarrier is { } carrier
            ? $"For returns from within Türkiye, send the product with {carrier}; the seller pays the shipping. For returns from outside Türkiye, the return shipping cost is paid by the buyer."
            : null,
        _ => null,
    };

    [GeneratedRegex(@"\{\{([A-Z_]+)\}\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Mark();
}
