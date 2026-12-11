using System.Security.Cryptography;
using System.Text;
using CrochetSweett.Application.Maintenance;
using CrochetSweett.Web.Email;
using CrochetSweett.Web.Seo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Controllers;

/// <summary>
/// Zamanlanmış işler: hosting'in cron'u (ör. Plesk "URL çağır") /jobs/maintenance adresini saatte bir çağırır.
/// Gizli anahtar "Jobs:Key" ayarındadır (en az 32 karakter); "X-Job-Key" başlığıyla ya da ?key= ile gönderilir.
/// Anahtar ayarlı değilse ya da yanlışsa adres yokmuş gibi 404 döner. Bakımdan sonra kuyruktaki e-postalar gönderilir.
/// </summary>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[Route("jobs")]
public sealed class JobsController(IMaintenanceService maintenance, EmailDispatcher emails, IConfiguration configuration) : Controller
{
    public const string KeySetting = "Jobs:Key";
    public const string KeyHeader = "X-Job-Key";
    private const int MinimumKeyLength = 32;

    /// <summary>Bir çalıştırmada en fazla bu kadar e-posta (hosting cron zaman aşımı).</summary>
    private const int EmailBatch = 50;

    [HttpGet("maintenance")]
    [HttpPost("maintenance")]
    public async Task<IActionResult> Maintenance([FromQuery] string? key, CancellationToken cancellationToken)
    {
        var provided = Request.Headers[KeyHeader].FirstOrDefault() ?? key;
        if (!KeyMatches(configuration[KeySetting], provided))
        {
            return NotFound();
        }

        var report = await maintenance.RunAsync(cancellationToken);
        var emailReport = await emails.DispatchAsync(PublicUrl.BaseUrl(HttpContext), EmailBatch, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return Json(new
        {
            report.CartsDeleted,
            report.PaymentsConfirmed,
            report.PaymentsFailed,
            report.PaymentsUnresolved,
            report.OrdersCancelled,
            Emails = emailReport,
        });
    }

    /// <summary>Sabit zamanlı karşılaştırma (anahtar uzunluğu da sızmasın diye özetler karşılaştırılır).</summary>
    internal static bool KeyMatches(string? expected, string? provided)
    {
        if (string.IsNullOrEmpty(expected) || expected.Length < MinimumKeyLength || string.IsNullOrEmpty(provided))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
            SHA256.HashData(Encoding.UTF8.GetBytes(provided)));
    }
}
