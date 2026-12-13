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

    private async Task<string> OrderPageAsync(OrderStatus status)
    {
        var order = await OrderSeed.PlaceAsync(factory, DateTimeOffset.UtcNow, status, Currency.USD, new OrderSeed.LineSpec(null, "Scarf", 1, 20m));
        return await GetHtmlAsync(factory.CreateBrowser(), $"/en/orders/{order.Number}?key={order.Key}");
    }

    private static int Count(string html, string part) => html.Split(part).Length - 1;
}
