using System.Net;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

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

    private Task<StorefrontSeed.Seed> SeedAsync(bool publish = true, bool featured = false, int? categoryId = null) =>
        StorefrontSeed.ProductAsync(factory, publish, featured, categoryId);
}
