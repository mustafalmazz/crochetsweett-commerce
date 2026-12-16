using System.Net;
using CrochetSweett.IntegrationTests.Infrastructure;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Admin kargo ücretleri ekranı ve ücretlerin ödeme sayfasına yansıması.</summary>
public sealed class AdminShippingTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Anonymous_visitor_is_redirected_to_login()
    {
        using var response = await factory.CreateBrowser().GetAsync("/admin/shipping");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/account/login", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lists_the_four_seeded_zones_without_inline_styles()
    {
        var client = await LoggedInAsync();

        var html = await GetHtmlAsync(client, "/admin/shipping");

        Assert.Contains("Türkiye", html, StringComparison.Ordinal);
        Assert.Contains("Avrupa", html, StringComparison.Ordinal);
        Assert.Contains("ABD ve Kanada", html, StringComparison.Ordinal);
        Assert.Contains("Dünyanın geri kalanı", html, StringComparison.Ordinal);
        Assert.Contains("Almanya", html, StringComparison.Ordinal);
        // Avrupa: satıcı yalnız dolar ücretini (30 $) görür/düzenler; TL ve euro karşılığı bilgi olarak yazılır.
        Assert.Contains("name=\"AmountUSD\" value=\"30\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"AmountTRY\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"AmountEUR\"", html, StringComparison.Ordinal);
        Assert.Contains("₺1.200", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saved_rates_and_free_shipping_limit_apply_at_checkout()
    {
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/shipping");

        // Dünya bölgesi (id 4): ₺ ücreti "99,90", 100 $ üstü ücretsiz.
        using var saved = await ShopClient.PostAsync(admin, "/admin/shipping/save/4", token, new()
        {
            ["AmountTRY"] = "99,90",
            ["AmountUSD"] = "12.5",
            ["FreeAboveUSD"] = "100",
            ["AmountEUR"] = "11",
        });
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains("kaydedildi", await GetHtmlAsync(admin, "/admin/shipping"), StringComparison.Ordinal);

        var seed = await StorefrontSeed.ProductAsync(factory);
        var shopper = factory.CreateBrowser();
        await AddToCartAsync(shopper, seed); // $65

        var below = await GetHtmlAsync(shopper, "/en/checkout/totals?Form.CountryCode=JP");
        Assert.Matches(@"Shipping</dt>\s*<dd>\$12.50</dd>", below);

        await AddToCartAsync(shopper, seed); // $130 ≥ $100
        var above = await GetHtmlAsync(shopper, "/en/checkout/totals?Form.CountryCode=JP");
        Assert.Matches(@"Shipping</dt>\s*<dd>Free</dd>", above);
        Assert.Matches(@"Total</dt>\s*<dd>\$130</dd>", above);
    }

    [Fact]
    public async Task Missing_or_invalid_rate_is_rejected_and_input_kept()
    {
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/shipping");

        using var missing = await ShopClient.PostAsync(admin, "/admin/shipping/save/2", token, new()
        {
            ["AmountUSD"] = "",
            ["FreeAboveUSD"] = "75",
            ["AmountTRY"] = "1300", // eski alanlar artık yok sayılır; dolar boşken TL tek başına yetmez
            ["AmountEUR"] = "28",
        });
        var html = await ReadHtmlAsync(missing);
        Assert.Equal(HttpStatusCode.OK, missing.StatusCode);
        Assert.Contains("Kargo ücretini dolar olarak girin", html, StringComparison.Ordinal);
        Assert.Contains("name=\"FreeAboveUSD\" value=\"75\"", html, StringComparison.Ordinal);

        using var negative = await ShopClient.PostAsync(admin, "/admin/shipping/save/2", token, new()
        {
            ["AmountUSD"] = "-5",
        });
        Assert.Contains("negatif olamaz", await ReadHtmlAsync(negative), StringComparison.Ordinal);

        // Hiçbiri kaydedilmedi.
        var after = await GetHtmlAsync(admin, "/admin/shipping");
        Assert.Contains("name=\"AmountUSD\" value=\"30\"", after, StringComparison.Ordinal);
        Assert.Contains("₺1.200", after, StringComparison.Ordinal);
    }

    private async Task<HttpClient> LoggedInAsync()
    {
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        using var login = await ShopClient.PostAsync(client, "/admin/account/login", token, new()
        {
            ["Email"] = SiteFactory.AdminEmail,
            ["Password"] = SiteFactory.AdminPassword,
        });
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }
}
