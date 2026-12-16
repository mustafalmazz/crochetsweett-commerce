using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// E-posta durumu: ayar var mı, son gönderilenler ve hatalar, deneme e-postası. Satıcı "müşteriye mail gitti mi?"
/// sorusunu buradan yanıtlar.
/// </summary>
public sealed class EmailsController(IEmailOutbox outbox, IEmailSender sender, IActivityLog activity) : AdminControllerBase
{
    private const int ListSize = 100;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(new EmailListPage(sender.IsConfigured, sender.IsLive, await sender.SellerAddressAsync(cancellationToken), await outbox.ListRecentAsync(ListSize, cancellationToken)));

    [HttpPost]
    public async Task<IActionResult> Test(CancellationToken cancellationToken)
    {
        var to = await sender.SellerAddressAsync(cancellationToken);
        if (!sender.IsConfigured || to is null)
        {
            Flash(to is null ? "Deneme gönderilemedi: Site içeriğinde iletişim e-postası yok." : "Deneme gönderilemedi: e-posta (SMTP) ayarı yok.");
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await sender.SendAsync(
                new EmailEnvelope(
                    to,
                    "CrochetSweett deneme e-postası",
                    "<p style=\"font-family:Segoe UI,Arial,sans-serif\">Merhaba! E-posta ayarlarınız çalışıyor. Sipariş, kargo ve teklif e-postaları bu ayarlarla gönderilecek.</p>",
                    "Merhaba! E-posta ayarlarınız çalışıyor. Sipariş, kargo ve teklif e-postaları bu ayarlarla gönderilecek."),
                cancellationToken);
            await activity.WriteAsync(new ActivityEntry(ActivityCategory.Email, ActivityLevel.Info, "Deneme e-postası gönderildi"));
            Flash($"Deneme e-postası {to} adresine gönderildi. Gelen kutunuzu (ve istenmeyen klasörünü) kontrol edin.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await activity.WriteAsync(new ActivityEntry(ActivityCategory.Email, ActivityLevel.Warning, "Deneme e-postası gönderilemedi"));
            Flash("Deneme gönderilemedi: " + ex.Message);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Retry(long id, CancellationToken cancellationToken)
    {
        Flash(await outbox.RetryAsync(id, cancellationToken) ? "E-posta yeniden kuyruğa alındı; birkaç dakika içinde gönderilir." : "Bu e-posta yeniden denenemez.");
        return RedirectToAction(nameof(Index));
    }
}

public sealed record EmailListPage(bool Configured, bool Live, string? SellerAddress, IReadOnlyList<OutboxEmailView> Emails);

/// <summary>E-posta türlerinin ve durumlarının Türkçe adları.</summary>
public static class EmailLabels
{
    public static string Of(EmailKind kind) => kind switch
    {
        EmailKind.OrderConfirmed => "Müşteri · Sipariş onayı",
        EmailKind.OrderInProduction => "Müşteri · Hazırlanıyor",
        EmailKind.OrderShipped => "Müşteri · Kargoya verildi",
        EmailKind.CustomQuoteReady => "Müşteri · Özel sipariş teklifi",
        EmailKind.SellerNewOrder => "Size · Yeni sipariş",
        EmailKind.SellerNewMessage => "Size · Yeni mesaj",
        EmailKind.SellerNewCustomRequest => "Size · Yeni özel sipariş talebi",
        EmailKind.SellerNewReview => "Size · Yeni yorum",
        _ => kind.ToString(),
    };

    public static (string Text, string Badge) Status(string status) => status switch
    {
        "Sent" => ("Gönderildi", "badge--sage"),
        "Pending" => ("Sırada", "badge--sun"),
        "Failed" => ("Gönderilemedi", "badge--berry"),
        _ => ("Atlandı", "badge--paper"),
    };
}
