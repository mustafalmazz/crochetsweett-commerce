using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Domain.Shopping;

namespace CrochetSweett.UnitTests.Domain;

public sealed class OrderingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 30, 0, TimeSpan.Zero);

    private static readonly Address Address = new("Ada Lovelace", "+44 20 7946 0958", "Baker St 221b", null, "London", null, "NW1", "GB");

    [Fact]
    public void Place_snapshots_lines_and_computes_totals()
    {
        var (order, token) = Place(shipping: 30m);

        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Equal(new Money(130m, Currency.USD), order.SubtotalMoney);
        Assert.Equal(new Money(160m, Currency.USD), order.TotalMoney);
        Assert.Equal(9, order.ProductionDaysMax);
        Assert.Matches(@"^CS-2612-[2-9A-HJKMNP-Z]{5}$", order.Number);
        Assert.Equal(43, token.Length);
        Assert.NotEqual(token, order.AccessTokenHash);
        Assert.True(order.HasAccessToken(token));
        Assert.False(order.HasAccessToken(token + "x"));
        Assert.False(order.HasAccessToken(null));
        Assert.Equal(Now, order.TermsAcceptedAt);
    }

    [Fact]
    public void Lines_in_another_currency_are_rejected()
    {
        var line = new OrderLine(1, "Bag", "", null, new Money(10m, Currency.EUR), 1, 3);

        Assert.Throws<CurrencyMismatchException>(() =>
            Order.Place("en", "a@b.co", Address, [line], new Money(5m, Currency.USD), null, Now));
    }

    [Fact]
    public void Empty_order_is_rejected()
    {
        Assert.Throws<DomainException>(() => Order.Place("en", "a@b.co", Address, [], new Money(5m, Currency.USD), null, Now));
    }

    [Fact]
    public void Status_changes_follow_the_allowed_path_and_are_recorded()
    {
        var (order, _) = Place();

        Assert.Throws<DomainException>(() => order.ChangeStatus(OrderStatus.Shipped, Now));
        order.ChangeStatus(OrderStatus.Paid, Now);
        order.ChangeStatus(OrderStatus.InProduction, Now, "  başladı ");
        order.MarkShipped("PTT", " RR123TR ", Now);
        Assert.Throws<DomainException>(() => order.ChangeStatus(OrderStatus.Paid, Now));
        order.ChangeStatus(OrderStatus.Delivered, Now);

        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Equal("RR123TR", order.TrackingNumber);
        Assert.Equal(4, order.StatusChanges.Count);
        Assert.Equal("başladı", order.StatusChanges[1].Note);
        Assert.Equal([OrderStatus.Refunded], order.NextStatuses);
    }

    [Fact]
    public void Confirmed_payment_marks_paid_once_and_checks_amount()
    {
        var (order, _) = Place(shipping: 30m);
        order.StartPayment("iyzico", "conv-1");

        Assert.Throws<DomainException>(() => order.ConfirmPayment("conv-1", "p-1", new Money(159m, Currency.USD), Now));
        Assert.Equal(PaymentStatus.Failed, order.Payments[0].Status);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);

        order.StartPayment("iyzico", "conv-2");
        Assert.True(order.ConfirmPayment("conv-2", "p-2", new Money(160m, Currency.USD), Now));
        Assert.False(order.ConfirmPayment("conv-2", "p-2", new Money(160m, Currency.USD), Now)); // tekrar gelen bildirim
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Single(order.StatusChanges);
        Assert.Throws<DomainException>(() => order.StartPayment("iyzico", "conv-3"));
    }

    [Fact]
    public void Shipping_zone_lists_countries_and_applies_free_limit()
    {
        var europe = ShippingZone.Create("Avrupa", ["de", " FR "], 2);
        europe.SetRate(Currency.EUR, 28m, freeAbove: 150m);

        Assert.True(europe.Lists("DE"));
        Assert.True(europe.Lists("fr"));
        Assert.False(europe.Lists("TR"));
        Assert.False(europe.IsRestOfWorld);
        Assert.Equal(new Money(28m, Currency.EUR), europe.Quote(new Money(149.99m, Currency.EUR)));
        Assert.Equal(Money.Zero(Currency.EUR), europe.Quote(new Money(150m, Currency.EUR)));
        Assert.Null(europe.Quote(new Money(10m, Currency.USD)));

        europe.SetRate(Currency.EUR, 0m, null);
        Assert.Equal(Money.Zero(Currency.EUR), europe.Quote(new Money(1m, Currency.EUR)));
        Assert.True(ShippingZone.Create("Dünya", [], 9).IsRestOfWorld);
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(10, 0)]
    [InlineData(10, -5)]
    public void Invalid_rates_are_rejected(decimal amount, int? freeAbove)
    {
        var zone = ShippingZone.Create("Türkiye", ["TR"], 1);

        Assert.Throws<DomainException>(() => zone.SetRate(Currency.TRY, amount, freeAbove));
    }

    [Fact]
    public void Invalid_country_code_is_rejected()
    {
        Assert.Throws<DomainException>(() => ShippingZone.Create("X", ["DEU"], 1));
    }

    private static (Order Order, string Token) Place(decimal shipping = 10m) =>
        Order.Place(
            "en",
            " ada@example.com ",
            Address,
            [
                new OrderLine(1, "Sunburst Bag", "Colour: Berry", "products/a", new Money(50m, Currency.USD), 2, 7),
                new OrderLine(2, "Beanie", "", null, new Money(30m, Currency.USD), 1, 9),
            ],
            new Money(shipping, Currency.USD),
            "  ",
            Now);
}
