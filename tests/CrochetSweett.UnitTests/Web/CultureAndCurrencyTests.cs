using System.Globalization;
using CrochetSweett.Application.Shopping;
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
    [InlineData("de", null, null, "DE")] // seçilen ülke her şeyden önce gelir
    [InlineData("XX", null, "en-GB,en;q=0.8", "GB")] // geçersiz çerez yok sayılır, tarayıcının ülkesi kullanılır
    [InlineData(null, "tr", "de-DE", "TR")]
    [InlineData("DE", "tr", null, "DE")]
    [InlineData(null, "en", "en;q=0.9,fr-CA;q=0.5", "CA")]
    [InlineData(null, "en", null, "US")]
    public async Task Visitor_country_comes_from_the_choice_then_language_then_browser(string? cookie, string? culture, string? acceptLanguage, string expected)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture ?? "en");
            var context = new DefaultHttpContext();
            if (cookie is not null)
            {
                context.Request.Headers.Cookie = $"{MarketContext.CookieName}={cookie}";
            }

            if (acceptLanguage is not null)
            {
                context.Request.Headers.AcceptLanguage = acceptLanguage;
            }

            var visitor = await new MarketContext(new HttpContextAccessor { HttpContext = context }, new FixedMarkets()).GetAsync();
            Assert.Equal(expected, visitor.Country.Code);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private sealed class FixedMarkets : IMarketResolver
    {
        public Task<Market> ForCountryAsync(string? countryCode, CancellationToken cancellationToken = default) => Task.FromResult(Market.FromCurrency(Currency.USD));
    }
}
