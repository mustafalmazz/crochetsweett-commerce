using System.Net;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.PricingSeed;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// Satıcı sadece dolar girer; TL ve euro kurla (testte 1 $ = 40 ₺ = 0,9 €) hesaplanır: TL 100 ve üstünde 10'un katına,
/// altında tama; euro tama, hepsi yukarı yuvarlanır. Bu sınıfın testleri kuru değiştirmez.
/// </summary>
public sealed class PricingTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Dollar_price_from_the_admin_form_computes_try_and_eur_and_the_storefront_shows_them_without_cents()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var admin = await NotificationProbe.AdminAsync(factory);

        // 60,50 $ → 2.420 ₺ (tam 10'un katı), 54,45 € → 55 €.
        using var saved = await SaveUsdAsync(admin, seed.ProductId, "60.50");
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        var view = await ViewAsync(factory, seed.ProductId);
        Assert.Equal(60.50m, Amount(view, Currency.USD));
        Assert.Equal(2420m, Amount(view, Currency.TRY));
        Assert.Equal(55m, Amount(view, Currency.EUR));

        var client = factory.CreateBrowser();
        var tr = await GetHtmlAsync(client, $"/tr/p/{seed.SlugTr}");
        Assert.Contains("₺2.420", tr, StringComparison.Ordinal);
        Assert.DoesNotContain("₺2.420,", tr, StringComparison.Ordinal);

        var en = await GetHtmlAsync(client, $"/en/p/{seed.SlugEn}");
        Assert.Contains("$60.50", en, StringComparison.Ordinal);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/en/p/{seed.SlugEn}");
        request.Headers.Add("Cookie", "cs_country=DE");
        using var euro = await client.SendAsync(request);
        var euroHtml = WebUtility.HtmlDecode(await euro.Content.ReadAsStringAsync());
        Assert.Contains("€55", euroHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("€55,", euroHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("€55.", euroHtml, StringComparison.Ordinal);
    }

    private async Task<HttpResponseMessage> SaveUsdAsync(HttpClient admin, int productId, string usd) =>
        await ShopClient.PostAsync(admin, $"/admin/products/prices/{productId}", await Forms.GetAntiforgeryTokenAsync(admin, $"/admin/products/edit/{productId}"), new()
        {
            ["Version"] = (await ViewAsync(factory, productId)).Version,
            ["Prices[0].Currency"] = "USD",
            ["Prices[0].Amount"] = usd,
        });

    [Fact]
    public async Task Try_and_eur_amounts_sent_with_the_form_are_ignored()
    {
        var productId = await DraftAsync(factory);
        var admin = await NotificationProbe.AdminAsync(factory);
        var version = (await ViewAsync(factory, productId)).Version;

        using var saved = await ShopClient.PostAsync(admin, $"/admin/products/prices/{productId}", await Forms.GetAntiforgeryTokenAsync(admin, $"/admin/products/edit/{productId}"), new()
        {
            ["Version"] = version,
            ["Prices[0].Currency"] = "USD",
            ["Prices[0].Amount"] = "10",
            ["Prices[1].Currency"] = "TRY",
            ["Prices[1].Amount"] = "99999",
            ["Prices[2].Currency"] = "EUR",
            ["Prices[2].Amount"] = "88888",
        });

        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        var view = await ViewAsync(factory, productId);
        Assert.Equal(10m, Amount(view, Currency.USD));
        Assert.Equal(400m, Amount(view, Currency.TRY));
        Assert.Equal(9m, Amount(view, Currency.EUR));
    }

    [Fact]
    public async Task Compare_at_price_is_converted_and_dropped_when_rounding_makes_it_no_higher_than_the_price()
    {
        var productId = await DraftAsync(factory);

        // 0,60 $ → 24 ₺ / 1 € ; eski fiyat 0,65 $ → 26 ₺ (büyük, görünür) / 1 € (eşit, düşer).
        await SetUsdAsync(factory, productId, 0.60m, 0.65m);

        var view = await ViewAsync(factory, productId);
        Assert.Equal(24m, Amount(view, Currency.TRY));
        Assert.Equal(1m, Amount(view, Currency.EUR));
        Assert.Equal(0.65m, view.Prices.Single(p => p.Currency == Currency.USD).CompareAtAmount);
        Assert.Equal(26m, view.Prices.Single(p => p.Currency == Currency.TRY).CompareAtAmount);
        Assert.Null(view.Prices.Single(p => p.Currency == Currency.EUR).CompareAtAmount);
    }

    [Fact]
    public async Task Option_adjustment_in_dollars_gets_try_and_eur_equivalents()
    {
        var productId = await DraftAsync(factory);
        await SetUsdAsync(factory, productId, 20m);

        // 3,30 $ → 132 → 140 ₺ (10'un katına yukarı), 2,97 € → 3 €.
        await AddOptionAsync(factory, productId, 3.30m);

        var view = await ViewAsync(factory, productId);
        Assert.Equal(3.30m, Adjustment(view, Currency.USD));
        Assert.Equal(140m, Adjustment(view, Currency.TRY));
        Assert.Equal(3m, Adjustment(view, Currency.EUR));
    }

    [Fact]
    public async Task Shipping_fee_and_free_limit_in_dollars_compute_try_and_eur_and_ignore_other_inputs()
    {
        var admin = await NotificationProbe.AdminAsync(factory);
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/shipping");

        // Dünya bölgesi (id 4): 12,50 $ ücret, 100 $ üstü ücretsiz.
        using var saved = await ShopClient.PostAsync(admin, "/admin/shipping/save/4", token, new()
        {
            ["Amount"] = "12.5",
            ["AmountTRY"] = "1",
            ["AmountEUR"] = "1",
        });
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        using var limited = await ShopClient.PostAsync(admin, "/admin/shipping/savefreelimits", token, new()
        {
            ["limits[0].ZoneId"] = "4",
            ["limits[0].Enabled"] = "true",
            ["limits[0].AmountUsd"] = "100",
            ["limits[0].AmountTry"] = "1",
        });
        Assert.Equal(HttpStatusCode.Redirect, limited.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var zone = (await scope.ServiceProvider.GetRequiredService<IShippingAdminService>().ListAsync()).Single(z => z.Id == 4);
        var usd = zone.Rates.Single(r => r.Currency == Currency.USD);
        var tryRate = zone.Rates.Single(r => r.Currency == Currency.TRY);
        var eur = zone.Rates.Single(r => r.Currency == Currency.EUR);

        Assert.Equal((12.5m, 100m), (usd.Amount, usd.FreeAbove));
        Assert.Equal((500m, 4000m), (tryRate.Amount, tryRate.FreeAbove)); // 12,5 × 40 ; 100 × 40
        Assert.Equal((12m, 90m), (eur.Amount, eur.FreeAbove)); // 11,25 → 12 ; 90

        // Yönetici sayfasında yazılan dolar tutarı görünür.
        var html = await GetHtmlAsync(admin, "/admin/shipping");
        Assert.Contains("name=\"Amount\" value=\"12,5\"", html, StringComparison.Ordinal);
    }
}
