using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Admin siparişler: liste filtreleri, panel sayıları, durum ilerletme, kargoya verme ve eşzamanlılık.</summary>
public sealed partial class AdminOrdersTests : IClassFixture<PaymentSiteFactory>
{
    private readonly PaymentSiteFactory _factory;

    public AdminOrdersTests(PaymentSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    [Fact]
    public async Task Anonymous_visitor_is_redirected_to_login()
    {
        using var response = await _factory.CreateBrowser().GetAsync("/admin/orders");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/account/login", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Paid_order_is_listed_to_prepare_and_counted_on_the_dashboard()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, _) = await PaymentFlowClient.PaidOrderAsync(_factory, seed);
        var admin = await LoggedInAsync();

        var list = await GetHtmlAsync(admin, "/admin/orders");
        Assert.Contains(number, list, StringComparison.Ordinal);
        Assert.Contains("Ada Lovelace", list, StringComparison.Ordinal);
        Assert.Contains("Almanya", list, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", list, StringComparison.Ordinal);

        Assert.DoesNotContain(number, await GetHtmlAsync(admin, "/admin/orders?filter=PendingPayment"), StringComparison.Ordinal);
        Assert.Matches(@"stat__value"">[1-9]\d*</span>\s*<span>Hazırlanacak sipariş", await GetHtmlAsync(admin, "/admin"));
    }

    [Fact]
    public async Task Dashboard_lists_what_is_left_before_going_live()
    {
        var admin = await LoggedInAsync();

        var html = await GetHtmlAsync(admin, "/admin");

        Assert.Contains("Yayına hazırlık", html, StringComparison.Ordinal);
        Assert.Contains("Test modunda (sandbox)", html, StringComparison.Ordinal); // test ortamı sandbox adresinde
        Assert.Contains("Cloudinary ayarlı değil", html, StringComparison.Ordinal);
        Assert.Contains("Eksik: Ön Bilgilendirme Formu", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/admin/Legal\"", html, StringComparison.Ordinal);
        Assert.Contains("Site:PublicBaseUrl", html, StringComparison.Ordinal);
        Assert.Contains("/jobs/maintenance adresini saatte bir", html, StringComparison.Ordinal); // anahtar test ayarında var
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seller_moves_an_order_through_production_and_shipping()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, key) = await PaymentFlowClient.PaidOrderAsync(_factory, seed);
        var id = await IdOfAsync(number);
        var admin = await LoggedInAsync();
        var detailUrl = $"/admin/orders/detail/{id}";

        var detail = await GetHtmlAsync(admin, detailUrl);
        Assert.Contains("Ödendi", detail, StringComparison.Ordinal);
        Assert.Contains("Üretime başladım", detail, StringComparison.Ordinal);
        Assert.Contains("Unter den Linden 1", detail, StringComparison.Ordinal);

        using (var started = await PostAsync(admin, $"/admin/orders/status/{id}", await TokenAsync(admin, detailUrl), new()
        {
            ["to"] = nameof(OrderStatus.InProduction),
            ["version"] = VersionOf(detail),
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, started.StatusCode);
        }

        detail = await GetHtmlAsync(admin, detailUrl);
        Assert.Contains("Üretimde", detail, StringComparison.Ordinal);

        // Takip numarası olmadan kargoya verilemez.
        using (var missing = await PostAsync(admin, $"/admin/orders/ship/{id}", await TokenAsync(admin, detailUrl), new()
        {
            ["carrier"] = "PTT Kargo",
            ["version"] = VersionOf(detail),
        }))
        {
            Assert.Equal(HttpStatusCode.OK, missing.StatusCode);
            Assert.Contains("Takip numarasını yazın.", await ReadHtmlAsync(missing), StringComparison.Ordinal);
        }

        using (var shipped = await PostAsync(admin, $"/admin/orders/ship/{id}", await TokenAsync(admin, detailUrl), new()
        {
            ["carrier"] = "PTT Kargo",
            ["trackingNumber"] = "RR123456789TR",
            ["version"] = VersionOf(detail),
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, shipped.StatusCode);
        }

        Assert.Equal(OrderStatus.Shipped, await StatusAsync(number));

        // Müşteri kendi sipariş sayfasında takip bilgisini görür.
        var customerPage = await GetHtmlAsync(_factory.CreateBrowser(), $"/en/orders/{number}?key={key}");
        Assert.Contains("PTT Kargo · RR123456789TR", customerPage, StringComparison.Ordinal);
        Assert.Contains("Your order is on its way.", customerPage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Paid_status_cannot_be_set_by_hand()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        _factory.Gateway.IsConfigured = false; // ödeme alınmamış sipariş
        using var placed = await PaymentFlowClient.CheckoutAsync(_factory.CreateBrowser(), seed);
        var number = OrderNumberRegex().Match(placed.Headers.Location!.OriginalString).Value;
        var id = await IdOfAsync(number);
        var admin = await LoggedInAsync();
        var detailUrl = $"/admin/orders/detail/{id}";
        var detail = await GetHtmlAsync(admin, detailUrl);
        Assert.Contains("ödemesi henüz alınmadı", detail, StringComparison.Ordinal);

        using var response = await PostAsync(admin, $"/admin/orders/status/{id}", await TokenAsync(admin, detailUrl), new()
        {
            ["to"] = nameof(OrderStatus.Paid),
            ["version"] = VersionOf(detail),
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("elle verilemez", await ReadHtmlAsync(response), StringComparison.Ordinal);
        Assert.Equal(OrderStatus.PendingPayment, await StatusAsync(number));
    }

    [Fact]
    public async Task Stale_form_is_rejected_as_a_conflict()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, _) = await PaymentFlowClient.PaidOrderAsync(_factory, seed);
        var id = await IdOfAsync(number);
        var admin = await LoggedInAsync();
        var detailUrl = $"/admin/orders/detail/{id}";
        var staleVersion = VersionOf(await GetHtmlAsync(admin, detailUrl));

        using (var first = await PostAsync(admin, $"/admin/orders/status/{id}", await TokenAsync(admin, detailUrl), new()
        {
            ["to"] = nameof(OrderStatus.InProduction),
            ["version"] = staleVersion,
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        }

        using var second = await PostAsync(admin, $"/admin/orders/status/{id}", await TokenAsync(admin, detailUrl), new()
        {
            ["to"] = nameof(OrderStatus.Cancelled),
            ["version"] = staleVersion,
        });

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(OrderStatus.InProduction, await StatusAsync(number));
    }

    private static string VersionOf(string html)
    {
        var match = VersionRegex().Match(html);
        Assert.True(match.Success, "Formda sürüm alanı yok.");
        return match.Groups["v"].Value;
    }

    private static Task<string> TokenAsync(HttpClient client, string url) => Forms.GetAntiforgeryTokenAsync(client, url);

    private async Task<int> IdOfAsync(string number)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Orders.Where(o => o.Number == number).Select(o => o.Id).SingleAsync();
    }

    private async Task<OrderStatus> StatusAsync(string number)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Orders.Where(o => o.Number == number).Select(o => o.Status).SingleAsync();
    }

    private async Task<HttpClient> LoggedInAsync()
    {
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        using var login = await PostAsync(client, "/admin/account/login", token, new()
        {
            ["Email"] = SiteFactory.AdminEmail,
            ["Password"] = SiteFactory.AdminPassword,
        });
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }

    [GeneratedRegex(@"name=""version"" value=""(?<v>[^""]+)""")]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"CS-\d{4}-[2-9A-Z]{5}")]
    private static partial Regex OrderNumberRegex();
}
