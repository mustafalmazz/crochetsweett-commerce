using System.Globalization;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Seo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

public sealed class HomeController(IStringLocalizer<SharedResource> localizer) : Controller
{
    /// <summary>Ana sayfa. Paylaşım görseli (og:image) görünümde, vitrin/öne çıkan ürün verisiyle belirlenir.</summary>
    public IActionResult Index()
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        ViewData["Description"] = localizer["Home.Description"].Value;
        ViewData["Canonical"] = HttpContext.Absolute("/" + culture);
        return View();
    }
}
