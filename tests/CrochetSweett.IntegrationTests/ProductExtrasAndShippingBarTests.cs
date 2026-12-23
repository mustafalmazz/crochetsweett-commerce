using System.Net;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Ürün sayfası: ölçü bölümü ve ilgili ürünler. Sepet/ödeme: ücretsiz kargo çubuğu. Site haritası: bilgi sayfaları.</summary>
public sealed class ProductExtrasAndShippingBarTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    // ---- Ürün sayfası

    [Fact]
    public async Task Size_and_materials_section_appears_only_when_filled()
    {
        var plain = await StorefrontSeed.ProductAsync(factory);
        var detailed = await StorefrontSeed.ProductAsync(factory);
        await SetSizeInfoAsync(detailed.ProductId, "Width 35 cm, 100% cotton", "En 35 cm, %100 pamuk");
        var client = factory.CreateBrowser();

        Assert.DoesNotContain("Size and materials", await GetHtmlAsync(client, $"/en/p/{plain.SlugEn}"), StringComparison.Ordinal);

        var en = await GetHtmlAsync(client, $"/en/p/{detailed.SlugEn}");
        Assert.Contains("Size and materials", en, StringComparison.Ordinal);
        Assert.Contains("Width 35 cm, 100% cotton", en, StringComparison.Ordinal);

        var tr = await GetHtmlAsync(client, $"/tr/p/{detailed.SlugTr}");
        Assert.Contains("En 35 cm, %100 pamuk", tr, StringComparison.Ordinal);
        Assert.DoesNotContain("Width 35 cm", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Related_products_show_others_from_the_category_but_not_the_product_itself_or_drafts()
    {
        var first = await StorefrontSeed.ProductAsync(factory);
        var second = await StorefrontSeed.ProductAsync(factory, categoryId: first.CategoryId);
        var draft = await StorefrontSeed.ProductAsync(factory, publish: false, categoryId: first.CategoryId);
        var client = factory.CreateBrowser();

        var html = await GetHtmlAsync(client, $"/en/p/{first.SlugEn}");

        var marker = html.IndexOf("id=\"related-title\"", StringComparison.Ordinal);
        Assert.True(marker > 0, "\"You may also like\" bölümü yok.");
        var related = html[marker..html.IndexOf("</section>", marker, StringComparison.Ordinal)];
        Assert.Contains("You may also like", related, StringComparison.Ordinal);
        Assert.Contains(second.NameEn, related, StringComparison.Ordinal);
        Assert.Contains($"/en/p/{second.SlugEn}", related, StringComparison.Ordinal);
        Assert.DoesNotContain(first.NameEn, related, StringComparison.Ordinal);
        Assert.DoesNotContain(draft.NameEn, html, StringComparison.Ordinal);

        var tr = await GetHtmlAsync(client, $"/tr/p/{first.SlugTr}");
        Assert.Contains(second.NameTr, tr[tr.IndexOf("id=\"related-title\"", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Craft_hours_saved_in_admin_appear_on_the_product_page_in_both_languages()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var shopper = factory.CreateBrowser();
        Assert.DoesNotContain("el emeği", await GetHtmlAsync(shopper, $"/tr/p/{seed.SlugTr}"), StringComparison.Ordinal);

        using var saved = await SaveDetailsAsync(seed, "8");
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        var tr = await GetHtmlAsync(shopper, $"/tr/p/{seed.SlugTr}");
        Assert.Contains("Yaklaşık 8 saatlik el emeği", tr, StringComparison.Ordinal);
        var en = await GetHtmlAsync(shopper, $"/en/p/{seed.SlugEn}");
        Assert.Contains("About 8 hours of handwork", en, StringComparison.Ordinal);

        // Satıcı formunda el emeği alanı yok; değer yalnızca Details adresiyle yazılır.
        var admin = await NotificationProbe.AdminAsync(factory);
        var edit = await GetHtmlAsync(admin, $"/admin/products/edit/{seed.ProductId}");
        Assert.DoesNotContain("name=\"CraftHours\"", edit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Product_page_has_no_handwork_line_when_craft_hours_are_empty()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        using var saved = await SaveDetailsAsync(seed, string.Empty);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        var shopper = factory.CreateBrowser();

        Assert.DoesNotContain("el emeği", await GetHtmlAsync(shopper, $"/tr/p/{seed.SlugTr}"), StringComparison.Ordinal);
        Assert.DoesNotContain("of handwork", await GetHtmlAsync(shopper, $"/en/p/{seed.SlugEn}"), StringComparison.Ordinal);
        Assert.Contains("product-facts", await GetHtmlAsync(shopper, $"/en/p/{seed.SlugEn}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Single_craft_hour_uses_the_singular_text()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        using var saved = await SaveDetailsAsync(seed, "1");
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        Assert.Contains("About 1 hour of handwork", await GetHtmlAsync(factory.CreateBrowser(), $"/en/p/{seed.SlugEn}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Craft_hours_above_the_limit_show_an_admin_error_and_are_not_saved()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        using var ok = await SaveDetailsAsync(seed, "8");
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);

        using var rejected = await SaveDetailsAsync(seed, "501");
        var html = await ReadHtmlAsync(rejected);

        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Contains("alert--error", html, StringComparison.Ordinal);
        Assert.Contains("El emeği", html, StringComparison.Ordinal);
        var tr = await GetHtmlAsync(factory.CreateBrowser(), $"/tr/p/{seed.SlugTr}");
        Assert.Contains("Yaklaşık 8 saatlik el emeği", tr, StringComparison.Ordinal);
        Assert.DoesNotContain("501", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Craft_hours_form_requires_a_logged_in_admin()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var anonymous = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(anonymous, "/admin/account/login");

        using var response = await PostAsync(anonymous, $"/admin/products/details/{seed.ProductId}", token, new() { ["CraftHours"] = "9" });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("Yaklaşık 9 saatlik", await GetHtmlAsync(anonymous, $"/tr/p/{seed.SlugTr}"), StringComparison.Ordinal);
    }

    // ---- Ücretsiz kargo çubuğu

    [Fact]
    public async Task Calculator_reports_threshold_and_remaining_amount()
    {
        await SetFreeAboveAsync("US", Currency.USD, 100m);
        await using var scope = factory.Services.CreateAsyncScope();
        var shipping = scope.ServiceProvider.GetRequiredService<IShippingCalculator>();

        var below = await shipping.FreeShippingAsync(" us ", new Money(65m, Currency.USD));
        var exactly = await shipping.FreeShippingAsync("US", new Money(100m, Currency.USD));
        var above = await shipping.FreeShippingAsync("US", new Money(130m, Currency.USD));

        Assert.NotNull(below);
        Assert.Equal(new Money(100m, Currency.USD), below.Threshold);
        Assert.Equal(new Money(35m, Currency.USD), below.Remaining);
        Assert.False(below.Reached);
        Assert.Equal(60, below.PercentStep);
        Assert.True(exactly!.Reached);
        Assert.True(above!.Reached);
        Assert.Equal(100, above.PercentStep);
    }

    [Fact]
    public async Task Calculator_returns_nothing_without_a_limit_or_for_an_unknown_country()
    {
        await SetFreeAboveAsync("US", Currency.USD, null);
        await using var scope = factory.Services.CreateAsyncScope();
        var shipping = scope.ServiceProvider.GetRequiredService<IShippingCalculator>();

        Assert.Null(await shipping.FreeShippingAsync("US", new Money(65m, Currency.USD)));
        Assert.Null(await shipping.FreeShippingAsync("ZZ", new Money(65m, Currency.USD)));
        Assert.Null(await shipping.FreeShippingAsync(string.Empty, new Money(65m, Currency.USD)));
    }

    [Fact]
    public async Task Cart_shows_the_remaining_amount_below_the_limit_and_the_reached_message_above_it()
    {
        await SetFreeAboveAsync("US", Currency.USD, 100m);
        var seed = await StorefrontSeed.ProductAsync(factory);
        var shopper = factory.CreateBrowser();
        await AddToCartAsync(shopper, seed); // $65

        var below = await GetHtmlAsync(shopper, "/en/cart");
        Assert.Contains("You're $35 away from free shipping", below, StringComparison.Ordinal);
        Assert.Contains("(United States: free over $100)", below, StringComparison.Ordinal);
        Assert.Contains("value=\"60\"", below, StringComparison.Ordinal);
        Assert.Contains("knit-bar--60", below, StringComparison.Ordinal);
        Assert.Contains("knit-bar__ball", below, StringComparison.Ordinal);
        Assert.DoesNotContain("knit-bar__bow", below, StringComparison.Ordinal);
        Assert.DoesNotContain("Shipping's on us!", below, StringComparison.Ordinal);

        await AddToCartAsync(shopper, seed); // $130
        var above = await GetHtmlAsync(shopper, "/en/cart");
        Assert.Contains("Shipping's on us! Your order qualifies for free shipping.", above, StringComparison.Ordinal);
        Assert.Contains("free-ship--done", above, StringComparison.Ordinal);
        Assert.Contains("knit-bar__bow", above, StringComparison.Ordinal);
        Assert.Contains("value=\"100\"", above, StringComparison.Ordinal);
        Assert.DoesNotContain("away from free shipping", above, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Turkish_cart_uses_the_lira_limit_of_the_turkey_zone()
    {
        await SetFreeAboveAsync("TR", Currency.TRY, 3000m);
        var seed = await StorefrontSeed.ProductAsync(factory);
        var shopper = factory.CreateBrowser();
        await AddToCartAsync(shopper, seed); // ₺2.150

        var below = await GetHtmlAsync(shopper, "/tr/cart");
        Assert.Contains("Ücretsiz kargoya ₺850 kaldı", below, StringComparison.Ordinal);
        Assert.Contains("₺3.000 ve üzeri ücretsiz", below, StringComparison.Ordinal);

        await SetFreeAboveAsync("TR", Currency.TRY, 2000m);
        var reached = await GetHtmlAsync(shopper, "/tr/cart");
        Assert.Contains("Kargo bizden! Siparişiniz ücretsiz kargoya hak kazandı.", reached, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cart_has_no_bar_when_the_zone_has_no_limit_and_an_empty_cart_has_none_either()
    {
        await SetFreeAboveAsync("US", Currency.USD, null);
        var seed = await StorefrontSeed.ProductAsync(factory);
        var shopper = factory.CreateBrowser();

        Assert.DoesNotContain("free-ship", await GetHtmlAsync(shopper, "/en/cart"), StringComparison.Ordinal);

        await AddToCartAsync(shopper, seed);
        Assert.DoesNotContain("free-ship", await GetHtmlAsync(shopper, "/en/cart"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Checkout_totals_show_the_same_bar_for_the_chosen_country()
    {
        await SetFreeAboveAsync("US", Currency.USD, 100m);
        var seed = await StorefrontSeed.ProductAsync(factory);
        var shopper = factory.CreateBrowser();
        await AddToCartAsync(shopper, seed); // $65

        var below = await GetHtmlAsync(shopper, "/en/checkout/totals?Form.CountryCode=US");
        Assert.Contains("You're $35 away from free shipping", below, StringComparison.Ordinal);
        Assert.Contains("value=\"60\"", below, StringComparison.Ordinal);
        Assert.DoesNotContain("United States: free over", below, StringComparison.Ordinal); // ülke zaten seçili

        await AddToCartAsync(shopper, seed); // $130
        var above = await GetHtmlAsync(shopper, "/en/checkout/totals?Form.CountryCode=US");
        Assert.Contains("Shipping's on us!", above, StringComparison.Ordinal);
        Assert.Matches(@"Shipping</dt>\s*<dd>Free</dd>", above);

        var noCountry = await GetHtmlAsync(shopper, "/en/checkout/totals");
        Assert.DoesNotContain("free-ship", noCountry, StringComparison.Ordinal);
    }

    // ---- Site haritası

    [Fact]
    public async Task Sitemap_always_lists_contact_and_custom_order_in_both_languages()
    {
        using var response = await factory.CreateBrowser().GetAsync("/sitemap.xml");
        var xml = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var path in new[] { "/en/contact", "/tr/iletisim", "/en/custom-order", "/tr/ozel-siparis" })
        {
            Assert.Contains($"<loc>https://localhost{path}</loc>", xml, StringComparison.Ordinal);
        }
    }

    // ---- Yardımcılar

    /// <summary>Admin "Bilgiler" formunu gönderir; ürünün mevcut ad/slug/açıklama değerleri korunur.</summary>
    private async Task<HttpResponseMessage> SaveDetailsAsync(StorefrontSeed.Seed seed, string craftHours)
    {
        var admin = await NotificationProbe.AdminAsync(factory);
        var editUrl = $"/admin/products/edit/{seed.ProductId}";
        var versionField = System.Text.RegularExpressions.Regex.Match(
            await admin.GetStringAsync(editUrl),
            "name=\"Version\" value=\"([^\"]*)\"",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        Assert.True(versionField.Success, "Formda sürüm alanı yok.");
        var version = versionField.Groups[1].Value;
        var token = await Forms.GetAntiforgeryTokenAsync(admin, editUrl);

        return await PostAsync(admin, $"/admin/products/details/{seed.ProductId}", token, new()
        {
            ["Version"] = version,
            ["CategoryId"] = seed.CategoryId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["NameTr"] = seed.NameTr,
            ["NameEn"] = seed.NameEn,
            ["SlugTr"] = seed.SlugTr,
            ["SlugEn"] = seed.SlugEn,
            ["DescriptionTr"] = "Geniş.",
            ["DescriptionEn"] = "Roomy.",
            ["ProductionDaysMin"] = "5",
            ["ProductionDaysMax"] = "7",
            ["SortOrder"] = "0",
            ["IsFeatured"] = "false",
            ["CraftHours"] = craftHours,
        });
    }

    private async Task SetSizeInfoAsync(int productId, string en, string tr)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = await db.Products.SingleAsync(p => p.Id == productId);
        product.UpdateDetails(
            product.CategoryId,
            product.Name,
            product.Slug,
            product.Description,
            product.CareNotes,
            product.ProductionDaysMin,
            product.ProductionDaysMax,
            product.IsFeatured,
            product.SortOrder,
            new LocalizedText(en, tr));
        await db.SaveChangesAsync();
    }

    /// <summary>Ülkenin kargo bölgesinde, o para biriminin ücretsiz kargo sınırını ayarlar (ücret aynı kalır).</summary>
    private async Task SetFreeAboveAsync(string countryCode, Currency currency, decimal? freeAbove)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var zones = await db.ShippingZones.OrderBy(z => z.SortOrder).ToListAsync();
        var zone = zones.FirstOrDefault(z => z.Lists(countryCode)) ?? zones.First(z => z.IsRestOfWorld);
        var rate = zone.RateIn(currency) ?? throw new InvalidOperationException($"{zone.Name}: {currency} ücreti yok.");
        zone.SetRate(currency, rate.Amount, freeAbove);
        await db.SaveChangesAsync();
    }
}

/// <summary>Site haritasında Hakkımızda ve SSS ancak içerik girilince yer alır.</summary>
public sealed class SitemapInfoPagesTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task About_and_faq_enter_the_sitemap_only_after_they_are_written()
    {
        var browser = factory.CreateBrowser();
        var before = await browser.GetStringAsync("/sitemap.xml");
        Assert.DoesNotContain("/en/about", before, StringComparison.Ordinal);
        Assert.DoesNotContain("/tr/hakkimizda", before, StringComparison.Ordinal);
        Assert.DoesNotContain("/en/faq", before, StringComparison.Ordinal);
        Assert.DoesNotContain("/tr/sss", before, StringComparison.Ordinal);
        Assert.Contains("/en/contact", before, StringComparison.Ordinal);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var content = scope.ServiceProvider.GetRequiredService<ISiteContentService>();
            Assert.True((await content.SaveAboutAsync("Hakkimizda", "About us", null)).Succeeded);
            Assert.True((await content.SaveFaqAsync(null, new FaqInput { QuestionEn = "Q?", QuestionTr = "S?", AnswerEn = "A", AnswerTr = "C" })).Succeeded);
        }

        var after = await browser.GetStringAsync("/sitemap.xml");
        Assert.Contains("<loc>https://localhost/en/about</loc>", after, StringComparison.Ordinal);
        Assert.Contains("<loc>https://localhost/tr/hakkimizda</loc>", after, StringComparison.Ordinal);
        Assert.Contains("<loc>https://localhost/en/faq</loc>", after, StringComparison.Ordinal);
        Assert.Contains("<loc>https://localhost/tr/sss</loc>", after, StringComparison.Ordinal);
    }
}
