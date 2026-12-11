using System.Globalization;
using CrochetSweett.Web.Content;

namespace CrochetSweett.UnitTests.Web;

public sealed class QuotePathTests
{
    [Fact]
    public void Turkish_quote_path_uses_the_turkish_slugs()
    {
        Assert.Equal("/tr/ozel-siparis/teklif/OS-2612-K7Q2M?key=abc", SitePages.QuotePath("tr", "OS-2612-K7Q2M", "abc"));
    }

    [Fact]
    public void English_quote_path_uses_the_english_slugs()
    {
        Assert.Equal("/en/custom-order/quote/OS-2612-K7Q2M?key=abc", SitePages.QuotePath("en", "OS-2612-K7Q2M", "abc"));
    }

    [Fact]
    public void Other_cultures_fall_back_to_english()
    {
        Assert.StartsWith("/en/custom-order/quote/", SitePages.QuotePath("de", "OS-1", "k"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a+b/c=d", "a%2Bb%2Fc%3Dd")]
    [InlineData("a&b=c", "a%26b%3Dc")]
    [InlineData("tırnak \"ı\"", "t%C4%B1rnak%20%22%C4%B1%22")]
    [InlineData("A-b_9", "A-b_9")]
    public void Key_is_url_encoded(string key, string encoded)
    {
        Assert.EndsWith("?key=" + encoded, SitePages.QuotePath("en", "OS-1", key), StringComparison.Ordinal);
        Assert.EndsWith("?key=" + encoded, SitePages.QuotePath("tr", "OS-1", key), StringComparison.Ordinal);
    }

    [Fact]
    public void Number_is_url_encoded_too()
    {
        Assert.Contains("/quote/OS%2F1%20x?key=", SitePages.QuotePath("en", "OS/1 x", "k"), StringComparison.Ordinal);
    }

    [Fact]
    public void Path_does_not_depend_on_the_current_culture()
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");

            Assert.Equal("/en/custom-order/quote/OS-1?key=K", SitePages.QuotePath("en", "OS-1", "K"));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }
}
