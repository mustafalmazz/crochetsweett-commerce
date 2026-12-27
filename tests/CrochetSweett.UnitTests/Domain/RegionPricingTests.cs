using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Shopping;

namespace CrochetSweett.UnitTests.Domain;

public sealed class RegionPricingTests
{
    private static readonly ExchangeRates Rates = new(40m, 0.9m, DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData(50, 0, 50)]
    [InlineData(50, 20, 60)]
    [InlineData(24.5, 0, 24.5)] // fark yoksa satıcının yazdığı tutar aynen kalır
    [InlineData(24.5, 10, 27)] // 26,95 → 27
    [InlineData(50, -10, 45)]
    [InlineData(0, 20, 0)]
    public void Region_percent_is_applied_and_rounded_up(decimal amount, decimal percent, decimal expected) =>
        Assert.Equal(new Money(expected, Currency.USD), new Market(2, Currency.USD, percent).Adjust(new Money(amount, Currency.USD)));

    [Fact]
    public void Own_region_price_beats_the_percent_and_other_regions_are_not_affected()
    {
        var product = Priced();
        product.SetRegionPrice(2, new Money(99m, Currency.USD));

        Assert.Equal(new Money(99m, Currency.USD), product.PriceIn(new Market(2, Currency.USD, 20m))!.Value.Price);
        Assert.Equal(new Money(60m, Currency.USD), product.PriceIn(new Market(3, Currency.USD, 20m))!.Value.Price);
        Assert.Equal(new Money(50m, Currency.USD), product.PriceIn(Currency.USD)!.Value.Price);

        product.SetRegionPrice(2, null);
        Assert.Empty(product.RegionPrices);
        Assert.Throws<DomainException>(() => product.SetRegionPrice(2, new Money(0m, Currency.USD)));
    }

    [Fact]
    public void Old_price_follows_the_region_and_disappears_when_it_is_not_higher()
    {
        var product = Priced(compareAt: 70m);
        Assert.Equal(new Money(84m, Currency.USD), product.PriceIn(new Market(2, Currency.USD, 20m))!.Value.CompareAt);

        product.SetRegionPrice(2, new Money(90m, Currency.USD));
        Assert.Null(product.PriceIn(new Market(2, Currency.USD, 20m))!.Value.CompareAt);
    }

    [Fact]
    public void Turkish_price_written_by_the_seller_survives_rate_changes_until_cleared()
    {
        var product = Priced();
        product.ApplyUsdPricing(Rates);
        Assert.Equal(2000m, product.BasePriceIn(Currency.TRY)!.Value.Amount);

        product.SetPrice(Currency.TRY, 1490m, null, isManual: true);
        product.ApplyUsdPricing(Rates with { UsdTry = 60m });
        Assert.Equal(1490m, product.BasePriceIn(Currency.TRY)!.Value.Amount);
        Assert.Equal(45m, product.BasePriceIn(Currency.EUR)!.Value.Amount);

        product.UseConvertedPrice(Currency.TRY);
        product.ApplyUsdPricing(Rates with { UsdTry = 60m });
        Assert.Equal(3000m, product.BasePriceIn(Currency.TRY)!.Value.Amount);
    }

    [Fact]
    public void Copy_keeps_region_and_turkish_prices()
    {
        var product = Priced();
        product.SetPrice(Currency.TRY, 1490m, null, isManual: true);
        product.SetRegionPrice(2, new Money(99m, Currency.USD));

        var copy = Product.CopyAsDraft(product, new LocalizedText("Copy", "Kopya"), new LocalizedText("copy", "kopya"));

        Assert.True(copy.Prices.Single(p => p.Currency == Currency.TRY).IsManual);
        Assert.Equal(99m, Assert.Single(copy.RegionPrices).Amount);
    }

    [Fact]
    public void Turkey_shipping_is_written_in_lira_and_takes_no_percent()
    {
        var turkey = ShippingZone.Create("Türkiye", ["TR"], 1, Currency.TRY);
        turkey.SetRate(Currency.TRY, 150m, 3300m);
        turkey.ApplyUsdPricing(Rates);

        Assert.Equal((4m, 83m), (turkey.RateIn(Currency.USD)!.Amount, turkey.RateIn(Currency.USD)!.FreeAbove)); // 3,75 → 4 ; 82,5 → 83
        Assert.Equal(150m, turkey.RateIn(Currency.TRY)!.Amount);
        Assert.Throws<DomainException>(() => turkey.SetPricePercent(10m));

        var america = ShippingZone.Create("ABD", ["US"], 2);
        america.SetPricePercent(20m);
        Assert.Equal(20m, america.Market.Percent);
        Assert.Throws<DomainException>(() => america.SetPricePercent(201m));
        Assert.Throws<DomainException>(() => america.SetPricePercent(-51m));
    }

    private static Product Priced(decimal? compareAt = null)
    {
        var product = Product.CreateDraft(1, new LocalizedText("Bag", "Çanta"));
        product.SetPrice(Currency.USD, 50m, compareAt);
        return product;
    }
}
