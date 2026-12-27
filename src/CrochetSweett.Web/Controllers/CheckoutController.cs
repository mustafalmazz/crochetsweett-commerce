using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CrochetSweett.Application.Payments;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Pricing;
using CrochetSweett.Web.Shopping;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>
/// Ödeme adımı (/en/checkout): iletişim + teslimat adresi + yasal onay. Fiyat ve kargo sunucuda yeniden hesaplanır;
/// formdan tutar alınmaz. Sipariş "ödeme bekleniyor" olarak açılır ve müşteri hemen iyzico'nun ödeme sayfasına yönlenir
/// (ödeme başlatılamazsa sipariş sayfasına, oradan tekrar denenebilir).
/// </summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}/checkout")]
public sealed class CheckoutController(
    ICheckoutService checkout,
    IPaymentService payments,
    IMarketContext markets,
    IMarketResolver resolver,
    IStringLocalizer<SharedResource> localizer) : Controller
{
    /// <summary>Ülke değişince fiyatlar da değiştiyse ülkenin adı (toplamların üstündeki bilgi satırı).</summary>
    public const string PricesChangedKey = "PricesChangedFor";

    /// <summary>Gönderilen toplam güncel değildi; sayfa yeni toplam ve açıklamayla yeniden çizilir.</summary>
    public const string TotalChangedKey = "TotalChanged";

    /// <summary>Form alanları sayfa modelinde "Form.*" adıyla basılır.</summary>
    private const string FormPrefix = nameof(CheckoutPageModel.Form);

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var visitor = await markets.GetAsync(cancellationToken);
        var form = new CheckoutForm { CountryCode = visitor.IsKnown ? visitor.Country.Code : null };
        var summary = await SummarizeAsync(form.CountryCode, cancellationToken);
        if (!summary.CanOrder)
        {
            return BackToCart();
        }

        return Page(form, summary);
    }

    /// <summary>Ülke değişince fiyatları, kargoyu ve toplamı yeniler (htmx). Seçim hatırlanır: müşteri mağazaya dönerse aynı fiyatları görür.</summary>
    [HttpGet("totals")]
    public async Task<IActionResult> Totals([FromQuery(Name = FormPrefix + "." + nameof(CheckoutForm.CountryCode))] string? countryCode, [FromQuery] string? place, CancellationToken cancellationToken)
    {
        var before = (await markets.GetAsync(cancellationToken)).Market;
        var summary = await SummarizeAsync(countryCode, cancellationToken);
        MarketContext.Remember(Response, summary.CountryCode);
        ViewData[PricesChangedKey] = summary.CountryCode is { } code && before != await resolver.ForCountryAsync(code, cancellationToken)
            ? MarketContext.Find(code)?.Name(IsTurkish)
            : null;
        return PartialView("_OrderLive", new OrderLiveModel("_Totals", summary, summary.CountryCode, summary.Total, summary.ShipsToCountry, summary.Cart.Subtotal, place)
        {
            Lines = new SummaryLinesModel(summary.Cart, OutOfBand: true),
        });
    }

    /// <summary>Türkiye'de il seçilince o ilin ilçe listesi (htmx). Teklif sayfası da burayı kullanır.</summary>
    [HttpGet("districts")]
    public IActionResult Districts([FromQuery(Name = FormPrefix + "." + nameof(CheckoutForm.City))] string? city) =>
        PartialView("_RegionField", new PlaceFieldModel("TR", city, null, OutOfBand: false));

    [HttpPost("")]
    public async Task<IActionResult> Index([Bind(Prefix = FormPrefix)] CheckoutForm form, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);

        OrderFormRules.Check(form, FormPrefix, ModelState, localizer);

        if (!ModelState.IsValid)
        {
            var current = await SummarizeAsync(form.CountryCode, cancellationToken);
            return current.CanOrder ? Page(form, current) : BackToCart();
        }

        var input = new CheckoutInput(form.Email!, form.FullName!, form.Phone!, form.CountryCode!, form.Line1!, form.Line2, form.City!, form.Region, form.PostalCode ?? string.Empty, form.Note) { SeenTotal = form.SeenTotal };
        var result = await checkout.PlaceOrderAsync(CartCookie.Read(HttpContext), input, CurrentCulture, cancellationToken);
        switch (result.Problem)
        {
            case CheckoutProblem.None:
                return await PaymentFlow.StartAsync(this, payments, CurrentCulture, result.OrderNumber!, result.AccessToken!, cancellationToken);
            case CheckoutProblem.TotalChanged:
                ModelState.Remove(FormPrefix + "." + nameof(CheckoutForm.SeenTotal)); // sayfa yeni toplamı yazsın
                MarketContext.Remember(Response, form.CountryCode);
                ViewData[TotalChangedKey] = true;
                return Page(form, await SummarizeAsync(form.CountryCode, cancellationToken));
            case CheckoutProblem.CountryNotShipped:
                ModelState.AddModelError(FormPrefix + "." + nameof(CheckoutForm.CountryCode), T("Checkout.NoShipping"));
                return Page(form, await SummarizeAsync(form.CountryCode, cancellationToken));
            default:
                return BackToCart();
        }
    }

    private ViewResult Page(CheckoutForm form, CheckoutSummary summary)
    {
        ViewData["Title"] = T("Checkout.Title");
        ViewData["HeaderRule"] = true;
        ViewData["NoIndex"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Index), new { culture = IsTurkish ? SiteCultures.English : SiteCultures.Turkish });
        Response.Headers.CacheControl = "no-store"; // kişisel veri içeren form
        return View("Index", new CheckoutPageModel(form, summary));
    }

    /// <summary>Sepet boş ya da değişmiş: sepet sayfası zaten durumu (boş / "artık mevcut değil") açıklar.</summary>
    private RedirectToActionResult BackToCart() =>
        RedirectToAction(nameof(CartController.Index), "Cart", new { culture = CurrentCulture });

    private async Task<CheckoutSummary> SummarizeAsync(string? countryCode, CancellationToken cancellationToken) =>
        await checkout.SummarizeAsync(CartCookie.Read(HttpContext), countryCode, CurrentCulture, (await markets.GetAsync(cancellationToken)).Market, cancellationToken);

    private static string CurrentCulture => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    private static bool IsTurkish => CurrentCulture == SiteCultures.Turkish;

    private string T(string key) => localizer[key].Value;
}

