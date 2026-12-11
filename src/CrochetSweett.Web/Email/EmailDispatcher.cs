using CrochetSweett.Application.Notifications;

namespace CrochetSweett.Web.Email;

/// <summary>Bir gönderim turunun özeti (bakım işi yanıtında görünür).</summary>
public sealed record EmailDispatchReport(bool Configured, int Sent, int Failed, int Skipped);

/// <summary>
/// Giden kutusundaki zamanı gelmiş e-postaları gönderir. Sürekli çalışan bir servis yok: istek bittikten sonra
/// (<see cref="EmailFlushMiddleware"/>) ve saatlik bakım cron'unda çağrılır.
/// </summary>
public sealed partial class EmailDispatcher(
    IEmailOutbox outbox,
    IEmailSender sender,
    EmailComposer composer,
    ILogger<EmailDispatcher> logger)
{
    public async Task<EmailDispatchReport> DispatchAsync(string baseUrl, int max, CancellationToken cancellationToken = default)
    {
        if (!sender.IsConfigured)
        {
            return new EmailDispatchReport(false, 0, 0, 0);
        }

        var due = await outbox.ListDueAsync(max, cancellationToken);
        if (due.Count == 0)
        {
            return new EmailDispatchReport(true, 0, 0, 0);
        }

        var seller = await sender.SellerAddressAsync(cancellationToken);
        int sent = 0, failed = 0, skipped = 0;
        foreach (var email in due)
        {
            if (!await outbox.TryClaimAsync(email.Id, cancellationToken))
            {
                continue;
            }

            EmailEnvelope? envelope;
            try
            {
                envelope = await composer.ComposeAsync(email, baseUrl, seller, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogComposeFailed(logger, ex, email.Id, email.Kind);
                await outbox.MarkFailedAsync(email.Id, "İçerik üretilemedi: " + ex.Message, CancellationToken.None);
                failed++;
                continue;
            }

            if (envelope is null)
            {
                var reason = email.Recipient is null && seller is null
                    ? "Satıcı e-posta adresi yok (admin > Site içeriği ya da Email:SellerAddress)."
                    : "Kayıt bulunamadı ya da e-posta için gerekli bilgi yok.";
                await outbox.MarkSkippedAsync(email.Id, reason, CancellationToken.None);
                skipped++;
                continue;
            }

            try
            {
                await sender.SendAsync(envelope, cancellationToken);
                await outbox.MarkSentAsync(email.Id, CancellationToken.None);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogSendFailed(logger, ex, email.Id, email.Kind, email.Attempts + 1);
                await outbox.MarkFailedAsync(email.Id, ex.Message, CancellationToken.None);
                failed++;
            }
        }

        return new EmailDispatchReport(true, sent, failed, skipped);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "E-posta {Id} ({Kind}) içeriği üretilemedi.")]
    private static partial void LogComposeFailed(ILogger logger, Exception exception, long id, EmailKind kind);

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-posta {Id} ({Kind}) gönderilemedi (deneme {Attempt}); tekrar denenecek.")]
    private static partial void LogSendFailed(ILogger logger, Exception exception, long id, EmailKind kind, int attempt);
}
