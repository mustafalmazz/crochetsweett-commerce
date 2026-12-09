namespace CrochetSweett.Web.Security;

/// <summary>
/// Her yanıta güvenlik başlıklarını ekler.
/// CSP sıkıdır: inline script/style YOK, eval YOK. Bu yüzden:
///  - Alpine.js'in CSP uyumlu sürümü kullanılır (ifadeler Alpine.data içinde tanımlanır),
///  - htmx'te eval kapalı ve gösterge stilleri CSS dosyasından gelir,
///  - stil için style="" niteliği kullanılmaz, sınıf kullanılır.
/// Yeni bir dış kaynak (ör. ödeme sayfası) gerekirse burada bilinçli olarak eklenir.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, IWebHostEnvironment environment)
{
    private const string CloudinaryHost = "https://res.cloudinary.com";

    private readonly string _contentSecurityPolicy = string.Join("; ",
        "default-src 'self'",
        $"img-src 'self' data: {CloudinaryHost}",
        "script-src 'self'",
        "style-src 'self'",
        "font-src 'self'",
        // Geliştirmede dotnet watch'ın tarayıcı yenileme websocket'i farklı portta çalışır.
        environment.IsDevelopment() ? "connect-src 'self' ws: wss:" : "connect-src 'self'",
        "form-action 'self'",
        "frame-ancestors 'none'",
        "base-uri 'self'",
        "object-src 'none'");

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = _contentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";

        return next(context);
    }
}
