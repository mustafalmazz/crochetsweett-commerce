using CrochetSweett.Application.Payments;
using CrochetSweett.Web.Controllers;
using CrochetSweett.Web.Seo;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Shopping;

/// <summary>
/// Ödeme başlatma (sipariş oluşturulunca ve sipariş sayfasındaki "Şimdi öde" düğmesiyle): başarılıysa müşteri
/// iyzico'nun sayfasına gider; değilse sipariş sayfasına bir notla döner (sipariş kaybolmaz, tekrar denenebilir).
/// </summary>
internal static class PaymentFlow
{
    /// <summary>Sipariş sayfasındaki tek seferlik not (?payment=...). Değerler resx "Order.Payment.*" anahtarlarıdır.</summary>
    public const string NoticeKey = "payment";

    public const string NoticeFailed = "failed";
    public const string NoticePending = "pending";
    public const string NoticeUnavailable = "unavailable";

    public static async Task<IActionResult> StartAsync(
        Controller controller,
        IPaymentService payments,
        string culture,
        string number,
        string key,
        CancellationToken cancellationToken)
    {
        var callbackPath = controller.Url.Action(nameof(OrdersController.PaymentResult), "Orders", new { culture, number, key });
        var context = new PaymentContext(
            new Uri(controller.HttpContext.Absolute(callbackPath)),
            controller.HttpContext.Connection.RemoteIpAddress?.ToString(),
            culture);

        var start = await payments.StartAsync(number, key, context, cancellationToken);
        return start.Problem switch
        {
            PaymentStartProblem.None => controller.Redirect(start.RedirectUrl!.AbsoluteUri),
            PaymentStartProblem.NotFound => controller.NotFound(),
            PaymentStartProblem.NotPayable => ToOrder(controller, culture, number, key, notice: null),
            _ => ToOrder(controller, culture, number, key, NoticeUnavailable),
        };
    }

    public static RedirectToActionResult ToOrder(Controller controller, string culture, string number, string key, string? notice) =>
        controller.RedirectToAction(nameof(OrdersController.Show), "Orders", new RouteValueDictionary
        {
            ["culture"] = culture,
            ["number"] = number,
            ["key"] = key,
            [NoticeKey] = notice,
        });
}
