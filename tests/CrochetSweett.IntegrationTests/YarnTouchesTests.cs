using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.IntegrationTests.Infrastructure;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Örgü dokunuşları: ana sayfadaki ponpon ve sipariş sayfasındaki atkı görünümlü takip.</summary>
public sealed class YarnTouchesTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Pompom_appears_only_when_there_are_at_least_two_featured_products()
    {
        var client = factory.CreateBrowser();
        await StorefrontSeed.ProductAsync(factory, featured: true);
        var one = await GetHtmlAsync(client, "/tr");
        Assert.DoesNotContain("data-pompom", one, StringComparison.Ordinal);
        Assert.DoesNotContain("pompom.js", one, StringComparison.Ordinal);

        var second = await StorefrontSeed.ProductAsync(factory, featured: true);
        var tr = await GetHtmlAsync(client, "/tr");
        Assert.Contains("data-pompom-ball", tr, StringComparison.Ordinal);
        Assert.Contains("data-pompom-canvas aria-hidden=\"true\"", tr, StringComparison.Ordinal);
        Assert.Contains("pompom.js", tr, StringComparison.Ordinal);
        Assert.Contains("İpi çekin, size bir ürün seçelim", tr, StringComparison.Ordinal);
        Assert.Equal(2, Count(tr, "data-pompom-item"));
        Assert.Contains($"href=\"/tr/p/{second.SlugTr}\"", tr, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", tr, StringComparison.Ordinal);

        var en = await GetHtmlAsync(client, "/en");
        Assert.Contains("Picked for you", en, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(OrderStatus.PendingPayment, 0, 0, null)]
    [InlineData(OrderStatus.Paid, 1, 0, "Paid")]
    [InlineData(OrderStatus.InProduction, 1, 1, "Being crocheted")]
    [InlineData(OrderStatus.Shipped, 2, 1, "Shipped")]
    [InlineData(OrderStatus.Delivered, 4, 0, "Delivered")]
    public async Task Order_page_knits_the_scarf_up_to_the_current_step(OrderStatus status, int done, int partial, string? current)
    {
        var html = await OrderPageAsync(status);

        Assert.Equal(4, Count(html, "<li class=\"knit__step"));
        Assert.Equal(done, Count(html, " is-done"));
        Assert.Equal(partial, Count(html, " is-part"));
        Assert.Equal(current is null ? 0 : 1, Count(html, "aria-current=\"step\""));
        if (current is not null)
        {
            Assert.Contains($"{current}<span class=\"visually-hidden\">, current step</span>", html, StringComparison.Ordinal);
        }

        // Tığ, sipariş tamamlanınca kalkar.
        Assert.Equal(status != OrderStatus.Delivered, html.Contains("knit__hook-tip", StringComparison.Ordinal));
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Refunded)]
    public async Task Cancelled_or_refunded_order_has_no_scarf(OrderStatus status)
    {
        Assert.DoesNotContain("knit__step", await OrderPageAsync(status), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(OrderStatus.PendingPayment, false)]
    [InlineData(OrderStatus.Paid, true)]
    [InlineData(OrderStatus.InProduction, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    public async Task Bow_is_tied_only_on_a_freshly_paid_order(OrderStatus status, bool tied)
    {
        var html = await OrderPageAsync(status);

        Assert.Equal(tied, html.Contains("class=\"yarn-bow\"", StringComparison.Ordinal));
        Assert.Equal(tied, html.Contains("<script src=\"/js/yarn-art.js?v=", StringComparison.Ordinal)); // fiyonku yünle çizen betik
    }

    [Theory]
    [InlineData("tr", "Bu ilmek kaçmış", "Aradığınız sayfayı bulamadık.")]
    [InlineData("en", "We dropped a stitch", "find that page.")]
    public async Task Missing_page_has_a_thread_that_is_a_plain_link_home(string lang, string heading, string message)
    {
        using var response = await factory.CreateBrowser().GetAsync($"/{lang}/no-such-page");
        var html = System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains($"<h1>{heading}</h1>", html, StringComparison.Ordinal);
        Assert.Contains(message, html, StringComparison.Ordinal);
        Assert.Contains($"<a class=\"ravel\" href=\"/{lang}\"", html, StringComparison.Ordinal);
        Assert.Contains("js/ravel.js", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_cart_shows_the_yarn_ball_and_still_says_it_is_empty()
    {
        var html = await GetHtmlAsync(factory.CreateBrowser(), "/tr/cart");

        Assert.Contains("yarn-roll__ball", html, StringComparison.Ordinal);
        // Yün çizimlerini site.js gerektiğinde yükler; adresleri sürümlü olmalı ki güncellenince tarayıcıda eskisi kalmasın.
        Assert.Contains("data-yarn=\"/js/yarn.js?v=", html, StringComparison.Ordinal);
        Assert.Contains("data-yarn-art=\"/js/yarn-art.js?v=", html, StringComparison.Ordinal);
        Assert.Contains("Sepetiniz henüz örülmedi", html, StringComparison.Ordinal);
        Assert.Contains("Sepetiniz boş.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Product_photo_carries_the_sewn_handmade_tag_and_home_sections_a_stitch_line()
    {
        var seed = await StorefrontSeed.ProductAsync(factory, featured: true);
        var client = factory.CreateBrowser();

        Assert.Contains("<span class=\"sewn-tag\">El yapımı</span>", await GetHtmlAsync(client, $"/tr/p/{seed.SlugTr}"), StringComparison.Ordinal);
        var home = await GetHtmlAsync(client, "/tr");
        Assert.Contains("class=\"stitch-line\" data-chain=\"live\" aria-hidden=\"true\"", home, StringComparison.Ordinal);
        Assert.Contains("/js/chain.js", home, StringComparison.Ordinal);
    }

    private async Task<string> OrderPageAsync(OrderStatus status)
    {
        var order = await OrderSeed.PlaceAsync(factory, DateTimeOffset.UtcNow, status, Currency.USD, new OrderSeed.LineSpec(null, "Scarf", 1, 20m));
        return await GetHtmlAsync(factory.CreateBrowser(), $"/en/orders/{order.Number}?key={order.Key}");
    }

    private static int Count(string html, string part) => html.Split(part).Length - 1;
}
