using System.Globalization;
using CrochetSweett.Web.Localization;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CrochetSweett.Web.Areas.Admin;

/// <summary>
/// Admin istekleri her zaman tr kültüründedir. Vitrin önizlemesi ise ?lang=en ile İngilizce de çizilebilmeli.
/// Kültür AsyncLocal'dır: action içinde değiştirmek view çizimine taşınmaz. Bu yüzden view'ı çizen
/// next() çağrısı, kültürü değiştiren aynı async metot içinden beklenir.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PreviewCultureAttribute : ResultFilterAttribute
{
    public const string QueryKey = "lang";

    public static bool IsEnglish(string? lang) => string.Equals(lang, SiteCultures.English, StringComparison.OrdinalIgnoreCase);

    public override async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var culture = CultureInfo.GetCultureInfo(IsEnglish(context.HttpContext.Request.Query[QueryKey]) ? SiteCultures.English : SiteCultures.Turkish);
        var (previous, previousUi) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        try
        {
            await next();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }
}
