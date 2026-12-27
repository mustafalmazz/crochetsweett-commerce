using System.Net;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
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
    public async Task Lists_the_seven_zones_without_inline_styles()
    {
        var client = await LoggedInAsync();

        var html = await GetHtmlAsync(client, "/admin/shipping");

        Assert.Contains("Türkiye", html, StringComparison.Ordinal);
        Assert.Contains("Avrupa", html, StringComparison.Ordinal);
        Assert.DoesNotContain("ABD ve Kanada", html, StringComparison.Ordinal);
        foreach (var zone in new[] { "ABD", "Kanada", "İngiltere", "Avustralya" })
        {
            Assert.Contains($"class=\"h3\">{zone}</h3>", html, StringComparison.Ordinal);
        }

        Assert.Contains("Dünyanın geri kalanı", html, StringComparison.Ordinal);
        Assert.Contains("Almanya", html, StringComparison.Ordinal);
        // Avrupa: satıcı dolar yazar (30 $), müşteri euro görür. Türkiye: TL yazılır, fiyat farkı alanı yoktur.
        Assert.Contains("name=\"Amount\" value=\"30\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"AmountTRY\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"AmountEUR\"", html, StringComparison.Ordinal);
        Assert.Matches("Müşteri €2[78] görür", html); // 28 başlangıç verisi; sınıftaki başka bir kayıttan sonra kurla 27
        Assert.Contains("name=\"Amount\" value=\"150\"", html, StringComparison.Ordinal);
        Assert.Equal(6, html.Split("name=\"PricePercent\"").Length - 1);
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
            ["Amount"] = "12.5",
            ["AmountEUR"] = "11",
        });
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        using var limited = await SaveLimitsAsync(admin, token, (4, true, "100"));
        Assert.Equal(HttpStatusCode.Redirect, limited.StatusCode);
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
            ["Amount"] = "",
            ["AmountTRY"] = "1300", // eski alanlar artık yok sayılır; dolar boşken TL tek başına yetmez
            ["AmountEUR"] = "28",
        });
        var html = await ReadHtmlAsync(missing);
        Assert.Equal(HttpStatusCode.OK, missing.StatusCode);
        Assert.Contains("Kargo ücretini dolar olarak girin", html, StringComparison.Ordinal);

        using var negative = await ShopClient.PostAsync(admin, "/admin/shipping/save/2", token, new()
        {
            ["Amount"] = "-5",
        });
        Assert.Contains("negatif olamaz", await ReadHtmlAsync(negative), StringComparison.Ordinal);

        // Hiçbiri kaydedilmedi.
        var after = await GetHtmlAsync(admin, "/admin/shipping");
        Assert.Contains("name=\"Amount\" value=\"30\"", after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Free_limits_of_all_zones_are_saved_together_and_a_closed_switch_removes_the_limit()
    {
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/shipping");

        // Kapalı satırda kalan yazı ("abc") kaydı engellemez.
        using var saved = await SaveLimitsAsync(admin, token, (1, true, "3300"), (2, true, "150"), (3, false, "abc"));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Equal((83m, 3300m), await LimitAsync(1)); // Türkiye TL yazılır; 3300 / 40 = 82,5 → 83 $
        Assert.Equal((150m, 6000m), await LimitAsync(2));
        Assert.Equal((null, null), await LimitAsync(3));

        var html = await GetHtmlAsync(admin, "/admin/shipping");
        Assert.Contains("name=\"limits[0].AmountUsd\" value=\"3300\"", html, StringComparison.Ordinal);
        Assert.Contains("Ücretsiz kargo sınırları kaydedildi.", html, StringComparison.Ordinal);

        // Ücret kaydı sınırı silmez.
        using var rate = await ShopClient.PostAsync(admin, "/admin/shipping/save/1", token, new() { ["Amount"] = "240" });
        Assert.Equal(HttpStatusCode.Redirect, rate.StatusCode);
        Assert.Equal((83m, 3300m), await LimitAsync(1));

        using var closed = await SaveLimitsAsync(admin, token, (1, false, "3300"), (2, false, ""));
        Assert.Equal(HttpStatusCode.Redirect, closed.StatusCode);
        Assert.Equal((null, null), await LimitAsync(1));
        Assert.Equal((null, null), await LimitAsync(2));
    }

    [Theory]
    [InlineData("", "Tutarı yazın ya da anahtarı kapatın.")]
    [InlineData("0", "0'dan büyük olmalı")]
    [InlineData("-5", "0'dan büyük olmalı")]
    public async Task One_wrong_limit_saves_none_and_keeps_what_was_typed(string wrong, string message)
    {
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/shipping");
        using var reset = await SaveLimitsAsync(admin, token, (1, false, ""), (2, false, ""));

        using var response = await SaveLimitsAsync(admin, token, (1, true, "90"), (2, true, wrong));
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(message, html, StringComparison.Ordinal);
        Assert.Contains("name=\"limits[0].AmountUsd\" value=\"90\"", html, StringComparison.Ordinal);
        Assert.Equal((null, null), await LimitAsync(1));
    }

    [Fact]
    public async Task Unknown_or_repeated_zone_is_refused()
    {
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/shipping");

        using var unknown = await SaveLimitsAsync(admin, token, (999, true, "90"));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        using var repeated = await SaveLimitsAsync(admin, token, (2, true, "90"), (2, true, "95"));
        Assert.Equal(HttpStatusCode.BadRequest, repeated.StatusCode);
    }

    private static Task<HttpResponseMessage> SaveLimitsAsync(HttpClient admin, string token, params (int Zone, bool On, string Amount)[] rows)
    {
        var form = new Dictionary<string, string>();
        for (var i = 0; i < rows.Length; i++)
        {
            form[$"limits[{i}].ZoneId"] = rows[i].Zone.ToString(System.Globalization.CultureInfo.InvariantCulture);
            form[$"limits[{i}].AmountUsd"] = rows[i].Amount;
            if (rows[i].On)
            {
                form[$"limits[{i}].Enabled"] = "true";
            }
        }

        return ShopClient.PostAsync(admin, "/admin/shipping/savefreelimits", token, form);
    }

    private async Task<(decimal? Usd, decimal? Try)> LimitAsync(int zoneId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var zone = (await scope.ServiceProvider.GetRequiredService<IShippingAdminService>().ListAsync()).Single(z => z.Id == zoneId);
        return (zone.Rates.Single(r => r.Currency == Currency.USD).FreeAbove, zone.Rates.Single(r => r.Currency == Currency.TRY).FreeAbove);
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
