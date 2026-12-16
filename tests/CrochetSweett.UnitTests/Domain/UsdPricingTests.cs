using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Shopping;

namespace CrochetSweett.UnitTests.Domain;

public sealed class UsdPricingTests
{
    private static readonly ExchangeRates Rates = new(40.6123m, 0.9213m, DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData("60", "2440")]   // 2436,74 → 10'un katına yukarı
    [InlineData("24.5", "1000")] // 994,99 → 1000
    [InlineData("2", "82")]      // 81,22 → 100'ün altında tama yukarı
    [InlineData("1", "41")]
    [InlineData("0", "0")]
    public void Try_is_rounded_up_to_tens_above_100_and_whole_below(string usd, string expected) =>
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), UsdPricing.Convert(decimal.Parse(usd, System.Globalization.CultureInfo.InvariantCulture), Currency.TRY, Rates));

    [Theory]
    [InlineData("60", "56")]  // 55,28 → 56
    [InlineData("1", "1")]    // 0,92 → 1
    [InlineData("24.5", "23")]
    public void Eur_is_rounded_up_to_whole(string usd, string expected) =>
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), UsdPricing.Convert(decimal.Parse(usd, System.Globalization.CultureInfo.InvariantCulture), Currency.EUR, Rates));

    [Fact]
    public void Usd_stays_as_entered() => Assert.Equal(24.99m, UsdPricing.Convert(24.99m, Currency.USD, Rates));

    [Fact]
    public void Compare_at_price_that_rounds_to_the_sale_price_is_dropped()
    {
        Assert.Null(UsdPricing.ConvertCompareAt(60.05m, 2440m, Currency.TRY, Rates)); // 2438,77 → 2440 = satış fiyatı
        Assert.Equal(2850m, UsdPricing.ConvertCompareAt(70m, 2440m, Currency.TRY, Rates));
    }

    [Fact]
    public void Product_prices_and_option_adjustments_follow_the_dollar_price()
    {
        var product = Product.CreateDraft(1, new LocalizedText("Bag", "Çanta"));
        product.SetPrice(Currency.USD, 60m, 70m);
        var group = product.AddOptionGroup(new LocalizedText("Size", "Boy"), OptionDisplay.Buttons, isRequired: true);
        typeof(Entity).GetProperty(nameof(Entity.Id))!.SetValue(group, 50);
        product.AddOptionValue(50, new LocalizedText("Large", "Büyük"), null, [new Money(5m, Currency.USD)]);

        Assert.True(product.ApplyUsdPricing(Rates));

        Assert.Equal(new Money(2440m, Currency.TRY), product.BasePriceIn(Currency.TRY));
        Assert.Equal(new Money(56m, Currency.EUR), product.BasePriceIn(Currency.EUR));
        Assert.Equal(2850m, product.Prices.Single(p => p.Currency == Currency.TRY).CompareAtAmount);
        var value = product.OptionGroups.Single().Values.Single();
        Assert.Equal(new Money(210m, Currency.TRY), value.AdjustmentIn(Currency.TRY)); // 203,06 → 210
        Assert.Equal(new Money(5m, Currency.EUR), value.AdjustmentIn(Currency.EUR));   // 4,61 → 5
        Assert.False(product.ApplyUsdPricing(Rates)); // aynı kurla ikinci kez değişiklik yok
    }

    [Fact]
    public void Shipping_rates_and_free_shipping_limits_follow_the_dollar_rate()
    {
        var zone = ShippingZone.Create("Avrupa", ["DE"], 1);
        zone.SetRate(Currency.USD, 30m, 150m);

        Assert.True(zone.ApplyUsdPricing(Rates));

        Assert.Equal(1220m, zone.RateIn(Currency.TRY)!.Amount);   // 1218,37
        Assert.Equal(6100m, zone.RateIn(Currency.TRY)!.FreeAbove); // 6091,85
        Assert.Equal(28m, zone.RateIn(Currency.EUR)!.Amount);     // 27,64
    }
}
