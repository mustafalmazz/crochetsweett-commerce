using CrochetSweett.Application.Activity;

namespace CrochetSweett.Web.Activity;

/// <summary>
/// İşlem kaydında "kim": giriş yapmış yönetici (e-postası), zamanlanmış iş ya da istek dışı iş ("Sistem"), diğer herkes "Müşteri".
/// IP adresi sadece yönetim tarafında yazılır (izinsiz girişi araştırmak için); müşterinin IP'si kaydedilmez.
/// </summary>
public sealed class HttpActivityActor(IHttpContextAccessor accessor) : IActivityActor
{
    public const string SystemName = "Sistem";
    public const string CustomerName = "Müşteri";
    public const string UnknownName = "Bilinmeyen kişi";

    public string Name
    {
        get
        {
            var context = accessor.HttpContext;
            if (context is null || context.Request.Path.StartsWithSegments("/jobs", StringComparison.OrdinalIgnoreCase))
            {
                return SystemName;
            }

            if (context.User.Identity is { IsAuthenticated: true, Name: { Length: > 0 } name })
            {
                return name;
            }

            return IsAdminPath(context) ? UnknownName : CustomerName;
        }
    }

    public string? Ip
    {
        get
        {
            var context = accessor.HttpContext;
            return context is not null && (IsAdminPath(context) || context.User.Identity?.IsAuthenticated == true)
                ? context.Connection.RemoteIpAddress?.ToString()
                : null;
        }
    }

    public string? TraceId => System.Diagnostics.Activity.Current?.TraceId.ToString() ?? accessor.HttpContext?.TraceIdentifier;

    private static bool IsAdminPath(HttpContext context) => context.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase);
}
