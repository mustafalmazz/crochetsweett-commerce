using System.Globalization;
using System.Net;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Ürün yorumları: sadece kargoya verilmiş siparişin sahibi (numara + anahtar) yazar; onaylanınca ürün sayfasında görünür.</summary>
public sealed class ReviewTests : IClassFixture<PaymentSiteFactory>
{
    private readonly PaymentSiteFactory _factory;

    public ReviewTests(PaymentSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    [Fact]
    public async Task Shipped_order_page_offers_the_review_form()
    {
        var order = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();

        var html = await GetHtmlAsync(client, order.Url);

        Assert.Contains("Review your items", html, StringComparison.Ordinal);
        Assert.Contains("Write a review", html, StringComparison.Ordinal);
        Assert.Contains("name=\"Review.Rating\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"Review.Body\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"Review.AuthorName\"", html, StringComparison.Ordinal);
        Assert.Contains($"name=\"lineId\" value=\"{order.LineId}\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"__RequestVerificationToken\"", html, StringComparison.Ordinal);
        Assert.Contains("Ada L.", html, StringComparison.Ordinal); // önerilen ad: soyad kısaltılmış
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);

        // Yayın onayı bilgilendirmesi ve gizlilik metnine bağlantı (KVKK açık rıza).
        Assert.Contains("By submitting, you agree that your review, display name, country and photos are published", html, StringComparison.Ordinal);
        Assert.Contains("/en/legal/privacy-notice", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Order_not_yet_shipped_or_not_paid_has_no_review_section()
    {
        var paid = await OrderAsync(ship: false);
        var client = _factory.CreateBrowser();
        Assert.DoesNotContain("Review your items", await GetHtmlAsync(client, paid.Url), StringComparison.Ordinal);

        // Ödeme bekleyen sipariş: ödeme sayfasına yönlenir, sipariş açık kalır.
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var pendingClient = _factory.CreateBrowser();
        using var placed = await PaymentFlowClient.CheckoutAsync(pendingClient, seed);
        Assert.Equal(HttpStatusCode.Redirect, placed.StatusCode);
        var request = _factory.Gateway.Initialized.Last();
        var pendingUrl = $"/en/orders/{request.BasketId}?key={request.CallbackUrl.Query.Split("key=")[1][..43]}";

        var pending = await GetHtmlAsync(pendingClient, pendingUrl);
        Assert.Contains("Pay now", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("Review your items", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("Write a review", pending, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Buyer_submits_a_review_that_waits_for_approval()
    {
        var order = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, order.Url);
        var body = "Lovely bag " + Guid.NewGuid().ToString("N")[..8];

        using var response = await PostReviewAsync(client, order, token, order.LineId, 5, body);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.Contains($"/en/orders/{order.Number}", location, StringComparison.Ordinal);
        Assert.Contains("reviewed=true", location, StringComparison.OrdinalIgnoreCase);
        var review = Assert.Single(await ReviewsOfOrderAsync(order.Number));
        Assert.Equal(ReviewStatus.Pending, review.Status);
        Assert.Equal(5, review.Rating);
        Assert.Equal(body, review.Body);
        Assert.Equal("Ada L.", review.AuthorName);
        Assert.Equal("DE", review.CountryCode);
        Assert.Equal(order.ProductId, review.ProductId);
        Assert.Equal(order.LineId, review.OrderLineId);

        var after = await GetHtmlAsync(client, location);
        Assert.Contains("Awaiting approval", after, StringComparison.Ordinal);
        Assert.Contains("Thank you! Your review will appear on the product page", after, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"Review.Rating\"", after, StringComparison.Ordinal);

        // Onay beklerken ürün sayfasında görünmez.
        var product = await GetHtmlAsync(client, $"/en/p/{order.Seed.SlugEn}");
        Assert.DoesNotContain(body, product, StringComparison.Ordinal);
        Assert.DoesNotContain("aggregateRating", product, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Second_review_for_the_same_line_is_not_added()
    {
        var order = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, order.Url);

        using var first = await PostReviewAsync(client, order, token, order.LineId, 4, "First review");
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);

        using var second = await PostReviewAsync(client, order, token, order.LineId, 1, "Second review");
        var html = await ReadHtmlAsync(second);

        Assert.NotEqual(HttpStatusCode.Redirect, second.StatusCode);
        var review = Assert.Single(await ReviewsOfOrderAsync(order.Number));
        Assert.Equal("First review", review.Body);
        Assert.DoesNotContain("Second review", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Review_with_the_wrong_key_is_not_saved()
    {
        var order = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, order.Url);

        using var wrong = await PostReviewAsync(client, order with { Key = new string('x', 43) }, token, order.LineId, 5, "Forged review");
        using var none = await PostReviewAsync(client, order with { Key = string.Empty }, token, order.LineId, 5, "Forged review");

        Assert.NotEqual(HttpStatusCode.Redirect, wrong.StatusCode);
        Assert.NotEqual(HttpStatusCode.Redirect, none.StatusCode);
        Assert.Empty(await ReviewsOfOrderAsync(order.Number));
    }

    [Fact]
    public async Task Review_on_an_order_that_is_not_shipped_is_not_saved()
    {
        var order = await OrderAsync(ship: false);
        var other = await OrderAsync(ship: true); // geçerli bir antiforgery belirteci almak için
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, other.Url);

        using var response = await PostReviewAsync(client, order, token, order.LineId, 5, "Too early");

        Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(await ReviewsOfOrderAsync(order.Number));
    }

    [Fact]
    public async Task Order_key_cannot_review_a_line_of_someone_elses_order()
    {
        var mine = await OrderAsync(ship: true);
        var theirs = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, mine.Url);

        using var response = await PostReviewAsync(client, mine, token, theirs.LineId, 1, "Sabotage");

        Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(await ReviewsOfOrderAsync(mine.Number));
        Assert.Empty(await ReviewsOfOrderAsync(theirs.Number));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task Rating_outside_one_to_five_shows_the_error_and_saves_nothing(int rating)
    {
        var order = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, order.Url);

        using var response = await PostReviewAsync(client, order, token, order.LineId, rating, "Hmm");
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Please choose a rating from 1 to 5.", html, StringComparison.Ordinal);
        Assert.Contains("Hmm", html, StringComparison.Ordinal); // girilen metin korunur
        Assert.Empty(await ReviewsOfOrderAsync(order.Number));
    }

    [Fact]
    public async Task Empty_review_text_shows_the_error_and_saves_nothing()
    {
        var order = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, order.Url);

        using var response = await PostReviewAsync(client, order, token, order.LineId, 5, "  ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Please write your review", await ReadHtmlAsync(response), StringComparison.Ordinal);
        Assert.Empty(await ReviewsOfOrderAsync(order.Number));
    }

    [Fact]
    public async Task Review_with_a_photo_stores_it_and_four_photos_are_rejected()
    {
        var order = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, order.Url);

        using var four = await MultipartForms.PostAsync(client, ReviewUrl(order), token, ReviewFields(order.LineId, 5, "Too many"), photoCount: 4);
        Assert.Equal(HttpStatusCode.OK, four.StatusCode);
        Assert.Contains("We couldn't upload the photos", await ReadHtmlAsync(four), StringComparison.Ordinal);
        Assert.Empty(await ReviewsOfOrderAsync(order.Number));

        using var one = await MultipartForms.PostAsync(client, ReviewUrl(order), token, ReviewFields(order.LineId, 5, "With photo"), photoCount: 1);
        Assert.Equal(HttpStatusCode.Redirect, one.StatusCode);
        Assert.Single(Assert.Single(await ReviewsOfOrderAsync(order.Number)).Photos);
    }

    [Fact]
    public async Task Review_post_without_antiforgery_token_is_rejected()
    {
        var order = await OrderAsync(ship: true);
        using var content = new MultipartFormDataContent();
        foreach (var (name, value) in ReviewFields(order.LineId, 5, "No token"))
        {
            content.Add(new StringContent(value), name);
        }

        using var response = await _factory.CreateBrowser().PostAsync(ReviewUrl(order), content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await ReviewsOfOrderAsync(order.Number));
    }

    [Fact]
    public async Task Approved_review_shows_on_the_product_page_cards_and_structured_data()
    {
        var order = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, order.Url);
        var body = "Sturdy and pretty " + Guid.NewGuid().ToString("N")[..8];
        using (var response = await PostReviewAsync(client, order, token, order.LineId, 4, body))
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var review = await db.ProductReviews.SingleAsync(r => r.OrderId == order.OrderId);
            review.Approve(DateTimeOffset.UtcNow);
            review.Reply("Thank you so much!");
            await db.SaveChangesAsync();
        }

        var page = await GetHtmlAsync(client, $"/en/p/{order.Seed.SlugEn}");
        Assert.Contains(body, page, StringComparison.Ordinal);
        Assert.Contains("Verified buyer", page, StringComparison.Ordinal);
        Assert.Contains("Customer reviews", page, StringComparison.Ordinal);
        Assert.Contains("1 review", page, StringComparison.Ordinal);
        Assert.Contains("Thank you so much!", page, StringComparison.Ordinal);
        Assert.Contains("\"aggregateRating\":{\"@type\":\"AggregateRating\",\"ratingValue\":\"4.0\",\"reviewCount\":1}", page, StringComparison.Ordinal);
        Assert.Contains("Germany", page, StringComparison.Ordinal);
        Assert.Contains("reviews-layout", page, StringComparison.Ordinal);
        Assert.DoesNotContain("reviews-none", page, StringComparison.Ordinal);

        var category = await GetHtmlAsync(client, $"/en/c/{order.Seed.CategorySlugEn}");
        Assert.Contains("product-card__rating", category, StringComparison.Ordinal);
        Assert.Contains("(1)", category, StringComparison.Ordinal);

        var orderPage = await GetHtmlAsync(client, order.Url);
        Assert.Contains("Published", orderPage, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"Review.Rating\"", orderPage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Product_without_reviews_shows_a_single_line_instead_of_the_section()
    {
        var order = await OrderAsync(ship: false);
        var client = _factory.CreateBrowser();

        var page = await GetHtmlAsync(client, $"/en/p/{order.Seed.SlugEn}");

        Assert.Contains("class=\"reviews-none small\"", page, StringComparison.Ordinal);
        Assert.Contains("No reviews yet. Only customers who bought this piece can review it.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("reviews-layout", page, StringComparison.Ordinal);
        Assert.DoesNotContain("aggregateRating", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejected_review_stays_hidden_and_cannot_be_rewritten()
    {
        var order = await OrderAsync(ship: true);
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, order.Url);
        var body = "Rude words " + Guid.NewGuid().ToString("N")[..8];
        using (var response = await PostReviewAsync(client, order, token, order.LineId, 1, body))
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.ProductReviews.SingleAsync(r => r.OrderId == order.OrderId)).Reject();
            await db.SaveChangesAsync();
        }

        Assert.DoesNotContain(body, await GetHtmlAsync(client, $"/en/p/{order.Seed.SlugEn}"), StringComparison.Ordinal);

        using var again = await PostReviewAsync(client, order, token, order.LineId, 5, "Retry");
        Assert.NotEqual(HttpStatusCode.Redirect, again.StatusCode);
        Assert.Single(await ReviewsOfOrderAsync(order.Number));
    }

    // ---- Yardımcılar

    private sealed record ShippedOrder(string Number, string Key, int LineId, int OrderId, int ProductId, StorefrontSeed.Seed Seed)
    {
        public string Url => $"/en/orders/{Number}?key={Key}";
    }

    private static string ReviewUrl(ShippedOrder order) => $"/en/orders/{order.Number}/review?key={order.Key}";

    private static Dictionary<string, string> ReviewFields(int lineId, int rating, string body) => new()
    {
        ["lineId"] = lineId.ToString(CultureInfo.InvariantCulture),
        ["Review.Rating"] = rating.ToString(CultureInfo.InvariantCulture),
        ["Review.Body"] = body,
        ["Review.AuthorName"] = "Ada L.",
    };

    private static Task<HttpResponseMessage> PostReviewAsync(HttpClient client, ShippedOrder order, string token, int lineId, int rating, string body) =>
        MultipartForms.PostAsync(client, ReviewUrl(order), token, ReviewFields(lineId, rating, body));

    /// <summary>Ödenmiş sipariş; ship = true ise kargoya verilmiş.</summary>
    private async Task<ShippedOrder> OrderAsync(bool ship)
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        _factory.Gateway.Reset();
        var (number, key) = await PaymentFlowClient.PaidOrderAsync(_factory, seed);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.Include(o => o.Lines).SingleAsync(o => o.Number == number);
        if (ship)
        {
            order.MarkShipped("PTT", "RR123456789TR", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        return new ShippedOrder(number, key, order.Lines[0].Id, order.Id, seed.ProductId, seed);
    }

    private async Task<List<ProductReview>> ReviewsOfOrderAsync(string number)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orderId = await db.Orders.Where(o => o.Number == number).Select(o => o.Id).SingleAsync();
        return await db.ProductReviews.AsNoTracking().Include(r => r.Photos).Where(r => r.OrderId == orderId).ToListAsync();
    }
}
