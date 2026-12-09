using System.Net;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>Vitrin ürün sayfaları: gerçek SQL Server + gerçek HTTP hattı. HTML, Razor kodlamasından (ör. ₺ → &#x20BA;) arındırılarak okunur.</summary>
public sealed class StorefrontCatalogTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Category_page_lists_published_products_and_hides_drafts()
    {
        var published = await SeedAsync();
        var draft = await SeedAsync(publish: false, categoryId: published.CategoryId);

        var html = await GetHtmlAsync($"/en/c/{published.CategorySlugEn}");

        Assert.Contains(published.NameEn, html, StringComparison.Ordinal);
        Assert.Contains($"/en/p/{published.SlugEn}", html, StringComparison.Ordinal);
        Assert.DoesNotContain(draft.NameEn, html, StringComparison.Ordinal);
        Assert.Contains("$60", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Product_page_shows_language_and_currency_specific_content()
    {
        var seed = await SeedAsync();

        var en = await GetHtmlAsync($"/en/p/{seed.SlugEn}");
        Assert.Contains($"<h1>{seed.NameEn}</h1>", en, StringComparison.Ordinal);
        Assert.Contains("$60", en, StringComparison.Ordinal);
        Assert.Contains("ships in 5–7 days", en, StringComparison.Ordinal);
        Assert.Contains($"hreflang=\"tr\" href=\"https://localhost/tr/p/{seed.SlugTr}\"", en, StringComparison.Ordinal);
        Assert.Contains("fetchpriority=\"high\"", en, StringComparison.Ordinal);

        var tr = await GetHtmlAsync($"/tr/p/{seed.SlugTr}");
        Assert.Contains($"<h1>{seed.NameTr}</h1>", tr, StringComparison.Ordinal);
        Assert.Contains("₺2.000", tr, StringComparison.Ordinal);
        Assert.Contains("5–7 günde kargoda", tr, StringComparison.Ordinal);
        Assert.Contains($"hreflang=\"en\" href=\"https://localhost/en/p/{seed.SlugEn}\"", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Product_page_uses_currency_from_cookie()
    {
        var seed = await SeedAsync();

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false,
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/en/p/{seed.SlugEn}");
        request.Headers.Add("Cookie", "cs_currency=EUR");
        using var response = await client.SendAsync(request);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("€55", html, StringComparison.Ordinal);
        Assert.DoesNotContain("$60", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Draft_and_unknown_products_return_404()
    {
        var draft = await SeedAsync(publish: false);
        var client = factory.CreateBrowser();

        using var draftEn = await client.GetAsync($"/en/p/{draft.SlugEn}");
        using var draftTr = await client.GetAsync($"/tr/p/{draft.SlugTr}");
        using var unknown = await client.GetAsync("/en/p/no-such-product-" + Guid.NewGuid().ToString("N"));
        using var unknownPrice = await client.GetAsync("/en/p/no-such-product/price");

        Assert.Equal(HttpStatusCode.NotFound, draftEn.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, draftTr.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownPrice.StatusCode);
    }

    [Fact]
    public async Task Price_endpoint_adds_option_adjustments_and_falls_back_to_base_price()
    {
        var seed = await SeedAsync();

        var adjusted = await GetHtmlAsync($"/en/p/{seed.SlugEn}/price?v={seed.BerryId}&v={seed.LargeId}");
        Assert.Contains("$65", adjusted, StringComparison.Ordinal);

        var viaGroups = await GetHtmlAsync($"/en/p/{seed.SlugEn}/price?g{seed.ColorGroupId}={seed.BerryId}&g{seed.SizeGroupId}={seed.LargeId}");
        Assert.Contains("$65", viaGroups, StringComparison.Ordinal);

        var tryPrice = await GetHtmlAsync($"/tr/p/{seed.SlugTr}/price?v={seed.BerryId}&v={seed.LargeId}");
        Assert.Contains("₺2.150", tryPrice, StringComparison.Ordinal);

        var unknownValue = await GetHtmlAsync($"/en/p/{seed.SlugEn}/price?v=999999&v={seed.LargeId}");
        Assert.Contains("$60", unknownValue, StringComparison.Ordinal);

        var missingRequired = await GetHtmlAsync($"/en/p/{seed.SlugEn}/price?v={seed.LargeId}");
        Assert.Contains("$60", missingRequired, StringComparison.Ordinal);

        var garbage = await GetHtmlAsync($"/en/p/{seed.SlugEn}/price?v=abc");
        Assert.Contains("$60", garbage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Featured_product_appears_on_home_page()
    {
        var seed = await SeedAsync(featured: true);

        var html = await GetHtmlAsync("/en");

        Assert.Contains("Fresh off the hook", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameEn, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Swatch_color_is_rendered_as_svg_fill_not_inline_style()
    {
        var seed = await SeedAsync();

        var html = await GetHtmlAsync($"/en/p/{seed.SlugEn}");

        Assert.Contains("fill=\"#B8336A\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" onclick=", html, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> GetHtmlAsync(string url)
    {
        var raw = await factory.CreateBrowser().GetStringAsync(url);
        return WebUtility.HtmlDecode(raw);
    }

    private async Task<Seed> SeedAsync(bool publish = true, bool featured = false, int? categoryId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        string categorySlugEn;
        int resolvedCategoryId;
        if (categoryId is { } existing)
        {
            resolvedCategoryId = existing;
            categorySlugEn = db.Categories.Single(c => c.Id == existing).Slug.En;
        }
        else
        {
            categorySlugEn = "bags-" + suffix;
            var category = Category.Create(
                new LocalizedText("Bags " + suffix, "Çanta " + suffix),
                new LocalizedText(categorySlugEn, "canta-" + suffix),
                0,
                true);
            db.Categories.Add(category);
            await db.SaveChangesAsync();
            resolvedCategoryId = category.Id;
        }

        var product = Product.CreateDraft(resolvedCategoryId, new LocalizedText("Sunburst Bag " + suffix, "Güneş Çanta " + suffix));
        product.UpdateDetails(
            resolvedCategoryId,
            product.Name,
            product.Slug,
            new LocalizedText("Roomy.\nLined inside.", "Geniş.\nİçi astarlı."),
            LocalizedText.Empty,
            5,
            7,
            featured,
            0);
        product.SetPrice(Currency.USD, 60m);
        product.SetPrice(Currency.EUR, 55m);
        product.SetPrice(Currency.TRY, 2000m);
        product.AddImage("products/first", 1200, 1500);
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var color = product.AddOptionGroup(new LocalizedText("Colour", "Renk"), OptionDisplay.Swatch, isRequired: true);
        var size = product.AddOptionGroup(new LocalizedText("Size", "Beden"), OptionDisplay.Buttons, isRequired: true);
        await db.SaveChangesAsync();

        var berry = product.AddOptionValue(color.Id, new LocalizedText("Berry", "Ahududu"), "#b8336a", []);
        product.AddOptionValue(color.Id, new LocalizedText("Sky", "Gökyüzü"), "#4a90d9", []);
        product.AddOptionValue(size.Id, new LocalizedText("Small", "Küçük"), null, []);
        var large = product.AddOptionValue(
            size.Id,
            new LocalizedText("Large", "Büyük"),
            null,
            [new Money(5m, Currency.USD), new Money(4.5m, Currency.EUR), new Money(150m, Currency.TRY)]);
        if (publish)
        {
            product.Publish();
        }

        await db.SaveChangesAsync();

        return new Seed(
            product.Id,
            resolvedCategoryId,
            categorySlugEn,
            product.Name.En,
            product.Name.Tr,
            product.Slug.En,
            product.Slug.Tr,
            color.Id,
            size.Id,
            berry.Id,
            large.Id);
    }

    private sealed record Seed(
        int ProductId,
        int CategoryId,
        string CategorySlugEn,
        string NameEn,
        string NameTr,
        string SlugEn,
        string SlugTr,
        int ColorGroupId,
        int SizeGroupId,
        int BerryId,
        int LargeId);
}
