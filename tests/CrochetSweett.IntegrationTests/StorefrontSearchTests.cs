using System.Net;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// Vitrin araması: IProductCatalog.SearchAsync (Türkçe harf duyarsız, yayın/fiyat/kategori kuralları, sıralama) ve
/// /search, /search/suggest uçları. Sınıf tek veritabanını paylaşır; her test kendi benzersiz kelimesiyle arar.
/// </summary>
public sealed class StorefrontSearchTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private static string Marker() => "q" + Guid.NewGuid().ToString("N")[..8];

    // ---- IProductCatalog.SearchAsync

    [Fact]
    public async Task Finds_products_by_either_language_name_and_returns_the_name_in_the_visitors_language()
    {
        var u = Marker();
        var category = await CatalogSeed.CategoryAsync(factory, "Search Shelf", "Arama Rafı");
        var item = await CatalogSeed.ProductAsync(factory, category, $"Sunny Satchel {u}", $"Güneşli Çanta {u}");

        var english = await SearchAsync("en", $"satchel {u}");
        var englishByTurkishName = await SearchAsync("en", $"canta {u}");
        var turkishByEnglishName = await SearchAsync("tr", $"satchel {u}");
        var turkish = await SearchAsync("tr", $"canta {u}");

        Assert.Equal(item.Id, Assert.Single(english).Id);
        Assert.Equal($"Sunny Satchel {u}", english[0].Name);
        Assert.Equal(item.SlugEn, english[0].Slug);
        Assert.Equal(item.Id, Assert.Single(englishByTurkishName).Id);
        Assert.Equal($"Sunny Satchel {u}", englishByTurkishName[0].Name);
        Assert.Equal(item.Id, Assert.Single(turkishByEnglishName).Id);
        Assert.Equal($"Güneşli Çanta {u}", turkishByEnglishName[0].Name);
        Assert.Equal(item.SlugTr, turkish[0].Slug);
    }

    [Theory]
    [InlineData("isik")]
    [InlineData("ISIK")]
    [InlineData("ışık")]
    [InlineData("IŞIK")]
    [InlineData("Işık")]
    [InlineData("lambasi")]
    public async Task Search_ignores_case_and_turkish_letters(string word)
    {
        var u = Marker();
        var category = await CatalogSeed.CategoryAsync(factory, "Lamps", "Lambalar");
        var item = await CatalogSeed.ProductAsync(factory, category, $"Lamp {u}", $"Işık Lambası {u}");

        var found = await SearchAsync("tr", $"{word} {u}");

        Assert.Equal(item.Id, Assert.Single(found).Id);
    }

    [Fact]
    public async Task Search_matches_the_category_name()
    {
        var u = Marker();
        var matching = await CatalogSeed.CategoryAsync(factory, $"Bolero{u}", $"Şallar{u}");
        var other = await CatalogSeed.CategoryAsync(factory, "Other Things", "Başka Şeyler");
        var inCategory = await CatalogSeed.ProductAsync(factory, matching, "Plain piece", "Sade parça");
        await CatalogSeed.ProductAsync(factory, other, "Plain piece too", "Sade parça de");

        var english = await SearchAsync("en", $"bolero{u}");
        var turkish = await SearchAsync("tr", $"sallar{u}");

        Assert.Equal(inCategory.Id, Assert.Single(english).Id);
        Assert.Equal(inCategory.Id, Assert.Single(turkish).Id);
    }

    [Fact]
    public async Task Every_word_must_match()
    {
        var u = Marker();
        var category = await CatalogSeed.CategoryAsync(factory, "Words", "Kelimeler");
        var item = await CatalogSeed.ProductAsync(factory, category, $"Blue Bag {u}", $"Mavi Çanta {u}");

        Assert.Equal(item.Id, Assert.Single(await SearchAsync("en", $"blue {u}")).Id);
        Assert.Empty(await SearchAsync("en", $"blue {u} unmatchedword"));
        Assert.Empty(await SearchAsync("en", $"red {u}"));
    }

    [Fact]
    public async Task Search_excludes_drafts_archived_hidden_categories_and_products_without_a_price_in_that_currency()
    {
        var u = Marker();
        var visible = await CatalogSeed.CategoryAsync(factory, "Visible", "Görünür");
        var hidden = await CatalogSeed.CategoryAsync(factory, "Hidden", "Gizli", visible: false);
        var published = await CatalogSeed.ProductAsync(factory, visible, $"Shown {u}", $"Görünen {u}");
        var withoutEuro = await CatalogSeed.ProductAsync(factory, visible, $"No Euro {u}", $"Euro Yok {u}", withoutPrice: Currency.EUR);
        await CatalogSeed.ProductAsync(factory, visible, $"Draft {u}", $"Taslak {u}", ProductStatus.Draft);
        await CatalogSeed.ProductAsync(factory, visible, $"Archived {u}", $"Arşiv {u}", ProductStatus.Archived);
        await CatalogSeed.ProductAsync(factory, hidden, $"Secret {u}", $"Gizli Ürün {u}");

        var inDollars = await SearchAsync("en", u);
        var inEuros = await SearchAsync("en", u, Currency.EUR);

        Assert.Equal([published.Id, withoutEuro.Id], inDollars.Select(p => p.Id).Order());
        Assert.Equal(published.Id, Assert.Single(inEuros).Id);
    }

    [Fact]
    public async Task Results_are_ordered_by_name_start_then_name_inside_then_category()
    {
        var u = Marker();
        var word = "zz" + u;
        var shelf = await CatalogSeed.CategoryAsync(factory, "Shelf", "Raf");
        var tagged = await CatalogSeed.CategoryAsync(factory, $"Hat {word}", $"Şapka {word}");
        var categoryOnly = await CatalogSeed.ProductAsync(factory, tagged, "Plain thing", "Sade şey");
        var inside = await CatalogSeed.ProductAsync(factory, shelf, $"Mini{word}", $"Mini{word}");
        var wordStart = await CatalogSeed.ProductAsync(factory, shelf, $"{word} bag", $"{word} çanta");

        var found = await SearchAsync("en", word);

        Assert.Equal([wordStart.Id, inside.Id, categoryOnly.Id], found.Select(p => p.Id));
    }

    [Fact]
    public async Task Featured_products_win_ties()
    {
        var u = Marker();
        var category = await CatalogSeed.CategoryAsync(factory, "Ties", "Eşitlik");
        await CatalogSeed.ProductAsync(factory, category, $"Alpha {u}", $"Alfa {u}");
        var featured = await CatalogSeed.ProductAsync(factory, category, $"Beta {u}", $"Beta {u}", featured: true);

        var found = await SearchAsync("en", u);

        Assert.Equal(2, found.Count);
        Assert.Equal(featured.Id, found[0].Id);
    }

    [Fact]
    public async Task Take_limits_the_number_of_results()
    {
        var u = Marker();
        var category = await CatalogSeed.CategoryAsync(factory, "Limits", "Sınırlar");
        for (var i = 0; i < 3; i++)
        {
            await CatalogSeed.ProductAsync(factory, category, $"Item {i} {u}", $"Parça {i} {u}");
        }

        Assert.Equal(3, (await SearchAsync("en", u, take: 10)).Count);
        Assert.Equal(2, (await SearchAsync("en", u, take: 2)).Count);
        Assert.Empty(await SearchAsync("en", u, take: 0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("!!! ---")]
    public async Task Blank_query_returns_nothing(string? query)
    {
        var category = await CatalogSeed.CategoryAsync(factory, "Blank", "Boş");
        await CatalogSeed.ProductAsync(factory, category, "Anything " + Marker(), "Herhangi " + Marker());

        Assert.Empty(await SearchAsync("en", query));
    }

    // ---- /search

    [Fact]
    public async Task Search_page_lists_matching_cards_and_is_not_indexed()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var other = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        var html = await GetHtmlAsync(client, $"/tr/search?q={SuffixOf(seed)}");

        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"product-card\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/tr/p/{seed.SlugTr}\"", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameTr, html, StringComparison.Ordinal);
        Assert.Contains("₺2.000", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"/tr/p/{other.SlugTr}", html, StringComparison.Ordinal);
        Assert.DoesNotContain("ile eşleşen ürün bulamadık", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_page_works_in_english_too()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        var html = await GetHtmlAsync(client, $"/en/search?q={SuffixOf(seed)}");

        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/en/p/{seed.SlugEn}\"", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameEn, html, StringComparison.Ordinal);
        Assert.Contains("$60", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_page_without_results_shows_the_empty_state_in_both_languages()
    {
        var client = factory.CreateBrowser();
        var word = "zz" + Marker();

        var tr = await GetHtmlAsync(client, $"/tr/search?q={word}");
        var en = await GetHtmlAsync(client, $"/en/search?q={word}");

        Assert.Contains($"“{word}” ile eşleşen ürün bulamadık", tr, StringComparison.Ordinal);
        Assert.Contains("search-empty", tr, StringComparison.Ordinal);
        Assert.Contains($"We couldn't find anything for “{word}”", en, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"product-card\"", tr, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/tr/search")]
    [InlineData("/tr/search?q=")]
    [InlineData("/tr/search?q=%20%20")]
    [InlineData("/en/search")]
    public async Task Search_page_without_a_query_renders_the_form_only(string url)
    {
        await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        var html = await GetHtmlAsync(client, url);

        Assert.Contains("name=\"q\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"product-card\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("search-empty", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_page_never_shows_drafts_or_hidden_category_products()
    {
        var u = Marker();
        var visible = await CatalogSeed.CategoryAsync(factory, "Page Visible", "Sayfa Görünür");
        var hidden = await CatalogSeed.CategoryAsync(factory, "Page Hidden", "Sayfa Gizli", visible: false);
        var shown = await CatalogSeed.ProductAsync(factory, visible, $"Shown {u}", $"Görünen {u}");
        var draft = await CatalogSeed.ProductAsync(factory, visible, $"Draft {u}", $"Taslak {u}", ProductStatus.Draft);
        var secret = await CatalogSeed.ProductAsync(factory, hidden, $"Secret {u}", $"Gizli {u}");
        var client = factory.CreateBrowser();

        var html = await GetHtmlAsync(client, $"/en/search?q={u}");

        Assert.Contains($"/en/p/{shown.SlugEn}", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"/en/p/{draft.SlugEn}", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"/en/p/{secret.SlugEn}", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_page_encodes_the_query_and_survives_very_long_input()
    {
        var client = factory.CreateBrowser();
        const string attack = "\"><script>alert(1)</script>";

        var page = await client.GetStringAsync("/en/search?q=" + Uri.EscapeDataString(attack));
        var suggest = await client.GetStringAsync("/en/search/suggest?q=" + Uri.EscapeDataString(attack));
        using var longQuery = await client.GetAsync("/tr/search?q=" + new string('a', 5000));

        Assert.DoesNotContain("<script>alert(1)", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert(1)", suggest, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, longQuery.StatusCode);
    }

    // ---- /search/suggest

    [Fact]
    public async Task Suggest_returns_an_uncached_fragment_with_product_links()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        using var response = await client.GetAsync($"/tr/search/suggest?q={SuffixOf(seed)}");
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "Öneri yanıtı önbelleğe alınmamalı.");
        Assert.Contains($"href=\"/tr/p/{seed.SlugTr}\"", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameTr, html, StringComparison.Ordinal);
        Assert.Contains("href=\"/tr/search?q=", html, StringComparison.Ordinal); // "tümünü gör"
        Assert.DoesNotContain("<html", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<header", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Suggest_finds_a_turkish_name_without_turkish_letters()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        var html = await GetHtmlAsync(client, $"/tr/search/suggest?q=gunes%20canta%20{SuffixOf(seed)}");

        Assert.Contains($"/tr/p/{seed.SlugTr}", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/tr/search/suggest")]
    [InlineData("/tr/search/suggest?q=")]
    [InlineData("/en/search/suggest?q=%20%20")]
    public async Task Suggest_without_a_query_returns_an_empty_body(string url)
    {
        await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(string.IsNullOrWhiteSpace(await response.Content.ReadAsStringAsync()));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Suggest_without_matches_shows_the_empty_message()
    {
        var client = factory.CreateBrowser();

        var html = await GetHtmlAsync(client, "/en/search/suggest?q=zz" + Marker());

        Assert.Contains("We couldn't find anything for", html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"suggest\"", html, StringComparison.Ordinal);
    }

    // ---- Yardımcılar

    private static string SuffixOf(StorefrontSeed.Seed seed) => seed.NameEn.Split(' ')[^1];

    private async Task<IReadOnlyList<ProductCard>> SearchAsync(string culture, string? query, Currency currency = Currency.USD, int take = 20)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IProductCatalog>().SearchAsync(culture, query, currency, take);
    }
}
