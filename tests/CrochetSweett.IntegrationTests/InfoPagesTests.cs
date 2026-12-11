using System.Net;
using CrochetSweett.Application.Content;
using Microsoft.Extensions.DependencyInjection;
using CrochetSweett.IntegrationTests.Infrastructure;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Hakkımızda ve SSS sayfaları: içerik yokken yok (404), girilince görünür; yanlış dildeki adres kalıcı yönlenir.</summary>
public sealed class InfoPagesTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task About_page_is_404_until_the_text_is_written_then_shows_it_in_each_language()
    {
        var browser = factory.CreateBrowser();
        foreach (var url in new[] { "/en/about", "/tr/hakkimizda" })
        {
            using var missing = await browser.GetAsync(url);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var saved = await scope.ServiceProvider.GetRequiredService<ISiteContentService>()
                .SaveAboutAsync("Elle orgu yapiyoruz, sevgiyle.", "We crochet by hand, with love.", null);
            Assert.True(saved.Succeeded);
        }

        var en = await GetHtmlAsync(browser, "/en/about");
        Assert.Contains("We crochet by hand, with love.", en, StringComparison.Ordinal);
        Assert.DoesNotContain("Elle orgu yapiyoruz", en, StringComparison.Ordinal);
        Assert.Contains("hreflang=\"tr\" href=\"https://localhost/tr/hakkimizda\"", en, StringComparison.Ordinal);

        var tr = await GetHtmlAsync(browser, "/tr/hakkimizda");
        Assert.Contains("Elle orgu yapiyoruz, sevgiyle.", tr, StringComparison.Ordinal);
        Assert.DoesNotContain("We crochet by hand", tr, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/en/hakkimizda", "/en/about")]
    [InlineData("/tr/about", "/tr/hakkimizda")]
    [InlineData("/en/sss", "/en/faq")]
    [InlineData("/tr/faq", "/tr/sss")]
    [InlineData("/en/iletisim", "/en/contact")]
    [InlineData("/tr/custom-order", "/tr/ozel-siparis")]
    [InlineData("/en/ozel-siparis?product=x", "/en/custom-order?product=x")]
    public async Task Address_in_the_wrong_language_redirects_permanently(string from, string to)
    {
        using var response = await factory.CreateBrowser().GetAsync(from);

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal(to, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Faq_page_is_404_until_a_question_exists_then_lists_it_with_structured_data()
    {
        var browser = factory.CreateBrowser();
        foreach (var url in new[] { "/en/faq", "/tr/sss" })
        {
            using var missing = await browser.GetAsync(url);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var saved = await scope.ServiceProvider.GetRequiredService<ISiteContentService>().SaveFaqAsync(null, new FaqInput
            {
                QuestionEn = "How long does shipping take?",
                QuestionTr = "Kargo ne kadar surer?",
                AnswerEn = "About a week.",
                AnswerTr = "Yaklasik bir hafta.",
            });
            Assert.True(saved.Succeeded);
        }

        var en = await GetHtmlAsync(browser, "/en/faq");
        Assert.Contains("How long does shipping take?", en, StringComparison.Ordinal);
        Assert.Contains("About a week.", en, StringComparison.Ordinal);
        Assert.Contains("<script type=\"application/ld+json\">", en, StringComparison.Ordinal);
        Assert.Contains("\"@type\":\"FAQPage\"", en, StringComparison.Ordinal);
        Assert.Contains("\"name\":\"How long does shipping take?\"", en, StringComparison.Ordinal);

        var tr = await GetHtmlAsync(browser, "/tr/sss");
        Assert.Contains("Kargo ne kadar surer?", tr, StringComparison.Ordinal);
        Assert.Contains("\"text\":\"Yaklasik bir hafta.\"", tr, StringComparison.Ordinal);
        Assert.DoesNotContain("How long does shipping take?", tr, StringComparison.Ordinal);
    }
}
