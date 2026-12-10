namespace CrochetSweett.Web.Shopping;

/// <summary>
/// Sepet kimliği cookie'si. Sadece tahmin edilemez bir Guid taşır; sepetin içeriği veritabanındadır.
/// Alışveriş için zorunlu (işlevsel) cookie: izin bannerından bağımsız yazılır.
/// </summary>
public static class CartCookie
{
    public const string Name = "cs_cart";

    /// <summary>Terk edilmiş sepetler bu süreden sonra temizlenir; cookie de aynı süre yaşar.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    public static Guid? Read(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Guid.TryParse(context.Request.Cookies[Name], out var id) ? id : null;
    }

    public static void Write(HttpContext context, Guid cartId)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.Cookies.Append(Name, cartId.ToString("N"), new CookieOptions
        {
            Expires = DateTimeOffset.UtcNow.Add(Lifetime),
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
        });
    }
}
