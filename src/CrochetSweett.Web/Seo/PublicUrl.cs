namespace CrochetSweett.Web.Seo;

/// <summary>
/// Mutlak adres üretimi (canonical, hreflang, Open Graph, sitemap). Öncelik: "Site:PublicBaseUrl" ayarı
/// (ör. https://crochetsweett.com, sonda / yok); yoksa isteğin şeması ve ana makinesi.
/// </summary>
public static class PublicUrl
{
    public const string ConfigKey = "Site:PublicBaseUrl";

    /// <summary>Yol (/en/shop) verilirse mutlak adrese çevirir; zaten http/https ile başlıyorsa olduğu gibi döndürür.</summary>
    public static string Absolute(this HttpContext context, string? pathOrUrl)
    {
        ArgumentNullException.ThrowIfNull(context);

        var value = pathOrUrl ?? string.Empty;
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        if (value.Length > 0 && value[0] != '/')
        {
            value = "/" + value;
        }

        return BaseUrl(context) + value;
    }

    /// <summary>Sonunda / olmayan site kök adresi.</summary>
    public static string BaseUrl(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var configured = context.RequestServices.GetService<IConfiguration>()?[ConfigKey];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Trim().TrimEnd('/');
        }

        return $"{context.Request.Scheme}://{context.Request.Host.ToUriComponent()}";
    }

    /// <summary>İsteğin kendi mutlak adresi (sorgu dizesiz).</summary>
    public static string CurrentPath(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Absolute(context.Request.PathBase.Add(context.Request.Path).ToUriComponent());
    }
}
