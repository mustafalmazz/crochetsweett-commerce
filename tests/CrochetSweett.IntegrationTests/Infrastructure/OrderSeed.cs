using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Siparişleri ödeme akışına girmeden doğrudan veritabanına ekler (rapor ve yorum testleri için).</summary>
internal static class OrderSeed
{
    private static readonly Address Buyer = new("Ada Lovelace", "+49 30 1234567", "Unter den Linden 1", null, "Berlin", null, "10117", "DE");

    /// <summary>Verilen durumda sipariş açar. Oluşturulma anı, sitenin TimeProvider'ından gelir (bkz. <see cref="ClockSiteFactory"/>).</summary>
    public static async Task<PlacedOrder> PlaceAsync(SiteFactory factory, DateTimeOffset now, OrderStatus status, Currency currency, params LineSpec[] lines)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var orderLines = lines.Select(l => l.ProductId is { } id
            ? new OrderLine(id, l.Name, string.Empty, null, new Money(l.UnitPrice, currency), l.Quantity, 5)
            : OrderLine.Custom(l.Name, "özel", null, new Money(l.UnitPrice, currency), 5)).ToList();
        var (order, key) = Order.Place("en", "ada@example.com", Buyer, orderLines, Money.Zero(currency), null, now);

        switch (status)
        {
            case OrderStatus.Paid:
                order.ChangeStatus(OrderStatus.Paid, now);
                break;
            case OrderStatus.InProduction:
                order.ChangeStatus(OrderStatus.Paid, now);
                order.ChangeStatus(OrderStatus.InProduction, now);
                break;
            case OrderStatus.Shipped:
                order.ChangeStatus(OrderStatus.Paid, now);
                order.MarkShipped("PTT", "RR123", now);
                break;
            case OrderStatus.Delivered:
                order.ChangeStatus(OrderStatus.Paid, now);
                order.MarkShipped("PTT", "RR123", now);
                order.ChangeStatus(OrderStatus.Delivered, now);
                break;
            case OrderStatus.Cancelled:
                order.ChangeStatus(OrderStatus.Cancelled, now);
                break;
            case OrderStatus.Refunded:
                order.ChangeStatus(OrderStatus.Paid, now);
                order.ChangeStatus(OrderStatus.Refunded, now);
                break;
        }

        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return new PlacedOrder(order.Id, [.. order.Lines.Select(l => l.Id)]) { Number = order.Number, Key = key };
    }

    /// <summary>Katalog ürününe bağlı satır; <paramref name="ProductId"/> null ise özel sipariş satırı (adet 1).</summary>
    public sealed record LineSpec(int? ProductId, string Name, int Quantity, decimal UnitPrice);

    public sealed record PlacedOrder(int OrderId, IReadOnlyList<int> LineIds)
    {
        public string Number { get; init; } = string.Empty;

        /// <summary>Misafir sipariş sayfasının gizli anahtarı (?key=).</summary>
        public string Key { get; init; } = string.Empty;
    }
}

/// <summary>Elle ilerletilen saat; sipariş/kayıt zamanları (CreatedAt) testin istediği ana sabitlenir.</summary>
public sealed class MutableTimeProvider : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Saati testin belirlediği site. Giriş çerezi gibi zamana bağlı akışlar için gerçek saatli <see cref="SiteFactory"/> tercih edilir.</summary>
public sealed class ClockSiteFactory : SiteFactory
{
    public MutableTimeProvider Clock { get; } = new();

    protected override void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<TimeProvider>(Clock);
}
