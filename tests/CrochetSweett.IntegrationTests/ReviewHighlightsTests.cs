using CrochetSweett.Application.Engagement;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// Ana sayfa yorumları: IReviewService.ListHighlightsAsync ve ana sayfadaki "Müşterilerimiz ne diyor?" bölümü.
/// Özet tüm sitedeki yorumlardan hesaplandığı için her test işe tüm yorumları silerek başlar (sınıf içinde testler sırayla çalışır).
/// </summary>
public sealed class ReviewHighlightsTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private static readonly DateTimeOffset Base = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Only_approved_four_and_five_star_reviews_with_text_from_published_products_are_highlighted()
    {
        await ResetAsync();
        var published = await NewProductAsync();
        var draft = await NewProductAsync(ProductStatus.Draft);
        var archived = await NewProductAsync(ProductStatus.Archived);
        await AddReviewAsync(published.Id, 5, "Great five", Base.AddDays(1));
        await AddReviewAsync(published.Id, 4, "Good four", Base.AddDays(2));
        await AddReviewAsync(published.Id, 3, "Okay three", Base.AddDays(3));
        await AddReviewAsync(published.Id, 5, "Pending five", publishedAt: null);
        await AddReviewAsync(published.Id, 5, "Rejected five", publishedAt: null, reject: true);
        await AddReviewAsync(draft.Id, 5, "On a draft", Base.AddDays(4));
        await AddReviewAsync(archived.Id, 5, "On an archived one", Base.AddDays(5));
        var emptyBodyId = await AddReviewAsync(published.Id, 5, "Will be emptied", Base.AddDays(6));
        await EmptyBodyAsync(emptyBodyId);

        var result = await HighlightsAsync("en", 10);

        Assert.Equal(["Good four", "Great five"], result.Items.Select(i => i.Body)); // en yeni önce
        Assert.All(result.Items, i => Assert.True(i.Rating >= 4));
        Assert.DoesNotContain(result.Items, i => i.ProductName != published.NameEn);
    }

    [Fact]
    public async Task Summary_covers_all_approved_reviews_of_published_products()
    {
        await ResetAsync();
        var published = await NewProductAsync();
        var draft = await NewProductAsync(ProductStatus.Draft);
        await AddReviewAsync(published.Id, 5, "Five", Base);
        await AddReviewAsync(published.Id, 4, "Four", Base);
        await AddReviewAsync(published.Id, 3, "Three", Base);
        var emptied = await AddReviewAsync(published.Id, 5, "Will be emptied", Base);
        await EmptyBodyAsync(emptied);
        await AddReviewAsync(published.Id, 1, "Pending one", publishedAt: null);
        await AddReviewAsync(draft.Id, 1, "On a draft", Base);

        var result = await HighlightsAsync("en", 10);

        Assert.Equal(4, result.Summary.Count); // 5, 4, 3, 5 (boş metinli de sayılır); bekleyen ve taslak ürünün yorumu değil
        Assert.Equal(4.25, result.Summary.Average, precision: 3);
        Assert.Equal(2, result.Items.Count);
    }

    [Fact]
    public async Task Highlights_are_newest_first_and_limited_by_take()
    {
        await ResetAsync();
        var product = await NewProductAsync();
        await AddReviewAsync(product.Id, 5, "Oldest", Base.AddDays(1));
        await AddReviewAsync(product.Id, 5, "Newest", Base.AddDays(30));
        await AddReviewAsync(product.Id, 4, "Middle", Base.AddDays(10));

        var two = await HighlightsAsync("en", 2);
        var all = await HighlightsAsync("en", 8);

        Assert.Equal(["Newest", "Middle"], two.Items.Select(i => i.Body));
        Assert.Equal(["Newest", "Middle", "Oldest"], all.Items.Select(i => i.Body));
        Assert.Equal(3, two.Summary.Count); // özet take'ten bağımsız
    }

    [Fact]
    public async Task Product_name_and_slug_follow_the_requested_language()
    {
        await ResetAsync();
        var product = await NewProductAsync();
        await AddReviewAsync(product.Id, 5, "Lovely", Base, author: "Ayşe", country: "DE");

        var english = (await HighlightsAsync("en", 5)).Items.Single();
        var turkish = (await HighlightsAsync("tr", 5)).Items.Single();
        var upperCase = (await HighlightsAsync("TR", 5)).Items.Single();

        Assert.Equal(product.NameEn, english.ProductName);
        Assert.Equal(product.SlugEn, english.ProductSlug);
        Assert.Equal(product.NameTr, turkish.ProductName);
        Assert.Equal(product.SlugTr, turkish.ProductSlug);
        Assert.Equal(product.SlugTr, upperCase.ProductSlug);
        Assert.Equal("Ayşe", turkish.AuthorName);
        Assert.Equal("DE", turkish.CountryCode);
    }

    [Fact]
    public async Task Without_reviews_or_with_non_positive_take_nothing_is_highlighted()
    {
        await ResetAsync();
        var empty = await HighlightsAsync("en", 8);
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.Summary.Count);

        var product = await NewProductAsync();
        await AddReviewAsync(product.Id, 5, "Fine", Base);
        Assert.Empty((await HighlightsAsync("en", 0)).Items);
        Assert.Empty((await HighlightsAsync("en", -3)).Items);
    }

    [Fact]
    public async Task Home_page_shows_the_section_in_both_languages_when_there_are_highlights()
    {
        await ResetAsync();
        var product = await NewProductAsync();
        await AddReviewAsync(product.Id, 5, "Soft and sturdy, my daughter loves it", Base, author: "Ayşe");
        var client = factory.CreateBrowser();

        var tr = await GetHtmlAsync(client, "/tr");
        var en = await GetHtmlAsync(client, "/en");

        Assert.Contains("Müşterilerimiz ne diyor?", tr, StringComparison.Ordinal);
        Assert.Contains("Soft and sturdy, my daughter loves it", tr, StringComparison.Ordinal);
        Assert.Contains("Ayşe", tr, StringComparison.Ordinal);
        Assert.Contains($"href=\"/tr/p/{product.SlugTr}\"", tr, StringComparison.Ordinal);
        Assert.Contains("What our customers say", en, StringComparison.Ordinal);
        Assert.Contains($"href=\"/en/p/{product.SlugEn}\"", en, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Home_page_hides_the_section_without_publishable_highlights()
    {
        await ResetAsync();
        var client = factory.CreateBrowser();
        Assert.DoesNotContain("Müşterilerimiz ne diyor?", await GetHtmlAsync(client, "/tr"), StringComparison.Ordinal);

        var product = await NewProductAsync();
        var draft = await NewProductAsync(ProductStatus.Draft);
        await AddReviewAsync(product.Id, 5, "Still pending", publishedAt: null);
        await AddReviewAsync(product.Id, 2, "Not a highlight", Base);
        await AddReviewAsync(draft.Id, 5, "Draft product", Base);

        Assert.DoesNotContain("Müşterilerimiz ne diyor?", await GetHtmlAsync(client, "/tr"), StringComparison.Ordinal);
        Assert.DoesNotContain("What our customers say", await GetHtmlAsync(client, "/en"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Home_page_encodes_review_text()
    {
        await ResetAsync();
        var product = await NewProductAsync();
        await AddReviewAsync(product.Id, 5, "<script>alert(1)</script> nice", Base, author: "<b>Mallory</b>");
        var client = factory.CreateBrowser();

        var raw = await client.GetStringAsync("/en");

        Assert.Contains("What our customers say", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert(1)", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>Mallory", raw, StringComparison.Ordinal);
    }

    // ---- Yardımcılar

    private async Task<ReviewHighlights> HighlightsAsync(string culture, int take)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IReviewService>().ListHighlightsAsync(culture, take);
    }

    private async Task ResetAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().ProductReviews.ExecuteDeleteAsync();
    }

    private async Task<CatalogSeed.Item> NewProductAsync(ProductStatus status = ProductStatus.Published)
    {
        var key = Guid.NewGuid().ToString("N")[..8];
        var category = await CatalogSeed.CategoryAsync(factory, "Reviewed " + key, "Yorumlanan " + key);
        return await CatalogSeed.ProductAsync(factory, category, "Reviewed Bag " + key, "Yorumlanan Çanta " + key, status);
    }

    /// <summary>Gerçek bir sipariş satırına bağlı yorum ekler. publishedAt verilirse onaylanır; reject ile reddedilir; ikisi de yoksa bekler.</summary>
    private async Task<int> AddReviewAsync(int productId, int rating, string body, DateTimeOffset? publishedAt, string author = "Ada", string? country = "DE", bool reject = false)
    {
        var placed = await OrderSeed.PlaceAsync(factory, DateTimeOffset.UtcNow, OrderStatus.Delivered, Currency.USD, new OrderSeed.LineSpec(productId, "Reviewed", 1, 10m));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var review = ProductReview.Create(productId, placed.OrderId, placed.LineIds[0], rating, author, body, country, "en", []);
        if (publishedAt is { } at)
        {
            review.Approve(at);
        }
        else if (reject)
        {
            review.Reject();
        }

        db.ProductReviews.Add(review);
        await db.SaveChangesAsync();
        return review.Id;
    }

    // Domain boş metne izin vermez; eski/elle girilmiş boş kayıtlar yine de vitrinde çıkmamalı.
    private async Task EmptyBodyAsync(int reviewId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.ProductReviews.Where(r => r.Id == reviewId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Body, string.Empty));
    }
}
