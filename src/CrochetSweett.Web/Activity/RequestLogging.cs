using Serilog;
using Serilog.Events;

namespace CrochetSweett.Web.Activity;

/// <summary>
/// Teknik günlükte her istek tek satır: yol, sonuç, süre, kim (yönetici/ziyaretçi). Sorgu dizesi yazılmaz (sipariş anahtarı, arama).
/// Görsel, stil ve sağlık kontrolü istekleri sadece hata verirse görünür; yavaş istekler uyarı olur.
/// </summary>
public static class RequestLogging
{
    private const double SlowMilliseconds = 3000;

    public static IApplicationBuilder UseRequestLog(this IApplicationBuilder app) => app.UseSerilogRequestLogging(options =>
    {
        options.MessageTemplate = "{RequestMethod} {RequestPath} → {StatusCode} ({Elapsed:0} ms, {Visitor})";
        options.GetLevel = (context, elapsed, exception) => LevelOf(context.Request.Path, context.Response.StatusCode, elapsed, exception is not null);
        options.EnrichDiagnosticContext = (diagnostics, context) =>
            diagnostics.Set("Visitor", context.User.Identity?.IsAuthenticated == true ? "yönetici" : "ziyaretçi");
    });

    internal static LogEventLevel LevelOf(PathString path, int statusCode, double elapsed, bool failed)
    {
        if (failed || statusCode >= StatusCodes.Status500InternalServerError)
        {
            return LogEventLevel.Error;
        }

        if (elapsed >= SlowMilliseconds || statusCode == StatusCodes.Status429TooManyRequests)
        {
            return LogEventLevel.Warning;
        }

        var quiet = path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase) || Path.HasExtension(path.Value);
        return quiet ? LogEventLevel.Debug : LogEventLevel.Information;
    }
}
