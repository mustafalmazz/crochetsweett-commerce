using System.Net;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>Ürün listesi: sıralama (?sort=), kategori çipleri; ürün sayfasında seçili renk adı.</summary>
public sealed class StorefrontListingTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Category_page_sorts_by_newest_and_marks_current_chip_and_sort_option()
    {
        var categoryId = await CatalogSeed.CategoryAsync(factory, "Sort Shelf", "Sıralama Rafı");
        var otherCategory = await CatalogSeed.CategoryAsync(factory, "Other Shelf", "Diğer Raf"); // çipler 2+ kategoride görünür
        await CatalogSeed.ProductAsync(factory, otherCategory, "Other Piece", "Diğer Parça");
        var older = await CatalogSeed.ProductAsync(factory, categoryId, "Older Piece", "Eski Parça");
        var newer = await CatalogSeed.ProductAsync(factory, categoryId, "Newer Piece", "Yeni Parça");
        var slug = await CategorySlugTrAsync(categoryId);

        var byDefault = await GetHtmlAsync($"/tr/c/{slug}");
        Assert.True(byDefault.IndexOf(older.NameTr, StringComparison.Ordinal) < byDefault.IndexOf(newer.NameTr, StringComparison.Ordinal));

        var newest = await GetHtmlAsync($"/tr/c/{slug}?sort=new");
        Assert.True(newest.IndexOf(newer.NameTr, StringComparison.Ordinal) < newest.IndexOf(older.NameTr, StringComparison.Ordinal));
        Assert.Matches("<option[^>]*value=\"new\"[^>]*selected[^>]*>En yeni</option>", newest);
        Assert.Matches($"<a class=\"chip\"(?=[^>]*href=\"/tr/c/{slug}\\?sort=new\")(?=[^>]*aria-current=\"page\")[^>]*>Sıralama Rafı</a>", newest);
        Assert.Contains("href=\"/tr/shop?sort=new\"", newest, StringComparison.Ordinal);
        Assert.Contains("2 ürün", newest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_sort_value_falls_back_to_featured_and_shop_page_renders()
    {
        var categoryId = await CatalogSeed.CategoryAsync(factory, "Fallback Shelf", "Yedek Raf");
        await CatalogSeed.ProductAsync(factory, categoryId, "Fallback One", "Yedek Bir");
        await CatalogSeed.ProductAsync(factory, categoryId, "Fallback Two", "Yedek İki");

        using var response = await factory.CreateBrowser().GetAsync("/en/shop?sort=%3Cscript%3E");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Matches("<option[^>]*selected[^>]*>Featured</option>", html);
        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Product_page_shows_the_selected_colour_name_next_to_the_swatches()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);

        var tr = await GetHtmlAsync($"/tr/p/{seed.SlugTr}");
        Assert.Contains($"Renk<span class=\"option-picked\" data-picked=\"g{seed.ColorGroupId}\">: Ahududu</span>", tr, StringComparison.Ordinal);
        Assert.Contains("data-label=\"Gökyüzü\"", tr, StringComparison.Ordinal);

        var en = await GetHtmlAsync($"/en/p/{seed.SlugEn}");
        Assert.Contains(": Berry</span>", en, StringComparison.Ordinal);
    }

    private async Task<string> CategorySlugTrAsync(int categoryId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Categories.Where(c => c.Id == categoryId).Select(c => c.Slug.Tr).SingleAsync();
    }

    private async Task<string> GetHtmlAsync(string url) =>
        WebUtility.HtmlDecode(await factory.CreateBrowser().GetStringAsync(url));
}
