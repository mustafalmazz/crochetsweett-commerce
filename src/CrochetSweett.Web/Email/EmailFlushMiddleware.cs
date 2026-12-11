using CrochetSweett.Application.Notifications;
using CrochetSweett.Web.Seo;

namespace CrochetSweett.Web.Email;

/// <summary>
/// Form gönderen (POST) istekler bitince, yanıt müşteriye gittikten sonra kuyruktaki e-postaları gönderir: müşteri SMTP'yi
/// beklemez, e-posta da saatlik cron'u beklemeden dakikalar içinde gider. Gönderilemeyen cron'da tekrar denenir.
/// </summary>
public sealed partial class EmailFlushMiddleware(RequestDelegate next, IServiceScopeFactory scopes, ILogger<EmailFlushMiddleware> logger)
{
    private const int MaxPerRequest = 10;

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (HttpMethods.IsPost(context.Request.Method))
        {
            var baseUrl = PublicUrl.BaseUrl(context);
            context.Response.OnCompleted(() => FlushAsync(baseUrl));
        }

        await next(context);
    }

    private async Task FlushAsync(string baseUrl)
    {
        try
        {
            // İsteğin kapsamı kapanıyor olabilir: kendi kapsamımızla çalış.
            await using var scope = scopes.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            if (!sender.IsConfigured || !await scope.ServiceProvider.GetRequiredService<IEmailOutbox>().AnyDueAsync())
            {
                return;
            }

            await scope.ServiceProvider.GetRequiredService<EmailDispatcher>().DispatchAsync(baseUrl, MaxPerRequest);
        }
        catch (Exception ex)
        {
            // Yanıt çoktan gitti; hata sadece kayda geçer, e-postalar cron'da tekrar denenir.
            LogFlushFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "İstek sonrası e-posta gönderimi başarısız; bakım işinde tekrar denenecek.")]
    private static partial void LogFlushFailed(ILogger logger, Exception exception);
}
