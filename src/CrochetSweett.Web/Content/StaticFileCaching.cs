using Microsoft.Net.Http.Headers;

namespace CrochetSweett.Web.Content;

/// <summary>
/// Sürüm etiketli dosyaları (site.css?v=…, asp-append-version) ve yazı tiplerini tarayıcı bir yıl saklar; her sayfada sunucuya
/// "değişti mi?" diye sormaz. Sunucuya uzak müşteride (Avustralya, ABD) her sayfada bir gidiş dönüş kazandırır.
/// Dosya değişince etiketi, dolayısıyla adresi değişir. Yazı tipi değişirse dosyanın adı da değiştirilmelidir.
/// </summary>
public static class StaticFileCaching
{
    public const string Forever = "public, max-age=31536000, immutable";

    public static IApplicationBuilder UseLongCacheForVersionedFiles(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        if (IsUnchanging(context.Request))
        {
            // Dosyayı sunan uç nokta kendi başlığını yazdıktan sonra çalışsın. Hata yanıtı (404) saklanmaz.
            context.Response.OnStarting(() =>
            {
                if (context.Response.StatusCode is StatusCodes.Status200OK or StatusCodes.Status304NotModified)
                {
                    context.Response.Headers[HeaderNames.CacheControl] = Forever;
                }

                return Task.CompletedTask;
            });
        }

        return next(context);
    });

    private static bool IsUnchanging(HttpRequest request)
    {
        var path = request.Path;
        return path.StartsWithSegments("/fonts", StringComparison.Ordinal)
            || (request.Query.ContainsKey("v")
                && (path.StartsWithSegments("/css", StringComparison.Ordinal)
                    || path.StartsWithSegments("/js", StringComparison.Ordinal)
                    || path.StartsWithSegments("/lib", StringComparison.Ordinal)));
    }
}
