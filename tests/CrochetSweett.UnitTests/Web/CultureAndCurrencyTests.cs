using CrochetSweett.Domain.Common;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Pricing;
using Microsoft.AspNetCore.Http;

namespace CrochetSweett.UnitTests.Web;

public sealed class CultureAndCurrencyTests
{
    [Theory]
    [InlineData(null, "en")]
    [InlineData("", "en")]
    [InlineData("tr-TR,tr;q=0.9,en;q=0.8", "tr")]
    [InlineData("en-US,en;q=0.9,tr;q=0.5", "en")]
    [InlineData("de-DE,de;q=0.9", "en")]
    [InlineData("de-DE,tr;q=0.7,en;q=0.5", "tr")]
    [InlineData("TR", "tr")]
    public void PickCulture_uses_highest_priority_supported_language(string? acceptLanguage, string expected)
    {
        var context = new DefaultHttpContext();
        if (acceptLanguage is not null)
        {
            context.Request.Headers.AcceptLanguage = acceptLanguage;
        }

        Assert.Equal(expected, LocalizationSetup.PickCulture(context.Request));
    }

    [Theory]
    [InlineData("USD", true, Currency.USD)]
    [InlineData("eur", true, Currency.EUR)]
    [InlineData("TRY", true, Currency.TRY)]
    [InlineData("1", false, default(Currency))]
    [InlineData("GBP", false, default(Currency))]
    [InlineData("", false, default(Currency))]
    [InlineData(null, false, default(Currency))]
    public void Currency_TryParse_accepts_only_offered_codes(string? value, bool ok, Currency expected)
    {
        Assert.Equal(ok, CurrencyContext.TryParse(value, out var parsed));
        if (ok)
        {
            Assert.Equal(expected, parsed);
        }
    }
}