/// <summary>Ödeme formu. Hata mesajları resx anahtarlarıdır (DataAnnotations yerelleştirmesi SharedResource'a bakar).</summary>
public sealed class CheckoutForm
{
    [Required(ErrorMessage = "Validation.Required")]
    [EmailAddress(ErrorMessage = "Validation.Email")]
    [StringLength(Order.EmailMaxLength, ErrorMessage = "Validation.TooLong")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Validation.Required")]
    [StringLength(Address.NameMaxLength, ErrorMessage = "Validation.TooLong")]
    public string? FullName { get; set; }

    [Required(ErrorMessage = "Validation.Required")]
    [RegularExpression(@"^\+?[0-9 ()\-]{6,30}$", ErrorMessage = "Validation.Phone")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Validation.Country")]
    public string? CountryCode { get; set; }

    [Required(ErrorMessage = "Validation.Required")]
    [StringLength(Address.LineMaxLength, ErrorMessage = "Validation.TooLong")]
    public string? Line1 { get; set; }

    [StringLength(Address.LineMaxLength, ErrorMessage = "Validation.TooLong")]
    public string? Line2 { get; set; }

    [Required(ErrorMessage = "Validation.Required")]
    [StringLength(Address.CityMaxLength, ErrorMessage = "Validation.TooLong")]
    public string? City { get; set; }

    [StringLength(Address.CityMaxLength, ErrorMessage = "Validation.TooLong")]
    public string? Region { get; set; }

    [StringLength(Address.PostalCodeMaxLength, ErrorMessage = "Validation.TooLong")]
    public string? PostalCode { get; set; }

    [StringLength(Order.NoteMaxLength, ErrorMessage = "Validation.TooLong")]
    public string? Note { get; set; }

    /// <summary>Düğmede gösterilen toplam (gizli alan). Fiyat hesabında kullanılmaz; sadece müşterinin gördüğü tutarla karşılaştırılır.</summary>
    public string? SeenTotal { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Validation.AcceptTerms")]
    public bool AcceptTerms { get; set; }
}

public sealed record CheckoutPageModel(CheckoutForm Form, CheckoutSummary Summary);

/// <summary>Özetteki ürün satırları (Views/Checkout/_SummaryLines.cshtml).</summary>
public sealed record SummaryLinesModel(CartView Cart, bool OutOfBand);

/// <summary>Müşterinin gördüğü toplamı forma yazar; toplam henüz hesaplanamadıysa "-" (ülke seçilmemiş).</summary>
public static class SeenTotals
{
    public static string Text(Money? total) => total?.ToString() ?? "-";
}
