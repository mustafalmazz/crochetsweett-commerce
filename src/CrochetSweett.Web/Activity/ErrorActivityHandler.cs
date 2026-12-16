using CrochetSweett.Application.Activity;
using Microsoft.AspNetCore.Diagnostics;

namespace CrochetSweett.Web.Activity;

/// <summary>
/// Beklenmeyen hataları "Kayıtlar" ekranına düşürür. Hata sayfasını değiştirmez (false döner). Kayda sadece sayfa yolu ve hatanın
/// türü girer: hata iletisi müşteri verisi içerebilir, ayrıntı teknik günlüktedir (App_Data/logs, aynı takip no).
/// </summary>
public sealed class ErrorActivityHandler(IActivityLog activity) : IExceptionHandler
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMinutes(10);

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        // Ziyaretçi sayfayı kapattı: hata değil.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            return false;
        }

        await activity.WriteAsync(new ActivityEntry(ActivityCategory.System, ActivityLevel.Error, "Sitede beklenmeyen hata")
        {
            // Bu noktada istek hata sayfasına çevrilmiştir; asıl adres hata bilgisinde. Sorgu dizesi yazılmaz: sipariş anahtarı (?key=) olabilir.
            Subject = $"{httpContext.Request.Method} {httpContext.Features.Get<IExceptionHandlerPathFeature>()?.Path ?? httpContext.Request.Path}",
            Changes = [new ActivityChange("Hata türü", null, exception.GetType().Name)],
            QuietFor = Quiet,
        });
        return false;
    }
}
