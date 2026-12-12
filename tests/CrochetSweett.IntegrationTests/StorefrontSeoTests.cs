using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>Vitrin SEO: robots.txt, sitemap.xml, canonical/hreflang/Open Graph/JSON-LD, "Tüm ürünler" sayfası, önizleme okuması.</summary>
public sealed class StorefrontSeoTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private static readonly XNamespace Sitemap = "http://www.sitemaps.org/schemas/sitemap/0.9";

    [Fact]
    public async Task Robots_txt_blocks_admin_and_points_to_sitemap()
    {
        using var response = await factory.CreateBrowser().GetAsync("/robots.txt");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("User-agent: *", body, StringComparison.Ordinal);
        Assert.Contains("Disallow: /admin", body, StringComparison.Ordinal);
        Assert.Contains("Disallow: /*/p/*/price", body, StringComparison.Ordinal);
        Assert.Contains("Sitemap: https://localhost/sitemap.xml", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sitemap_lists_published_products_in_both_languages_without_drafts_or_hidden_categories()
    {
        var published = await SeedAsync();
        var draft = await SeedAsync(publish: false, categoryId: published.CategoryId);
        var hidden = await SeedAsync(categoryVisible: false);

        using var response = await factory.CreateBrowser().GetAsync("/sitemap.xml");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/xml", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("max-age=3600", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);

        var document = XDocument.Parse(body);
        var locations = document.Descendants(Sitemap + "loc").Select(e => e.Value).ToList();

        Assert.Contains($"https://localhost/en/p/{published.SlugEn}", locations);
        Assert.Contains($"https://localhost/tr/p/{published.SlugTr}", locations);
        Assert.Contains("https://localhost/en/shop", locations);
        Assert.Contains("https://localhost/tr/shop", locations);
        Assert.Contains("https://localhost/en", locations);
        Assert.Contains($"https://localhost/en/c/{published.CategorySlugEn}", locations);
        Assert.DoesNotContain(locations, l => l.Contains(draft.SlugEn, StringComparison.Ordinal));
        Assert.DoesNotContain(locations, l => l.Contains(hidden.SlugEn, StringComparison.Ordinal));
        Assert.DoesNotContain(locations, l => l.Contains(hidden.CategorySlugEn, StringComparison.Ordinal));
        Assert.Contains("hreflang=\"x-default\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Product_page_has_canonical_open_graph_json_ld_and_hreflang()
    {
        var seed = await SeedAsync();
        var raw = await factory.CreateBrowser().GetStringAsync($"/en/p/{seed.SlugEn}");
        var html = WebUtility.HtmlDecode(raw);
        var url = $"https://localhost/en/p/{seed.SlugEn}";

        Assert.Contains($"<link rel=\"canonical\" href=\"{url}\"", html, StringComparison.Ordinal);
        Assert.Contains("property=\"og:type\" content=\"product\"", html, StringComparison.Ordinal);
        Assert.Contains($"property=\"og:url\" content=\"{url}\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"twitter:card\" content=\"summary_large_image\"", html, StringComparison.Ordinal);
        Assert.Matches("property=\"og:image\" content=\"https?://", html);
        Assert.Contains($"hreflang=\"x-default\" href=\"{url}\"", html, StringComparison.Ordinal);
        Assert.Contains($"hreflang=\"tr\" href=\"https://localhost/tr/p/{seed.SlugTr}\"", html, StringComparison.Ordinal);
        Assert.Contains($"hreflang=\"en\" href=\"{url}\"", html, StringComparison.Ordinal);

        // Razor, öznitelik değerindeki '+' karakterini &#x2B; yazar; HtmlDecode sonrası application/ld+json olur.
        var match = Regex.Match(html, "<script type=\"application/ld\\+json\">(.*?)</script>", RegexOptions.Singleline);
        Assert.True(match.Success, "JSON-LD bloğu yok.");
        using var json = JsonDocument.Parse(match.Groups[1].Value);
        var root = json.RootElement;
        Assert.Equal("Product", root.GetProperty("@type").GetString());
        Assert.Equal(seed.NameEn, root.GetProperty("name").GetString());
        Assert.Equal("USD", root.GetProperty("offers").GetProperty("priceCurrency").GetString());
        Assert.Equal("60.00", root.GetProperty("offers").GetProperty("price").GetString());
        Assert.Equal("https://schema.org/InStock", root.GetProperty("offers").GetProperty("availability").GetString());
        Assert.StartsWith("http", root.GetProperty("image")[0].GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Shop all")]
    [InlineData("tr", "Tüm ürünler")]
    public async Task Shop_page_lists_published_products_hides_drafts_and_marks_menu(string lang, string label)
    {
        var published = await SeedAsync();
        var draft = await SeedAsync(publish: false, categoryId: published.CategoryId);

        var html = WebUtility.HtmlDecode(await factory.CreateBrowser().GetStringAsync($"/{lang}/shop"));
        var name = lang == "en" ? published.NameEn : published.NameTr;
        var draftName = lang == "en" ? draft.NameEn : draft.NameTr;

        Assert.Contains(name, html, StringComparison.Ordinal);
        Assert.DoesNotContain(draftName, html, StringComparison.Ordinal);
        Assert.Matches($"<a[^>]*aria-current=\"page\"[^>]*>\\s*{Regex.Escape(label)}\\s*</a>", html);
        Assert.Contains($"<link rel=\"canonical\" href=\"https://localhost/{lang}/shop\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_read_returns_unpublished_product_without_price_and_null_for_unknown_id()
    {
        var draft = await SeedAsync(publish: false, withPrices: false);

        await using var scope = factory.Services.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IProductCatalog>();

        var preview = await catalog.FindForPreviewAsync(draft.ProductId, "en", Currency.USD);
        Assert.NotNull(preview);
        Assert.False(preview.HasPrice);
        Assert.Equal(0m, preview.Detail.Price.Amount);
        Assert.Equal(Currency.USD, preview.Detail.Price.Currency);
        Assert.Equal(draft.NameEn, preview.Detail.Name);

        Assert.Null(await catalog.FindForPreviewAsync(int.MaxValue, "en", Currency.USD));
    }

    [Fact]
    public async Task Preview_read_reports_price_when_present()
    {
        var seed = await SeedAsync(publish: false);

        await using var scope = factory.Services.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<IProductCatalog>();

        var preview = await catalog.FindForPreviewAsync(seed.ProductId, "tr", Currency.TRY);
        Assert.NotNull(preview);
        Assert.True(preview.HasPrice);
        Assert.Equal(2000m, preview.Detail.Price.Amount);
        Assert.Equal(seed.NameTr, preview.Detail.Name);
    }

    [Fact]
    public async Task Pages_contain_no_inline_style_attributes()
    {
        var seed = await SeedAsync();
        var client = factory.CreateBrowser();

        foreach (var url in new[] { "/en", "/tr", "/en/shop", "/tr/shop", $"/en/c/{seed.CategorySlugEn}", $"/en/p/{seed.SlugEn}", $"/tr/p/{seed.SlugTr}" })
        {
            var html = await client.GetStringAsync(url);
            Assert.DoesNotContain(" style=\"", html, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("en", "Every piece is crocheted by hand and shipped worldwide.")]
    [InlineData("tr", "Her parça elde örülür, dünyanın her yerine gönderilir.")]
    public async Task Home_page_has_description_and_self_canonical(string lang, string descriptionTail)
    {
        var html = WebUtility.HtmlDecode(await factory.CreateBrowser().GetStringAsync($"/{lang}"));

        Assert.Matches($"<meta name=\"description\" content=\"[^\"]*{Regex.Escape(descriptionTail)}\"", html);
        Assert.Contains($"<link rel=\"canonical\" href=\"https://localhost/{lang}\"", html, StringComparison.Ordinal);
        Assert.Contains($"property=\"og:url\" content=\"https://localhost/{lang}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Category_and_shop_pages_have_description_and_share_image()
    {
        var seed = await SeedAsync();
        var category = WebUtility.HtmlDecode(await factory.CreateBrowser().GetStringAsync($"/en/c/{seed.CategorySlugEn}"));
        var shop = WebUtility.HtmlDecode(await factory.CreateBrowser().GetStringAsync("/en/shop"));

        Assert.Matches("<meta name=\"description\" content=\"[^\"]+: handmade crochet pieces[.] ", category);
        Assert.Matches("property=\"og:image\" content=\"https?://", category);
        Assert.Contains("<meta name=\"description\" content=\"All our handmade crochet pieces in one place.", shop, StringComparison.Ordinal);
        Assert.Matches("property=\"og:image\" content=\"https?://", shop);
    }

    [Theory]
    [InlineData("tr", "Sayfa bulunamadı")]
    [InlineData("en", "Page not found")]
    public async Task Not_found_page_offers_search_and_shop_links(string lang, string title)
    {
        using var response = await factory.CreateBrowser().GetAsync($"/{lang}/no-such-page-{Guid.NewGuid():N}");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains($"<title>{title} · CrochetSweett</title>", html, StringComparison.Ordinal);
        Assert.Contains($"action=\"/{lang}/search\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"q\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/{lang}/shop\"", html, StringComparison.Ordinal);
        Assert.Contains("noindex", html, StringComparison.Ordinal);
    }

    private async Task<Seed> SeedAsync(bool publish = true, int? categoryId = null, bool categoryVisible = true, bool withPrices = true)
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
            categorySlugEn = "seo-bags-" + suffix;
            var category = Category.Create(
                new LocalizedText("Seo Bags " + suffix, "Seo Çanta " + suffix),
                new LocalizedText(categorySlugEn, "seo-canta-" + suffix),
                0,
                categoryVisible);
            db.Categories.Add(category);
            await db.SaveChangesAsync();
            resolvedCategoryId = category.Id;
        }

        var product = Product.CreateDraft(resolvedCategoryId, new LocalizedText("Seo Bag " + suffix, "Seo Çanta Ürün " + suffix));
        product.UpdateDetails(
            resolvedCategoryId,
            product.Name,
            product.Slug,
            new LocalizedText("Roomy.\nLined inside.", "Geniş.\nİçi astarlı."),
            LocalizedText.Empty,
            5,
            7,
            false,
            0);
        if (withPrices)
        {
            product.SetPrice(Currency.USD, 60m);
            product.SetPrice(Currency.EUR, 55m);
            product.SetPrice(Currency.TRY, 2000m);
        }

        product.AddImage("products/first", 1200, 1500);
        db.Products.Add(product);
        await db.SaveChangesAsync();

        if (publish)
        {
            product.Publish();
            await db.SaveChangesAsync();
        }

        return new Seed(
            product.Id,
            resolvedCategoryId,
            categorySlugEn,
            product.Name.En,
            product.Name.Tr,
            product.Slug.En,
            product.Slug.Tr);
    }

    private sealed record Seed(int ProductId, int CategoryId, string CategorySlugEn, string NameEn, string NameTr, string SlugEn, string SlugTr);
}
