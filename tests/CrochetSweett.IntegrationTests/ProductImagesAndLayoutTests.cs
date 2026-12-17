using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.IntegrationTests.Infrastructure;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Tam ekran galeri, kart ikinci görseli, yeni yerleşim parçalarında CSP kuralı ve admin satış bölümü.</summary>
public sealed partial class ProductImagesAndLayoutTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [GeneratedRegex(@"<[a-zA-Z][^>]*\son[a-zA-Z]+\s*=", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex InlineHandlerRegex();

    [Fact]
    public async Task Product_page_gallery_opens_a_lightbox_dialog()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        var html = await GetHtmlAsync(client, $"/en/p/{seed.SlugEn}");

        Assert.Contains("data-lightbox-open=\"0\"", html, StringComparison.Ordinal);
        Assert.Contains("<dialog class=\"lightbox\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Card_has_a_hover_image_only_when_the_product_has_a_second_photo()
    {
        var u = "q" + Guid.NewGuid().ToString("N")[..8];
        var category = await CatalogSeed.CategoryAsync(factory, "Photos " + u, "Fotoğraflar " + u);
        var two = await CatalogSeed.ProductAsync(factory, category, $"Two {u}", $"İki {u}", secondImage: true);
        var one = await CatalogSeed.ProductAsync(factory, category, $"One {u}", $"Bir {u}");
        var client = factory.CreateBrowser();

        var html = await GetHtmlAsync(client, $"/en/search?q={u}");

        var cards = html.Split("<a class=\"product-card\"", StringSplitOptions.RemoveEmptyEntries).Where(c => c.Contains("href=\"/en/p/", StringComparison.Ordinal)).ToList();
        var twoCard = Assert.Single(cards, c => c.Contains($"/en/p/{two.SlugEn}\"", StringComparison.Ordinal));
        var oneCard = Assert.Single(cards, c => c.Contains($"/en/p/{one.SlugEn}\"", StringComparison.Ordinal));
        Assert.Contains("product-card__alt", twoCard, StringComparison.Ordinal);
        Assert.Contains("<picture class=\"product-card__alt-pic\">", twoCard, StringComparison.Ordinal);
        Assert.DoesNotContain("product-card__alt", oneCard, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Storefront_pages_have_no_inline_styles_or_event_handlers_and_include_the_new_layout_parts()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        foreach (var url in new[] { "/en", "/tr", "/en/shop", $"/en/p/{seed.SlugEn}", $"/tr/p/{seed.SlugTr}", "/en/cart", "/en/search?q=bag", "/tr/search?q=zzzz" })
        {
            var html = await GetHtmlAsync(client, url);

            Assert.Contains("data-search", html, StringComparison.Ordinal);
            Assert.Contains("id=\"mini-cart\"", html, StringComparison.Ordinal);
            Assert.DoesNotContain(" style=\"", html, StringComparison.OrdinalIgnoreCase);
            Assert.False(InlineHandlerRegex().IsMatch(html), $"{url} satır içi olay işleyicisi içeriyor.");
        }
    }

    [Fact]
    public async Task Admin_dashboard_shows_the_sales_section_to_a_signed_in_admin_only()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        await OrderSeed.PlaceAsync(factory, DateTimeOffset.UtcNow, OrderStatus.Paid, Currency.USD, new OrderSeed.LineSpec(seed.ProductId, "x", 2, 60m));

        using var anonymous = await factory.CreateBrowser().GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        Assert.Contains("/admin/account/login", anonymous.Headers.Location?.OriginalString, StringComparison.Ordinal);

        var admin = await SignInAsync();
        var html = await GetHtmlAsync(admin, "/admin");

        Assert.Contains("Satışlar", html, StringComparison.Ordinal);
        Assert.Contains("Bu ay", html, StringComparison.Ordinal);
        Assert.Contains("Geçen ay", html, StringComparison.Ordinal);
        Assert.Contains("en çok satanları", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameTr, html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    private async Task<HttpClient> SignInAsync()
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
}
