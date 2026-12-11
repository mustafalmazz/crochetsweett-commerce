using CrochetSweett.Application.Engagement;
using CrochetSweett.Application.Payments;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Security;
using CrochetSweett.Web.Shopping;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>
/// Misafir sipariş sayfası: /en/orders/{numara}?key={anahtar}. Numara ve anahtar birlikte doğru değilse 404
/// (siparişin var olup olmadığı da ele verilmez). Sayfa önbelleğe alınmaz ve arama motorlarına kapalıdır.
/// Ödeme: "Şimdi öde" (pay) iyzico'ya yönlendirir; iyzico müşteriyi payment-result adresine POST ile döndürür.
/// </summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}/orders")]
public sealed class OrdersController(
    IOrderTracking orders,
    IPaymentService payments,
    IReviewService reviews,
    IStringLocalizer<SharedResource> localizer) : Controller
{
    private static readonly string[] Notices = [PaymentFlow.NoticeFailed, PaymentFlow.NoticePending, PaymentFlow.NoticeUnavailable];

    [HttpGet("{number}")]
    public async Task<IActionResult> Show(
        string number,
        string? key,
        [FromQuery(Name = PaymentFlow.NoticeKey)] string? notice,
        bool reviewed,
        CancellationToken cancellationToken)
    {
        var order = await orders.FindAsync(number, key, cancellationToken);
        if (order is null)
        {
            return NotFound();
        }

        ViewData["Reviewable"] = await reviews.ListReviewableAsync(number, key, cancellationToken);
        ViewData["Reviewed"] = reviewed;

        Response.Headers.CacheControl = "no-store";
        ViewData["Title"] = localizer["Order.Title", order.Number].Value;
        ViewData["HeaderRule"] = true;
        ViewData["NoIndex"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Show), new { culture = OtherCulture, number = order.Number, key });
        ViewData["PaymentNotice"] = Notices.FirstOrDefault(n => string.Equals(n, notice, StringComparison.Ordinal));
        ViewData["AccessKey"] = key;
        return View(nameof(Show), order);
    }

    [HttpPost("{number}/pay")]
    public Task<IActionResult> Pay(string number, string? key, CancellationToken cancellationToken) =>
        string.IsNullOrEmpty(key)
            ? Task.FromResult<IActionResult>(NotFound())
            : PaymentFlow.StartAsync(this, payments, CurrentCulture, number, key, cancellationToken);

    /// <summary>
    /// iyzico dönüşü: tarayıcı iyzico'nun sayfasından buraya "token" alanıyla POST eder (başka siteden geldiği için
    /// antiforgery belirteci olamaz). Token'a güvenilmez: sonuç sunucudan iyzico'ya sorulur. Sonra sipariş sayfasına dönülür.
    /// </summary>
    [HttpPost("{number}/payment-result")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> PaymentResult(string number, string? key, [FromForm(Name = "token")] string? token, CancellationToken cancellationToken)
    {
        var outcome = await payments.CompleteAsync(number, key, token, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return outcome switch
        {
            PaymentOutcome.NotFound => NotFound(),
            PaymentOutcome.Paid or PaymentOutcome.AlreadyPaid => PaymentFlow.ToOrder(this, CurrentCulture, number, key!, notice: null),
            PaymentOutcome.Failed => PaymentFlow.ToOrder(this, CurrentCulture, number, key!, PaymentFlow.NoticeFailed),
            _ => PaymentFlow.ToOrder(this, CurrentCulture, number, key!, PaymentFlow.NoticePending),
        };
    }

    /// <summary>Satır yorumu: sipariş numarası + anahtar doğrulanır; sadece kargoya verilmiş siparişte, satır başına bir kez.</summary>
    [HttpPost("{number}/review")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(FormRateLimits.Review)]
    [RequestSizeLimit(UploadLimits.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadLimits.MaxRequestBytes)]
    public async Task<IActionResult> Review(
        string number,
        string? key,
        int lineId,
        [Bind(Prefix = "Review")] ReviewInput form,
        List<IFormFile>? photos,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        ModelState.Clear();

        var uploads = (photos ?? []).Where(f => f.Length > 0).Select(f => new UploadFile(f.OpenReadStream(), f.FileName, f.Length)).ToList();
        SubmitResult result;
        try
        {
            result = await reviews.SubmitAsync(number, key, lineId, form, uploads, CurrentCulture, cancellationToken);
        }
        finally
        {
            foreach (var upload in uploads)
            {
                await upload.Content.DisposeAsync();
            }
        }

        if (result.Succeeded)
        {
            return Redirect(Url.Action(nameof(Show), new { culture = CurrentCulture, number, key, reviewed = true }) + "#reviews");
        }

        foreach (var (field, errorKey) in result.Errors)
        {
            ModelState.AddModelError(field.Length == 0 ? string.Empty : field == "Photos" ? "photos" : "Review." + field, localizer[errorKey].Value);
        }

        ViewData["ReviewLineId"] = lineId;
        ViewData["ReviewForm"] = form;
        return await Show(number, key, notice: null, reviewed: false, cancellationToken);
    }

    private static string CurrentCulture => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    private static string OtherCulture => CurrentCulture == SiteCultures.Turkish ? SiteCultures.English : SiteCultures.Turkish;
}
