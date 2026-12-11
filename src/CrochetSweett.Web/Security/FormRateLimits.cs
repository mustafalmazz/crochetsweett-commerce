using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace CrochetSweett.Web.Security;

/// <summary>
/// Müşteri formları için IP başına istek sınırı (spam ve depoya dosya yağdırmaya karşı).
/// "RateLimits:FormScale" sınırları çarpar (testlerde yüksek tutulur); varsayılan 1.
/// </summary>
public static class FormRateLimits
{
    public const string Contact = "form-contact";
    public const string CustomRequest = "form-custom-request";
    public const string Review = "form-review";

    public static void AddFormPolicies(this RateLimiterOptions options, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(configuration);

        var scale = Math.Max(1, configuration.GetValue("RateLimits:FormScale", 1));
        Add(options, Contact, 5 * scale, TimeSpan.FromMinutes(10));
        Add(options, CustomRequest, 3 * scale, TimeSpan.FromMinutes(10));
        Add(options, Review, 10 * scale, TimeSpan.FromHours(1));
    }

    private static void Add(RateLimiterOptions options, string policy, int permits, TimeSpan window) =>
        options.AddPolicy(policy, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window }));
}
