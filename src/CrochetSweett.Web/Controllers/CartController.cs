using System.Globalization;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Shopping;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Pricing;
using CrochetSweett.Web.Shopping;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>
/// Sepet: /en/cart, /tr/cart. Her işlem iki yoldan çalışır: htmx ile (sayfa yenilenmeden parça döner, başlıktaki
/// sepet rozeti out-of-band güncellenir) ve JS'siz düz form gönderimiyle (PRG: sepet sayfasına yönlendirir).
/// </summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}/cart")]
public sealed class CartController(
    ICartService carts,
    IShippingCalculator shipping,
    ICurrencyContext currencies,
    IStringLocalizer<SharedResource> localizer) : Controller
{
    private const string NoticeKey = "CartNotice";

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewData["Title"] = T("Cart.Title");
        ViewData["HeaderRule"] = true;
        ViewData["NoIndex"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Index), new { culture = OtherCulture() });
        if (TempData[NoticeKey] is string notice)
        {
            ViewData[NoticeKey] = notice;
        }

        return View(await LoadAsync(cancellationToken));
    }

    /// <summary>Ürün sayfasındaki form. Seçenekler g{grupId} adlarıyla gelir.</summary>
    [HttpPost("add")]
    public async Task<IActionResult> Add(int productId, int quantity, CancellationToken cancellationToken)
    {
        var selection = OptionSelection.Parse(Request.Form);
        var result = selection is null
            ? new CartAddResult(CartCookie.Read(HttpContext), CartProblem.OptionsInvalid)
            : await carts.AddAsync(CartCookie.Read(HttpContext), productId, selection, quantity <= 0 ? 1 : quantity, cancellationToken);

        if (result.CartId is { } cartId)
        {
            CartCookie.Write(HttpContext, cartId); // yeni sepet ya da süre uzatma
        }

        var message = result.Problem switch
        {
            CartProblem.None => T("Cart.Added"),
            CartProblem.QuantityCapped => T("Cart.QuantityCapped", Cart.MaxQuantityPerLine),
            CartProblem.ProductUnavailable => T("Cart.ProductUnavailable"),
            CartProblem.CartFull => T("Cart.Full"),
            _ => T("Cart.OptionsInvalid"),
        };

        if (IsHtmx)
        {
            var count = await carts.CountAsync(result.CartId, cancellationToken);
            if (!result.Added)
            {
                return PartialView("_Added", new CartAddedModel(false, message, count));
            }

            // Başarı: yan panel (mini sepet) içeriği out-of-band gelir, "cart-added" olayı paneli açar.
            Response.Headers["HX-Trigger"] = "cart-added";
            // İlk eklemede sepet çerezi sadece yanıta yazıldı (istekte yok): sepet kimliği sonuçtan verilir.
            return PartialView("_Added", new CartAddedModel(true, message, count) { MiniCart = await LoadAsync(cancellationToken, cartId: result.CartId) });
        }

        // JS'siz yol: her durumda sepet sayfası; mesaj (başarı ya da sorun) orada gösterilir.
        TempData[NoticeKey] = message;
        return RedirectToAction(nameof(Index), new { culture = CurrentCulture });
    }

    /// <summary>Adet değiştir (0 = kaldır). Düğmeler "quantity" değerini kendileri taşır; JS gerekmez.</summary>
    [HttpPost("update")]
    public async Task<IActionResult> Update(int itemId, int quantity, CancellationToken cancellationToken)
    {
        await carts.SetQuantityAsync(CartCookie.Read(HttpContext), itemId, quantity, cancellationToken);

        if (IsHtmx)
        {
            return PartialView("_CartBody", await LoadAsync(cancellationToken, oobCartLink: true));
        }

        return RedirectToAction(nameof(Index), new { culture = CurrentCulture });
    }

    private async Task<CartPageModel> LoadAsync(CancellationToken cancellationToken, bool oobCartLink = false, Guid? cartId = null)
    {
        var view = await carts.GetAsync(cartId ?? CartCookie.Read(HttpContext), CurrentCulture, currencies.Current, cancellationToken);
        if (view.IsEmpty)
        {
            return new CartPageModel(view, oobCartLink);
        }

        // Ülke ödeme adımında seçilir; sepette para birimine göre en olası ülkenin sınırı gösterilir (ülke adıyla birlikte).
        var country = FreeShippingCountry(view.Subtotal.Currency);
        var progress = await shipping.FreeShippingAsync(country, view.Subtotal, cancellationToken);
        return new CartPageModel(view, oobCartLink)
        {
            FreeShipping = progress,
            FreeShippingCountry = progress is null ? null : Countries.Find(country)?.Name(CurrentCulture == SiteCultures.Turkish),
        };
    }

    private static string FreeShippingCountry(Currency currency) => currency switch
    {
        Currency.TRY => "TR",
        Currency.EUR => "DE",
        _ => "US",
    };

    private bool IsHtmx => Request.Headers["HX-Request"] == "true";

    private static string CurrentCulture => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    private static string OtherCulture() => CurrentCulture == SiteCultures.Turkish ? SiteCultures.English : SiteCultures.Turkish;

    private string T(string key, params object[] args) => localizer[key, args].Value;
}

public sealed record CartPageModel(Application.Shopping.CartView Cart, bool OobCartLink)
{
    public FreeShippingProgress? FreeShipping { get; init; }

    public string? FreeShippingCountry { get; init; }
}

public sealed record CartAddedModel(bool Added, string Message, int Count)
{
    /// <summary>Başarıda yan paneldeki sepet.</summary>
    public CartPageModel? MiniCart { get; init; }
}

/// <summary>Ücretsiz kargo çubuğu. Country: sepette tahmini ülke adı (ödeme adımında null; seçili ülke zaten belli).</summary>
public sealed record FreeShippingModel(FreeShippingProgress Progress, string? Country);
