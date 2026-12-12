using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Localization.Routing;

namespace CrochetSweett.Web.Localization;

public static class LocalizationSetup
{
    public static IServiceCollection AddSiteLocalization(this IServiceCollection services)
    {
        services.AddLocalization(options => options.ResourcesPath = "Resources");

        services.Configure<RequestLocalizationOptions>(options =>
        {
            options.DefaultRequestCulture = new RequestCulture(SiteCultures.Default);
            options.SupportedCultures = [.. SiteCultures.Supported];
            options.SupportedUICultures = [.. SiteCultures.Supported];
            options.FallBackToParentCultures = true;

            // Sıra önemli: admin her zaman TR, sonra URL'deki dil. Diğer sayfalar (hata sayfaları gibi) için
            // tarayıcı dili kullanılır. Cookie sağlayıcısı bilerek yok: dil daima URL'den gelir.
            options.RequestCultureProviders =
            [
                new CustomRequestCultureProvider(ctx => Task.FromResult(
                    ctx.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase)
                        ? new ProviderCultureResult(SiteCultures.Admin)
                        : null)),
                new RouteDataRequestCultureProvider { RouteDataStringKey = SiteCultures.RouteKey, UIRouteDataStringKey = SiteCultures.RouteKey },

                // Rota eşleşmediğinde (404) ya da hata sayfası yeniden çizilirken rota bilgisi yoktur: dil, özgün
                // adresin ilk bölümünden okunur (/tr/olmayan-sayfa → Türkçe 404).
                new CustomRequestCultureProvider(ctx => Task.FromResult(PathCulture(ctx))),
                new AcceptLanguageHeaderRequestCultureProvider(),
            ];
        });

        return services;
    }

    /// <summary>
    /// Tarayıcının dil tercihine göre desteklenen dili seçer (kök adres yönlendirmesi için).
    /// Türkçe en yüksek öncelikli desteklenen dilse "tr", aksi halde varsayılan "en".
    /// </summary>
    private static ProviderCultureResult? PathCulture(HttpContext context)
    {
        var path = context.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath
            ?? context.Features.Get<IExceptionHandlerPathFeature>()?.Path
            ?? context.Request.Path.Value;
        if (string.IsNullOrEmpty(path) || path.Length < 3 || path[0] != '/')
        {
            return null;
        }

        var segment = path.Length == 3 || path[3] == '/' ? path.Substring(1, 2) : null;
        return SiteCultures.IsSupported(segment) ? new ProviderCultureResult(segment!) : null;
    }

    public static string PickCulture(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var languages = request.GetTypedHeaders().AcceptLanguage;
        if (languages is null || languages.Count == 0)
        {
            return SiteCultures.Default;
        }

        foreach (var language in languages.OrderByDescending(l => l.Quality ?? 1.0))
        {
            var tag = language.Value.Value;
            if (string.IsNullOrEmpty(tag))
            {
                continue;
            }

            var neutral = tag.Split('-')[0];
            foreach (var supported in SiteCultures.Supported)
            {
                if (string.Equals(neutral, supported.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return supported.Name;
                }
            }
        }

        return SiteCultures.Default;
    }
}
