using System.Globalization;
using CrochetSweett.Application.Engagement;
using CrochetSweett.Application.Payments;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Web.Content;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Shopping;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>
/// Özel sipariş teklif sayfası (/tr/ozel-siparis/teklif/OS-2612-K7Q2M?key=...): satıcının teklifini gösterir, müşteri
/// adresini girer ve ödeme sayfasındaki akışla (iyzico) öder. Bağlantı gizli anahtarlıdır; yanlışsa sayfa yokmuş gibi 404.
/// Fiyat formdan değil tekliften, kargo sunucudaki bölge ücretinden gelir.
/// </summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}")]
public sealed class QuotesController(
    ICustomQuoteService quotes,
    IPaymentService payments,
    IStringLocalizer<SharedResource> localizer) : Controller
{
    private const string FormPrefix = nameof(QuotePageModel.Form);
    private const string EnPath = SitePages.CustomOrderEn + "/" + SitePages.QuoteEn + "/{number}";
    private const string TrPath = SitePages.CustomOrderTr + "/" + SitePages.QuoteTr + "/{number}";

    [HttpGet(EnPath)]
    [HttpGet(TrPath)]
    public async Task<IActionResult> Show(string number, string? key, CancellationToken cancellationToken)
    {
        var quote = await quotes.GetAsync(number, key, cancellationToken);
        if (quote is null)
        {
            return NotFound();
        }

        var form = new CheckoutForm
        {
            Email = quote.Email,
            FullName = quote.Name,
            Phone = quote.Phone,
            CountryCode = quote.CountryCode ?? (IsTurkish ? "TR" : null),
        };
        return await PageAsync(quote, form, key!, cancellationToken);
    }

    /// <summary>Ülke değişince kargo ve toplamı yeniler (htmx).</summary>
    [HttpGet(EnPath + "/totals")]
    [HttpGet(TrPath + "/totals")]
    public async Task<IActionResult> Totals(
        string number,
        string? key,
        [FromQuery(Name = FormPrefix + "." + nameof(CheckoutForm.CountryCode))] string? countryCode,
        [FromQuery] string? place,
        CancellationToken cancellationToken)
    {
        var totals = await quotes.TotalsAsync(number, key, countryCode, cancellationToken);
        return totals is null
            ? NotFound()
            : PartialView("_OrderLive", new OrderLiveModel("_QuoteTotals", totals, totals.CountryCode, totals.Total, totals.ShipsToCountry, FoldSubtotal: null, place));
    }

    [HttpPost(EnPath)]
    [HttpPost(TrPath)]
    public async Task<IActionResult> Show(string number, string? key, [Bind(Prefix = FormPrefix)] CheckoutForm form, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        var quote = await quotes.GetAsync(number, key, cancellationToken);
        if (quote is null)
        {
            return NotFound();
        }

        if (quote.State == QuoteState.Paid)
        {
            return await PageAsync(quote, form, key!, cancellationToken);
        }

        OrderFormRules.Check(form, FormPrefix, ModelState, localizer);

        if (!ModelState.IsValid)
        {
            return await PageAsync(quote, form, key!, cancellationToken);
        }

        var input = new CheckoutInput(form.Email!, form.FullName!, form.Phone!, form.CountryCode!, form.Line1!, form.Line2, form.City!, form.Region, form.PostalCode ?? string.Empty, form.Note);
        var result = await quotes.PlaceOrderAsync(quote.Number, key, input, CurrentCulture, T("Quote.LineName", quote.Number), cancellationToken);
        switch (result.Problem)
        {
            case CheckoutProblem.None:
                return await PaymentFlow.StartAsync(this, payments, CurrentCulture, result.OrderNumber!, result.AccessToken!, cancellationToken);
            case CheckoutProblem.CountryNotShipped:
                ModelState.AddModelError(FormPrefix + "." + nameof(CheckoutForm.CountryCode), T("Checkout.NoShipping"));
                return await PageAsync(quote, form, key!, cancellationToken);
            default:
                // Teklif bu arada ödendi ya da değişti: güncel hâlini göster.
                return RedirectToAction(nameof(Show), new { culture = CurrentCulture, number = quote.Number, key });
        }
    }

    private async Task<ViewResult> PageAsync(QuoteView quote, CheckoutForm form, string key, CancellationToken cancellationToken)
    {
        var totals = await quotes.TotalsAsync(quote.Number, key, form.CountryCode, cancellationToken)
            ?? new QuoteTotals(quote.Price, null, null, null, ShipsToCountry: true);

        ViewData["Title"] = T("Quote.Title", quote.Number);
        ViewData["HeaderRule"] = true;
        ViewData["NoIndex"] = true;
        ViewData["AlternateUrl"] = SitePages.QuotePath(IsTurkish ? SiteCultures.English : SiteCultures.Turkish, quote.Number, key);

        // Kişisel veri ve gizli bağlantı: önbelleğe alınmaz.
        Response.Headers.CacheControl = "no-store";
        return View("Show", new QuotePageModel(quote, form, totals, key));
    }

    private static string CurrentCulture => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    private static bool IsTurkish => CurrentCulture == SiteCultures.Turkish;

    private string T(string key, params object[] args) => args.Length == 0 ? localizer[key].Value : localizer[key, args].Value;
}

public sealed record QuotePageModel(QuoteView Quote, CheckoutForm Form, QuoteTotals Totals, string Key);
