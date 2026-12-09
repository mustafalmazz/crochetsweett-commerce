using CrochetSweett.Web.Pricing;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Controllers;

public sealed class CurrencyController : Controller
{
    /// <summary>Ziyaretçinin para birimi seçimini cookie'ye yazar ve geldiği sayfaya döner.</summary>
    [HttpPost]
    public IActionResult Set(string? currency, string? returnUrl)
    {
        if (CurrencyContext.TryParse(currency, out var chosen))
        {
            Response.Cookies.Append(CurrencyContext.CookieName, chosen.ToString(), new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                IsEssential = true, // alışveriş için gerekli işlevsel tercih
            });
        }

        // Açık yönlendirme (open redirect) koruması: sadece site içi adresler.
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(HomeController.Index), "Home");
    }
}
