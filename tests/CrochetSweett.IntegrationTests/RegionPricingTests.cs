using System.Globalization;
using System.Net;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>Bölgeye göre fiyat: bölge farkı, ürüne özel fiyat, Türkiye için TL ve ödemede ülke değişince görülen tutar.</summary>
public sealed class RegionPricingTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Mixed_zones_were_split_into_seven_regions_with_their_currencies()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var zones = await scope.ServiceProvider.GetRequiredService<IShippingAdminService>().ListAsync();

        Assert.Equal(["Türkiye", "ABD", "Kanada", "İngiltere", "Avrupa", "Avustralya", "Dünyanın geri kalanı"], zones.Select(z => z.Name));
        Assert.Equal([Currency.TRY, Currency.USD, Currency.USD, Currency.USD, Currency.EUR, Currency.USD, Currency.USD], zones.Select(z => z.Currency));
        Assert.Equal(["CA"], zones[2].CountryCodes);
        Assert.DoesNotContain("GB", zones[4].CountryCodes);
        // Ayrılan bölge kargo ücretini geldiği bölgeden aldı.
        Assert.Equal(30m, zones[3].Rates.Single(r => r.Currency == Currency.USD).Amount);
        Assert.Equal(40m, zones[5].Rates.Single(r => r.Currency == Currency.USD).Amount);
    }

    [Fact]
    public async Task Seller_sets_percent_own_price_and_lira_price_and_each_country_sees_its_own()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var admin = await NotificationProbe.AdminAsync(factory);
        var canada = await ZoneIdAsync("CA");
        var britain = await ZoneIdAsync("GB");

        // Kanada %20 farklı; İngiltere'de bu ürün 99 $; Türkiye 1.490 ₺.
        using (var zone = await ShopClient.PostAsync(admin, $"/admin/shipping/save/{canada}", await TokenAsync(admin, "/admin/shipping"), new() { ["Amount"] = "35", ["PricePercent"] = "20" }))
        {
            Assert.Equal(HttpStatusCode.Redirect, zone.StatusCode);
        }

        using (var saved = await SaveAsync(admin, seed, ("Regional.Turkey", "1490"), ("Regional.Zones[0].ZoneId", Text(britain)), ("Regional.Zones[0].Amount", "99")))
        {
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

        // Beden farkı (5 $) da bölge farkını alır: 60 → 72, 5 → 6.
        Assert.Contains("$78", await ProductPageAsync(seed, "CA"), StringComparison.Ordinal);
        Assert.Contains("$99", await ProductPageAsync(seed, "GB"), StringComparison.Ordinal);
        Assert.Contains("$60", await ProductPageAsync(seed, "US"), StringComparison.Ordinal);
        Assert.Contains("₺1,490", await ProductPageAsync(seed, "TR"), StringComparison.Ordinal);

        // Liste kartı, ürün sayfasıyla aynı taban fiyatı gösterir.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<IProductCatalog>();
            var markets = scope.ServiceProvider.GetRequiredService<IMarketResolver>();
            async Task<Money> CardAsync(string country) =>
                Assert.Single(await catalog.ListByCategoryAsync("en", seed.CategoryId, await markets.ForCountryAsync(country))).Price;
            Assert.Equal(new Money(72m, Currency.USD), await CardAsync("CA"));
            Assert.Equal(new Money(99m, Currency.USD), await CardAsync("GB"));
            Assert.Equal(new Money(60m, Currency.USD), await CardAsync("BR"));
        }

        // Panel: yazılan fiyatlar formda durur; boş bırakılınca otomatiğe döner.
        var edit = await ShopClient.GetHtmlAsync(admin, $"/admin/products/edit/{seed.ProductId}");
        Assert.Matches("name=\"Regional.Turkey\" value=\"1490\"", edit);
        Assert.Contains("Müşteri $99 görür (özel fiyat)", edit, StringComparison.Ordinal);
        Assert.Contains("Müşteri $72 görür (fark %20)", edit, StringComparison.Ordinal);

        using (var wrong = await SaveAsync(admin, seed, ("Regional.Turkey", "0")))
        {
            Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
            Assert.Contains("Fiyat sıfırdan büyük olmalı", await ShopClient.ReadHtmlAsync(wrong), StringComparison.Ordinal);
        }

        using (var cleared = await SaveAsync(admin, seed, ("Regional.Turkey", ""), ("Regional.Zones[0].ZoneId", Text(britain)), ("Regional.Zones[0].Amount", "")))
        {
            Assert.Equal(HttpStatusCode.Redirect, cleared.StatusCode);
        }

        var view = await PricingSeed.ViewAsync(factory, seed.ProductId);
        Assert.Null(view.TurkeyPrice);
        Assert.Equal(2400m, PricingSeed.Amount(view, Currency.TRY)); // 60 × 40
        Assert.All(view.Regions, r => Assert.Null(r.Own));
    }

    [Fact]
    public async Task Customer_is_never_charged_a_total_they_have_not_seen()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await ShopClient.AddToCartAsync(client, seed);

        // Sayfa ABD toplamıyla açıldı (65 + 35); müşteri JS olmadan Almanya'yı seçip gönderdi.
        var form = new Dictionary<string, string>(PaymentFlowClient.GermanAddress) { ["Form.Email"] = "seen-total@example.com", ["Form.SeenTotal"] = "100.00 USD" };
        using (var stopped = await ShopClient.PostAsync(client, "/en/checkout", await TokenAsync(client, "/en/checkout"), form))
        {
            var html = await ShopClient.ReadHtmlAsync(stopped);
            Assert.Equal(HttpStatusCode.OK, stopped.StatusCode);
            Assert.Contains("The total was updated for your country: €87.50", html, StringComparison.Ordinal);
            Assert.Contains("name=\"Form.SeenTotal\" id=\"seen-total\" value=\"87.50 EUR\"", html, StringComparison.Ordinal);
            Assert.Contains("Ada Lovelace", html, StringComparison.Ordinal); // yazdıkları durur
        }

        Assert.Equal(0, await OrdersOfAsync("seen-total@example.com"));

        form["Form.SeenTotal"] = "87.50 EUR";
        using var placed = await ShopClient.PostAsync(client, "/en/checkout", await TokenAsync(client, "/en/checkout"), form);
        Assert.Equal(HttpStatusCode.Redirect, placed.StatusCode);
        Assert.Equal(1, await OrdersOfAsync("seen-total@example.com"));
    }

    [Fact]
    public async Task Country_chosen_at_checkout_refreshes_line_prices_and_is_remembered_in_the_shop()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await ShopClient.AddToCartAsync(client, seed);

        var live = await ShopClient.GetHtmlAsync(client, "/en/checkout/totals?Form.CountryCode=DE");
        Assert.Contains("Prices updated for Germany", live, StringComparison.Ordinal);
        Assert.Matches("id=\"summary-lines\" hx-swap-oob=\"true\"[\\s\\S]*€59.50", live);
        Assert.Contains("value=\"87.50 EUR\" hx-swap-oob=\"true\"", live, StringComparison.Ordinal);

        Assert.Contains("€59.50", await ShopClient.GetHtmlAsync(client, "/en/cart"), StringComparison.Ordinal);
        Assert.DoesNotContain("Prices updated for", await ShopClient.GetHtmlAsync(client, "/en/checkout/totals?Form.CountryCode=FR"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Turkish_and_english_texts_are_saved_separately_and_english_falls_back_to_turkish()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var admin = await NotificationProbe.AdminAsync(factory);

        using (var both = await SaveAsync(admin, seed, ("NameEn", "Sun Bag"), ("DescriptionEn", "Hand crocheted.")))
        {
            Assert.Equal(HttpStatusCode.Redirect, both.StatusCode);
        }

        var details = (await PricingSeed.ViewAsync(factory, seed.ProductId)).Details;
        Assert.Equal(("Güneş", "Sun Bag"), (details.NameTr, details.NameEn));
        Assert.Equal(("Elde örüldü.", "Hand crocheted."), (details.DescriptionTr, details.DescriptionEn));

        using (var single = await SaveAsync(admin, seed, ("NameEn", " "), ("DescriptionEn", "")))
        {
            Assert.Equal(HttpStatusCode.Redirect, single.StatusCode);
        }

        details = (await PricingSeed.ViewAsync(factory, seed.ProductId)).Details;
        Assert.Equal(("Güneş", "Elde örüldü."), (details.NameEn, details.DescriptionEn));
    }

    private async Task<string> ProductPageAsync(StorefrontSeed.Seed seed, string country)
    {
        var client = factory.CreateBrowser();
        using var chosen = await ShopClient.PostAsync(client, "/en/Country/Set", await TokenAsync(client, "/en"), new() { ["country"] = country });
        Assert.Equal(HttpStatusCode.Redirect, chosen.StatusCode);
        var page = await ShopClient.GetHtmlAsync(client, $"/en/p/{seed.SlugEn}");
        return page + await ShopClient.GetHtmlAsync(client, $"/en/p/{seed.SlugEn}/price?g{seed.ColorGroupId}={seed.BerryId}&g{seed.SizeGroupId}={seed.LargeId}");
    }

    private async Task<HttpResponseMessage> SaveAsync(HttpClient admin, StorefrontSeed.Seed seed, params (string Key, string Value)[] extra)
    {
        var fields = new Dictionary<string, string>
        {
            ["Version"] = (await PricingSeed.ViewAsync(factory, seed.ProductId)).Version,
            ["Name"] = "Güneş",
            ["Description"] = "Elde örüldü.",
            ["CategoryId"] = Text(seed.CategoryId),
            ["Production"] = "1-3",
            ["Prices[0].Currency"] = "USD",
            ["Prices[0].Amount"] = "60",
        };
        foreach (var (key, value) in extra)
        {
            fields[key] = value;
        }

        return await ShopClient.PostAsync(admin, $"/admin/products/save/{seed.ProductId}", await TokenAsync(admin, $"/admin/products/edit/{seed.ProductId}"), fields);
    }

    private async Task<int> ZoneIdAsync(string country)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IMarketResolver>().ForCountryAsync(country)).ZoneId!.Value;
    }

    private async Task<int> OrdersOfAsync(string email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.CountAsync(o => o.Email == email);
    }

    private static Task<string> TokenAsync(HttpClient client, string page) => Forms.GetAntiforgeryTokenAsync(client, page);

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
}
