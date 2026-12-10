using CrochetSweett.Application.Shopping;
using CrochetSweett.Web.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>
/// Misafir sipariş sayfası: /en/orders/{numara}?key={anahtar}. Numara ve anahtar birlikte doğru değilse 404
/// (siparişin var olup olmadığı da ele verilmez). Sayfa önbelleğe alınmaz ve arama motorlarına kapalıdır.
/// </summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}/orders")]
public sealed class OrdersController(IOrderTracking orders, IStringLocalizer<SharedResource> localizer) : Controller
{
    [HttpGet("{number}")]
    public async Task<IActionResult> Show(string number, string? key, CancellationToken cancellationToken)
    {
        var order = await orders.FindAsync(number, key, cancellationToken);
        if (order is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        ViewData["Title"] = localizer["Order.Title", order.Number].Value;
        ViewData["HeaderRule"] = true;
        ViewData["NoIndex"] = true;
        var otherCulture = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == SiteCultures.Turkish ? SiteCultures.English : SiteCultures.Turkish;
        ViewData["AlternateUrl"] = Url.Action(nameof(Show), new { culture = otherCulture, number = order.Number, key });
        return View(order);
    }
}
