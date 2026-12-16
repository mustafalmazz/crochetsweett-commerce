using CrochetSweett.Application.Content;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Ana sayfadaki "Hikâyemiz" bölümü: Hakkımızda metninin ilk paragrafından, fotoğraf varsa yanında.</summary>
public sealed class HomeStoryTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private const string StoryMarker = "aria-labelledby=\"story-title\"";

    private async Task<string> VersionAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<ISiteContentService>().GetProfileAsync()).Version;
    }

    private async Task SaveAboutAsync(string tr, string en)
    {
        var version = await VersionAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISiteContentService>().SaveAboutAsync(tr, en, version);
        Assert.True(result.Succeeded, string.Join(" | ", result.Errors.Values));
    }

    private async Task SetPhotoAsync(bool present)
    {
        var version = await VersionAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISiteContentService>();
        if (present)
        {
            await using var png = new MemoryStream(MultipartForms.PixelPng());
            Assert.True((await service.SetAboutImageAsync(png, "pixel.png", version)).Succeeded);
        }
        else
        {
            Assert.True((await service.RemoveAboutImageAsync(version)).Succeeded);
        }
    }

    private static string Section(string html)
    {
        var start = html.IndexOf(StoryMarker, StringComparison.Ordinal);
        if (start < 0)
        {
            return string.Empty;
        }

        return html[start..html.IndexOf("</section>", start, StringComparison.Ordinal)];
    }

    [Fact]
    public async Task Without_an_about_text_the_story_section_is_missing_in_both_languages()
    {
        await SaveAboutAsync(string.Empty, string.Empty);
        var browser = factory.CreateBrowser();

        foreach (var culture in new[] { "en", "tr" })
        {
            var html = await GetHtmlAsync(browser, "/" + culture);

            Assert.DoesNotContain("home-story", html, StringComparison.Ordinal);
            Assert.DoesNotContain("id=\"story-title\"", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_about_text_in_only_one_language_does_not_show_the_section()
    {
        await SaveAboutAsync("Sadece Türkçe metin.", string.Empty);

        var html = await GetHtmlAsync(factory.CreateBrowser(), "/tr");

        Assert.DoesNotContain("id=\"story-title\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_an_about_text_the_section_shows_the_first_paragraph_and_a_link_to_the_about_page_in_each_language()
    {
        await SaveAboutAsync(
            "# Biz kimiz\n\nBirinci TR paragraf, elde örülür.\n\nİkinci TR paragraf görünmemeli.",
            "# Who we are\n\nFirst EN paragraph, made by hand.\n\nSecond EN paragraph must stay hidden.");
        await SetPhotoAsync(false);
        var browser = factory.CreateBrowser();

        var en = Section(await GetHtmlAsync(browser, "/en"));
        var tr = Section(await GetHtmlAsync(browser, "/tr"));

        Assert.Contains("Our story", en, StringComparison.Ordinal);
        Assert.Contains("Stitch by stitch, with love", en, StringComparison.Ordinal);
        Assert.Contains("First EN paragraph, made by hand.", en, StringComparison.Ordinal);
        Assert.DoesNotContain("Second EN paragraph", en, StringComparison.Ordinal);
        Assert.DoesNotContain("Who we are", en, StringComparison.Ordinal);
        Assert.Contains("href=\"/en/about\"", en, StringComparison.Ordinal);
        Assert.Contains("Read our story", en, StringComparison.Ordinal);
        Assert.DoesNotContain("TR paragraf", en, StringComparison.Ordinal);

        Assert.Contains("Hikâyemiz", tr, StringComparison.Ordinal);
        Assert.Contains("İlmek ilmek, sevgiyle", tr, StringComparison.Ordinal);
        Assert.Contains("Birinci TR paragraf, elde örülür.", tr, StringComparison.Ordinal);
        Assert.DoesNotContain("İkinci TR paragraf", tr, StringComparison.Ordinal);
        Assert.Contains("href=\"/tr/hakkimizda\"", tr, StringComparison.Ordinal);
        Assert.Contains("Hikâyemizin devamı", tr, StringComparison.Ordinal);
        Assert.DoesNotContain("EN paragraph", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Html_in_the_about_text_is_escaped_on_the_home_page()
    {
        await SaveAboutAsync("<script>alert('tr')</script> Güvenli <b>metin</b>.", "<script>alert('en')</script> Safe <b>text</b> & more.");
        await SetPhotoAsync(false);
        var browser = factory.CreateBrowser();

        foreach (var culture in new[] { "en", "tr" })
        {
            using var response = await browser.GetAsync("/" + culture);
            var raw = await response.Content.ReadAsStringAsync();

            Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
            Assert.DoesNotContain("<script>alert(", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("<b>", raw, StringComparison.Ordinal);
            Assert.Contains("&lt;script&gt;alert(", raw, StringComparison.Ordinal);
            Assert.Contains("&lt;b&gt;", raw, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Without_a_photo_the_section_is_text_only_and_with_a_photo_it_has_the_image()
    {
        await SaveAboutAsync("Metin TR.", "Text EN.");
        await SetPhotoAsync(false);
        var browser = factory.CreateBrowser();

        var noPhoto = Section(await GetHtmlAsync(browser, "/en"));

        Assert.NotEmpty(noPhoto);
        Assert.Contains("home-story__inner--text", noPhoto, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", noPhoto, StringComparison.Ordinal);
        Assert.DoesNotContain("home-story__photo", noPhoto, StringComparison.Ordinal);

        await SetPhotoAsync(true);

        foreach (var (culture, alt) in new[] { ("en", "A glimpse of the CrochetSweett studio"), ("tr", "CrochetSweett atölyesinden bir kare") })
        {
            var withPhoto = Section(await GetHtmlAsync(browser, "/" + culture));

            Assert.Contains("<img", withPhoto, StringComparison.Ordinal);
            Assert.Contains("home-story__photo", withPhoto, StringComparison.Ordinal);
            Assert.Contains(alt, withPhoto, StringComparison.Ordinal);
            Assert.DoesNotContain("home-story__inner--text", withPhoto, StringComparison.Ordinal);
        }

        await SetPhotoAsync(false);
        Assert.Contains("home-story__inner--text", Section(await GetHtmlAsync(browser, "/en")), StringComparison.Ordinal);
    }
}
