using System.Globalization;
using CrochetSweett.Domain.Common;
using CrochetSweett.Web.ModelBinding;
using CrochetSweett.Web.Pricing;

namespace CrochetSweett.UnitTests.Web;

public sealed class MoneyInputAndFormatTests
{
    [Theory]
    [InlineData("12.50", 12.50)]
    [InlineData("12,50", 12.50)]
    [InlineData("1250", 1250)]
    [InlineData("1.250,50", 1250.50)]
    [InlineData("1,250.50", 1250.50)]
    [InlineData("1.250.000", 1250000)]
    [InlineData(" 2 000,75 ", 2000.75)]
    [InlineData("-5", -5)]
    public void Parses_both_decimal_conventions(string input, double expected)
    {
        Assert.True(FlexibleDecimalModelBinder.TryParse(input, out var value));
        Assert.Equal((decimal)expected, value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1.2.3")]
    [InlineData("1,25,0")]
    [InlineData("1.250,50,1")]
    [InlineData("12e3")]
    public void Rejects_ambiguous_or_invalid_input(string input)
    {
        Assert.False(FlexibleDecimalModelBinder.TryParse(input, out _));
    }

    [Fact]
    public void Parsing_does_not_depend_on_current_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.True(FlexibleDecimalModelBinder.TryParse("12.50", out var value));
            Assert.Equal(12.50m, value);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("en", 60, Currency.USD, "$60")]
    [InlineData("en", 60.5, Currency.USD, "$60.50")]
    [InlineData("en", 2000, Currency.TRY, "₺2,000")]
    [InlineData("tr", 2000, Currency.TRY, "₺2.000")]
    [InlineData("tr", 1250.5, Currency.EUR, "€1.250,50")]
    public void Formats_by_page_culture(string culture, double amount, Currency currency, string expected)
    {
        Assert.Equal(expected, MoneyFormatter.Format(new Money((decimal)amount, currency), CultureInfo.GetCultureInfo(culture)));
    }
}
