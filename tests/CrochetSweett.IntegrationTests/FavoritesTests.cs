using System.Net;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.IntegrationTests.Infrastructure;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Favoriler sayfası (çerezden okunur), yanlış dil adresi yönlenmesi ve kalp düğmesi.</summary>
public sealed class FavoritesTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private static async Task<HttpResponseMessage> GetWithCookieAsync(HttpClient client, string url, string? favorites)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (favorites is not null)
        {
            request.Headers.Add("Cookie", "cs_fav=" + favorites);
        }

        return await client.SendAsync(request);
    }

    private static async Task<string> HtmlWithCookieAsync(HttpClient client, string url, string? favorites)
    {
        using var response = await GetWithCookieAsync(client, url, favorites);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Without_the_cookie_the_page_shows_the_empty_state_and_is_not_indexed()
    {
        var tr = await HtmlWithCookieAsync(factory.CreateBrowser(), "/tr/favoriler", null);
        var en = await HtmlWithCookieAsync(factory.CreateBrowser(), "/en/favorites", null);

        Assert.Contains("Henüz favoriniz yok", tr, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", tr, StringComparison.Ordinal);
        Assert.DoesNotContain("data-fav-page", tr, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", en, StringComparison.Ordinal);
        Assert.DoesNotContain("Henüz favoriniz yok", en, StringComparison.Ordinal);
        Assert.DoesNotContain(" hidden=\"hidden\"", EmptyBlock(tr), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cookie_products_are_listed_in_cookie_order_and_unusable_ids_are_skipped()
    {
        var u = "f" + Guid.NewGuid().ToString("N")[..8];
        var category = await CatalogSeed.CategoryAsync(factory, "Hearts " + u, "Kalpler " + u);
        var first = await CatalogSeed.ProductAsync(factory, category, "Alpha " + u, "Alfa " + u);
        var second = await CatalogSeed.ProductAsync(factory, category, "Beta " + u, "Beta " + u);
        var draft = await CatalogSeed.ProductAsync(factory, category, "Gamma " + u, "Gama " + u, ProductStatus.Draft);
        var archived = await CatalogSeed.ProductAsync(factory, category, "Delta " + u, "Delta " + u, ProductStatus.Archived);
        var missing = 1_000_000 + Random.Shared.Next(1000);

        // Çerez sırası ürün kimliği sırasına tersine: ikinci ürün önce.
        var cookie = $"{second.Id}.{draft.Id}.{missing}.{archived.Id}.zzz.{first.Id}.{second.Id}";
        var html = await HtmlWithCookieAsync(factory.CreateBrowser(), "/en/favorites", cookie);

        var secondAt = html.IndexOf($"data-fav-card=\"{second.Id}\"", StringComparison.Ordinal);
        var firstAt = html.IndexOf($"data-fav-card=\"{first.Id}\"", StringComparison.Ordinal);
        Assert.True(secondAt >= 0, "İkinci ürün listede yok.");
        Assert.True(firstAt > secondAt, "Ürünler çerez sırasıyla listelenmeli.");
        Assert.Equal(1, Count(html, $"data-fav-card=\"{second.Id}\""));
        Assert.DoesNotContain($"data-fav-card=\"{draft.Id}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"data-fav-card=\"{archived.Id}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"data-fav-card=\"{missing}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Gamma " + u, html, StringComparison.Ordinal);
        Assert.Contains("data-fav-page", html, StringComparison.Ordinal);
        Assert.Contains("hidden=\"hidden\"", EmptyBlock(html), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cookie_with_only_unusable_ids_shows_the_empty_state_without_failing()
    {
        var html = await HtmlWithCookieAsync(factory.CreateBrowser(), "/tr/favoriler", "-1.0.abc.99999999999.2000000000");

        Assert.Contains("Henüz favoriniz yok", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-fav-page", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/en/favoriler", "/en/favorites")]
    [InlineData("/tr/favorites", "/tr/favoriler")]
    [InlineData("/en/Favoriler/", "/en/favorites")]
    public async Task Address_in_the_wrong_language_redirects_permanently(string wrong, string expected)
    {
        using var response = await factory.CreateBrowser().GetAsync(wrong);

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal(expected, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Product_cards_and_the_product_page_carry_the_heart_button()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        var card = await GetHtmlAsync(client, $"/en/search?q={Uri.EscapeDataString(seed.NameEn)}");
        var page = await GetHtmlAsync(client, $"/en/p/{seed.SlugEn}");

        Assert.Contains($"<div class=\"product-card-wrap\" data-fav-card=\"{seed.ProductId}\"", card, StringComparison.Ordinal);
        Assert.Contains($"data-fav=\"{seed.ProductId}\"", card, StringComparison.Ordinal);
        Assert.Contains($"data-fav=\"{seed.ProductId}\"", page, StringComparison.Ordinal);
        Assert.Contains("<button type=\"button\" class=\"fav-button", page, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Header_links_to_the_favorites_page_in_the_page_language()
    {
        var en = await GetHtmlAsync(factory.CreateBrowser(), "/en");
        var tr = await GetHtmlAsync(factory.CreateBrowser(), "/tr");

        Assert.Contains("href=\"/en/favorites\"", en, StringComparison.Ordinal);
        Assert.Contains("href=\"/tr/favoriler\"", tr, StringComparison.Ordinal);
    }

    private static string EmptyBlock(string html)
    {
        var start = html.IndexOf("data-fav-empty", StringComparison.Ordinal);
        Assert.True(start >= 0, "Boş durum bloğu yok.");
        return html[start..Math.Min(html.Length, start + 40)];
    }

    private static int Count(string html, string needle)
    {
        var count = 0;
        for (var at = html.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = html.IndexOf(needle, at + needle.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
