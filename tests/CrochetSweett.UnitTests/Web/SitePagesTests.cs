using System.Globalization;
using CrochetSweett.Web.Content;

namespace CrochetSweett.UnitTests.Web;

public sealed class SitePagesTests
{
    [Theory]
    [InlineData(SitePage.About, "en", "/en/about")]
    [InlineData(SitePage.About, "tr", "/tr/hakkimizda")]
    [InlineData(SitePage.Faq, "en", "/en/faq")]
    [InlineData(SitePage.Faq, "tr", "/tr/sss")]
    [InlineData(SitePage.Contact, "en", "/en/contact")]
    [InlineData(SitePage.Contact, "tr", "/tr/iletisim")]
    [InlineData(SitePage.CustomOrder, "en", "/en/custom-order")]
    [InlineData(SitePage.CustomOrder, "tr", "/tr/ozel-siparis")]
    public void Every_page_has_a_path_in_each_language(SitePage page, string culture, string expected)
    {
        Assert.Equal(expected, SitePages.Path(page, culture));
    }

    [Fact]
    public void Slug_falls_back_to_english_for_other_cultures()
    {
        Assert.Equal("about", SitePages.Slug(SitePage.About, "de"));
    }

    [Fact]
    public void Unknown_page_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SitePages.Slug((SitePage)99, "en"));
    }

    [Fact]
    public void Path_without_culture_uses_the_current_ui_culture()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");
            Assert.Equal("/tr/sss", SitePages.Path(SitePage.Faq));

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("/en/faq", SitePages.Path(SitePage.Faq));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void WhatsApp_link_escapes_the_prefilled_text()
    {
        Assert.Equal("https://wa.me/905321234567", SitePages.WhatsApp("905321234567"));
        Assert.Equal("https://wa.me/905321234567", SitePages.WhatsApp("905321234567", ""));
        Assert.Equal("https://wa.me/905321234567?text=Hello%20there%26more", SitePages.WhatsApp("905321234567", "Hello there&more"));
    }
}
