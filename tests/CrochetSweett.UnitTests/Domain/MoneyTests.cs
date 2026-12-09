using CrochetSweett.Domain.Common;

namespace CrochetSweett.UnitTests.Domain;

public sealed class MoneyTests
{
    [Fact]
    public void Adding_same_currency_sums_amounts()
    {
        var total = new Money(10.50m, Currency.USD) + new Money(4.25m, Currency.USD);

        Assert.Equal(new Money(14.75m, Currency.USD), total);
    }

    [Fact]
    public void Adding_different_currencies_throws()
    {
        var usd = new Money(10m, Currency.USD);
        var tryMoney = new Money(10m, Currency.TRY);

        Assert.Throws<CurrencyMismatchException>(() => usd + tryMoney);
    }

    [Fact]
    public void Comparing_different_currencies_throws()
    {
        var usd = new Money(10m, Currency.USD);
        var eur = new Money(5m, Currency.EUR);

        Assert.Throws<CurrencyMismatchException>(() => usd > eur);
    }

    [Fact]
    public void Multiplying_by_quantity_keeps_currency()
    {
        var line = new Money(12.99m, Currency.EUR) * 3;

        Assert.Equal(new Money(38.97m, Currency.EUR), line);
    }

    [Fact]
    public void More_than_two_decimals_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new Money(1.005m, Currency.USD));
    }

    [Fact]
    public void Undefined_currency_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(1m, (Currency)999));
    }

    [Fact]
    public void ToString_is_culture_independent()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");

            Assert.Equal("1234.50 TRY", new Money(1234.5m, Currency.TRY).ToString());
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }
}
