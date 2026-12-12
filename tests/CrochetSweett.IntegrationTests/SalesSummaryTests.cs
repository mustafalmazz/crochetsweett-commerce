using CrochetSweett.Application.Ordering;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.OrderSeed;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// Admin satış özeti (IOrderAdminService.SalesSummaryAsync). Saat testten ayarlanır. Sınıf tek veritabanını paylaşır;
/// bu yüzden her test kendi yılında (diğer testlerle çakışmayan tarihlerde) sipariş açar.
/// </summary>
public sealed class SalesSummaryTests(ClockSiteFactory factory) : IClassFixture<ClockSiteFactory>
{
    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0, int second = 0) =>
        new(year, month, day, hour, minute, second, TimeSpan.Zero);

    [Fact]
    public async Task Only_paid_in_production_shipped_and_delivered_orders_are_counted()
    {
        await ResetAsync();
        var created = Utc(2031, 5, 10, 9);
        foreach (var status in Enum.GetValues<OrderStatus>())
        {
            await SellAsync(created, status, Currency.USD, new LineSpec(null, "Özel parça", 1, 100m));
        }

        var summary = await SummaryAtAsync(Utc(2031, 5, 15, 10));

        Assert.Equal(4, summary.OrdersThisMonth);
        Assert.Equal(new Money(400m, Currency.USD), Assert.Single(summary.RevenueThisMonth));
        Assert.Equal(0, summary.OrdersLastMonth);
        Assert.Empty(summary.RevenueLastMonth);
        Assert.Equal(4, summary.Last30Days.Sum(d => d.Orders));
    }

    [Fact]
    public async Task Revenue_is_kept_per_currency_without_conversion()
    {
        await ResetAsync();
        await SellAsync(Utc(2032, 8, 2, 9), OrderStatus.Paid, Currency.USD, new LineSpec(null, "A", 1, 100m));
        await SellAsync(Utc(2032, 8, 3, 9), OrderStatus.Shipped, Currency.USD, new LineSpec(null, "B", 1, 50m));
        await SellAsync(Utc(2032, 8, 4, 9), OrderStatus.Delivered, Currency.TRY, new LineSpec(null, "C", 1, 2000m));
        await SellAsync(Utc(2032, 8, 5, 9), OrderStatus.InProduction, Currency.EUR, new LineSpec(null, "D", 1, 30m));
        await SellAsync(Utc(2032, 7, 10, 9), OrderStatus.Paid, Currency.USD, new LineSpec(null, "E", 1, 70m));
        await SellAsync(Utc(2032, 7, 11, 9), OrderStatus.Paid, Currency.TRY, new LineSpec(null, "F", 1, 500m));

        var summary = await SummaryAtAsync(Utc(2032, 8, 20, 12));

        Assert.Equal(3, summary.RevenueThisMonth.Count);
        Assert.Contains(new Money(150m, Currency.USD), summary.RevenueThisMonth);
        Assert.Contains(new Money(2000m, Currency.TRY), summary.RevenueThisMonth);
        Assert.Contains(new Money(30m, Currency.EUR), summary.RevenueThisMonth);
        Assert.Equal(4, summary.OrdersThisMonth);
        Assert.Equal(2, summary.RevenueLastMonth.Count);
        Assert.Contains(new Money(70m, Currency.USD), summary.RevenueLastMonth);
        Assert.Contains(new Money(500m, Currency.TRY), summary.RevenueLastMonth);
        Assert.Equal(2, summary.OrdersLastMonth);
    }

    [Fact]
    public async Task Month_and_chart_boundaries_follow_turkey_time()
    {
        await ResetAsync();
        // Şimdi: 15 Mart 2033 13:00 (Türkiye). Ay sınırı: 28 Şubat 21:00 UTC = 1 Mart 00:00 TR.
        await SellAsync(Utc(2033, 2, 28, 20, 59, 59), OrderStatus.Paid, Currency.USD, new LineSpec(null, "Şubat sonu", 1, 10m)); // 28 Şubat 23:59:59 TR
        await SellAsync(Utc(2033, 2, 28, 21), OrderStatus.Paid, Currency.USD, new LineSpec(null, "Mart başı", 1, 20m)); // 1 Mart 00:00 TR
        await SellAsync(Utc(2033, 3, 14, 22, 30), OrderStatus.Paid, Currency.USD, new LineSpec(null, "Bugün", 1, 30m)); // 15 Mart 01:30 TR
        await SellAsync(Utc(2033, 2, 13, 20, 59, 59), OrderStatus.Paid, Currency.USD, new LineSpec(null, "Grafik öncesi", 1, 40m)); // 13 Şubat 23:59:59 TR
        await SellAsync(Utc(2033, 2, 13, 21), OrderStatus.Paid, Currency.USD, new LineSpec(null, "Grafik ilk gün", 1, 50m)); // 14 Şubat 00:00 TR

        var summary = await SummaryAtAsync(Utc(2033, 3, 15, 10));

        Assert.Equal(2, summary.OrdersThisMonth);
        Assert.Equal(new Money(50m, Currency.USD), Assert.Single(summary.RevenueThisMonth));
        Assert.Equal(3, summary.OrdersLastMonth);
        Assert.Equal(new Money(100m, Currency.USD), Assert.Single(summary.RevenueLastMonth));

        Assert.Equal(30, summary.Last30Days.Count);
        Assert.Equal(new DateOnly(2033, 2, 14), summary.Last30Days[0].Date);
        Assert.Equal(new DateOnly(2033, 3, 15), summary.Last30Days[^1].Date);
        Assert.Equal(30, summary.Last30Days.Select(d => d.Date).Distinct().Count());
        Assert.Equal(
            [new DateOnly(2033, 2, 14), new DateOnly(2033, 2, 28), new DateOnly(2033, 3, 1), new DateOnly(2033, 3, 15)],
            summary.Last30Days.Where(d => d.Orders > 0).Select(d => d.Date));
        Assert.Equal(4, summary.Last30Days.Sum(d => d.Orders)); // 13 Şubat siparişi grafikte yok
        Assert.Equal(1, summary.MaxDailyOrders);
    }

    [Fact]
    public async Task Last_thirty_days_end_on_the_current_turkish_day_even_late_in_utc()
    {
        await ResetAsync();
        // 15 Mart 22:30 UTC = 16 Mart 01:30 TR.
        var summary = await SummaryAtAsync(Utc(2036, 3, 15, 22, 30));

        Assert.Equal(30, summary.Last30Days.Count);
        Assert.Equal(new DateOnly(2036, 3, 16), summary.Last30Days[^1].Date);
        Assert.Equal(new DateOnly(2036, 2, 16), summary.Last30Days[0].Date);
        Assert.All(summary.Last30Days, d => Assert.Equal(0, d.Orders));
        Assert.Equal(0, summary.MaxDailyOrders);
    }

    [Fact]
    public async Task Without_sales_everything_is_empty()
    {
        await ResetAsync();
        var summary = await SummaryAtAsync(Utc(2035, 1, 10, 12));

        Assert.Empty(summary.RevenueThisMonth);
        Assert.Empty(summary.RevenueLastMonth);
        Assert.Equal(0, summary.OrdersThisMonth);
        Assert.Equal(0, summary.OrdersLastMonth);
        Assert.Empty(summary.TopProducts);
        Assert.Equal(30, summary.Last30Days.Count);
    }

    [Fact]
    public async Task Top_products_rank_by_quantity_exclude_custom_lines_and_use_the_current_turkish_name()
    {
        await ResetAsync();
        var p1 = await StorefrontSeed.ProductAsync(factory);
        var p2 = await StorefrontSeed.ProductAsync(factory);
        var p3 = await StorefrontSeed.ProductAsync(factory);
        var p4 = await StorefrontSeed.ProductAsync(factory);
        var p5 = await StorefrontSeed.ProductAsync(factory);
        var unsold = await StorefrontSeed.ProductAsync(factory);
        var p7 = await StorefrontSeed.ProductAsync(factory);
        var recent = Utc(2034, 6, 1, 9);

        await SellAsync(recent, OrderStatus.Paid, Currency.USD, new LineSpec(p1.ProductId, "Old English line name", 3, 60m), new LineSpec(p2.ProductId, "x", 1, 60m));
        await SellAsync(recent, OrderStatus.Shipped, Currency.EUR, new LineSpec(p1.ProductId, "Eski ad", 2, 55m), new LineSpec(p3.ProductId, "x", 4, 55m));
        await SellAsync(recent, OrderStatus.Delivered, Currency.TRY, new LineSpec(p4.ProductId, "x", 4, 2000m));
        await SellAsync(recent, OrderStatus.Paid, Currency.USD, new LineSpec(null, "Özel battaniye", 1, 90m), new LineSpec(p5.ProductId, "x", 1, 60m));
        await SellAsync(recent, OrderStatus.Paid, Currency.USD, new LineSpec(p7.ProductId, "x", 1, 60m));
        await SellAsync(recent, OrderStatus.PendingPayment, Currency.USD, new LineSpec(unsold.ProductId, "x", 100, 60m));
        await SellAsync(recent, OrderStatus.Cancelled, Currency.USD, new LineSpec(unsold.ProductId, "x", 50, 60m));
        await SellAsync(recent, OrderStatus.Refunded, Currency.USD, new LineSpec(unsold.ProductId, "x", 40, 60m));
        await SellAsync(Utc(2034, 5, 10, 9), OrderStatus.Paid, Currency.USD, new LineSpec(p2.ProductId, "x", 50, 60m)); // 30 günden eski

        var summary = await SummaryAtAsync(Utc(2034, 6, 15, 10));

        // p1 = 5; p3 = p4 = 4 (eşitlikte küçük kimlik önce); p2 = p5 = 1 (p7 de 1 ama beşinci sıradan sonra kalır).
        Assert.Equal([p1.ProductId, p3.ProductId, p4.ProductId, p2.ProductId, p5.ProductId], summary.TopProducts.Select(t => t.ProductId));
        Assert.Equal([5, 4, 4, 1, 1], summary.TopProducts.Select(t => t.Quantity));
        Assert.Equal(p1.NameTr, summary.TopProducts[0].Name);
        Assert.DoesNotContain(summary.TopProducts, t => t.ProductId == unsold.ProductId);
        Assert.DoesNotContain(summary.TopProducts, t => t.Name.Contains("Özel battaniye", StringComparison.Ordinal));
    }

    // ---- Yardımcılar

    // Özet "şimdi"den sonraki siparişleri hariç tutmaz (gerçekte gelecekte sipariş olmaz); testler arası sızıntıyı önlemek için başta temizlenir.
    private async Task ResetAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.ExecuteDeleteAsync();
    }

    private async Task SellAsync(DateTimeOffset createdAt, OrderStatus status, Currency currency, params LineSpec[] lines)
    {
        factory.Clock.Now = createdAt;
        await PlaceAsync(factory, createdAt, status, currency, lines);
    }

    private async Task<SalesSummary> SummaryAtAsync(DateTimeOffset now)
    {
        factory.Clock.Now = now;
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IOrderAdminService>().SalesSummaryAsync();
    }
}
