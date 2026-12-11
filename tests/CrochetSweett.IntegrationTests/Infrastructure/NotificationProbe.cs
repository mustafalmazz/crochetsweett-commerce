using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>E-posta ve teklif testlerinin ortak yardımcıları: giden kutusu okuma, admin oturumu, özel sipariş talebi + teklif kurulumu.</summary>
internal static partial class NotificationProbe
{
    public static async Task<List<OutboxEmail>> OutboxAsync(SiteFactory factory, EmailKind kind, int referenceId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<OutboxEmail>().AsNoTracking().Where(e => e.Kind == kind && e.ReferenceId == referenceId).OrderBy(e => e.Id).ToListAsync();
    }

    public static async Task<List<OutboxEmail>> OutboxOfAsync(SiteFactory factory, int referenceId, params EmailKind[] kinds)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<OutboxEmail>().AsNoTracking().Where(e => e.ReferenceId == referenceId && kinds.Contains(e.Kind)).OrderBy(e => e.Id).ToListAsync();
    }

    /// <summary>Bir e-posta türünün bu kimlikle tek satırı olmasını bekler (diğer testlerin satırlarından etkilenmez).</summary>
    public static async Task<OutboxEmail> WaitForStatusAsync(SiteFactory factory, EmailKind kind, int referenceId, OutboxStatus status, int timeoutSeconds = 20)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (true)
        {
            var rows = await OutboxAsync(factory, kind, referenceId);
            if (rows.Count == 1 && rows[0].Status == status)
            {
                return rows[0];
            }

            if (DateTime.UtcNow > deadline)
            {
                var single = Assert.Single(rows);
                Assert.Equal(status, single.Status);
                return single;
            }

            await Task.Delay(100);
        }
    }

    public static async Task<int> OrderIdAsync(SiteFactory factory, string number)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.Where(o => o.Number == number).Select(o => o.Id).SingleAsync();
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SiteFactory, Task<HttpClient>> Admins = [];

    /// <summary>
    /// Giriş yapmış admin tarayıcısı. Giriş denemesi hız sınırlıdır; bu yüzden her test sınıfı (fixture) için bir kez girilir
    /// ve oturum o sınıfın testlerinde paylaşılır (testler sınıf içinde sırayla çalışır).
    /// </summary>
    public static Task<HttpClient> AdminAsync(SiteFactory factory) => Admins.GetValue(factory, LoginAsync);

    private static async Task<HttpClient> LoginAsync(SiteFactory factory)
    {
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        using var login = await PostAsync(client, "/admin/account/login", token, new()
        {
            ["Email"] = SiteFactory.AdminEmail,
            ["Password"] = SiteFactory.AdminPassword,
        });
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }

    public static string VersionOf(string html)
    {
        var match = VersionRegex().Match(html);
        Assert.True(match.Success, "Formda sürüm alanı yok.");
        return match.Groups["v"].Value;
    }

    // ---- Özel sipariş talebi ve teklif

    public sealed record QuoteRequest(int Id, string Number, string Email);

    /// <summary>Vitrin formundan bir özel sipariş talebi gönderir (ülke: Almanya).</summary>
    public static async Task<QuoteRequest> SubmitCustomRequestAsync(SiteFactory factory, string culture = "en")
    {
        var id = Guid.NewGuid().ToString("N")[..10];
        var path = culture == "tr" ? "/tr/ozel-siparis" : "/en/custom-order";
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, path);
        using var response = await MultipartForms.PostAsync(client, path, token, new()
        {
            ["Form.Name"] = "Can Yılmaz " + id,
            ["Form.Email"] = id + "@example.com",
            ["Form.Description"] = "A sage green bunny, 30 cm.",
            ["Form.CountryCode"] = "DE",
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var request = await scope.ServiceProvider.GetRequiredService<AppDbContext>().CustomRequests.AsNoTracking().SingleAsync(r => r.Email == id + "@example.com");
        return new QuoteRequest(request.Id, request.Number, request.Email);
    }

    public static Dictionary<string, string> QuoteFields(decimal amount, string currency = "USD", int days = 10, string? message = "Sage green, 30 cm.", bool notify = true) => new()
    {
        ["Amount"] = amount.ToString(CultureInfo.InvariantCulture),
        ["Currency"] = currency,
        ["ProductionDays"] = days.ToString(CultureInfo.InvariantCulture),
        ["Message"] = message ?? string.Empty,
        ["Notify"] = notify ? "true" : "false",
    };

    /// <summary>Admin teklifi kaydeder; müşteriye giden teklif bağlantısını (yol + ?key=...) döner.</summary>
    public static async Task<string> SaveQuoteAsync(SiteFactory factory, HttpClient admin, QuoteRequest request, Dictionary<string, string> fields)
    {
        var detailUrl = $"/admin/CustomRequests/Detail/{request.Id}";
        var detail = await GetHtmlAsync(admin, detailUrl);
        fields["version"] = VersionOf(detail);
        var token = await Forms.GetAntiforgeryTokenAsync(admin, detailUrl);
        using var response = await PostAsync(admin, $"/admin/CustomRequests/Quote/{request.Id}", token, fields);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return QuoteLinkOf(await GetHtmlAsync(admin, detailUrl));
    }

    public static string QuoteLinkOf(string adminDetailHtml)
    {
        var match = QuoteLinkRegex().Match(adminDetailHtml);
        Assert.True(match.Success, "Admin talep sayfasında teklif bağlantısı yok.");
        return match.Value;
    }

    /// <summary>Teklif sayfasındaki ödeme formunu Almanya adresiyle gönderir.</summary>
    public static async Task<HttpResponseMessage> PayQuoteAsync(HttpClient client, string quoteLink, Dictionary<string, string>? extra = null)
    {
        var token = await Forms.GetAntiforgeryTokenAsync(client, quoteLink);
        var fields = new Dictionary<string, string>(PaymentFlowClient.GermanAddress);
        if (extra is not null)
        {
            foreach (var (name, value) in extra)
            {
                fields[name] = value;
            }
        }

        return await PostAsync(client, quoteLink, token, fields);
    }

    [GeneratedRegex(@"name=""version"" value=""(?<v>[^""]*)""")]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"/(?:en/custom-order/quote|tr/ozel-siparis/teklif)/OS-[0-9]{4}-[A-Z0-9]{5}\?key=[A-Za-z0-9_-]{43}")]
    private static partial Regex QuoteLinkRegex();
}
