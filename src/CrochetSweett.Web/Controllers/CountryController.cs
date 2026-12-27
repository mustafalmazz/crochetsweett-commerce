using CrochetSweett.Web.Pricing;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Controllers;

public sealed class CountryController : Controller
{
    /// <summary>Ziyaretçinin gönderim ülkesini hatırlar (fiyatlar ve kargo buna göre) ve geldiği sayfaya döner.</summary>
    [HttpPost]
    public IActionResult Set(string? country, string? returnUrl)
    {
        MarketContext.Remember(Response, country);

        // Açık yönlendirme (open redirect) koruması: sadece site içi adresler.
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(HomeController.Index), "Home");
    }
}
