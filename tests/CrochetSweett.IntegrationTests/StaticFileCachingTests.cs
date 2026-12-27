using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.IntegrationTests.Infrastructure;

namespace CrochetSweett.IntegrationTests;

/// <summary>Sürüm etiketli dosyalar tarayıcıda bir yıl saklanır; sayfalar, etiketsiz dosyalar ve hatalar saklanmaz.</summary>
public sealed class StaticFileCachingTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Every_style_script_and_font_of_the_home_page_is_kept_by_the_browser()
    {
        var client = factory.CreateBrowser();
        var html = await ShopClient.GetHtmlAsync(client, "/en");
        var files = Regex.Matches(html, "(?:href|src)=\"(/(?:css|js|lib|fonts)/[^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(5))
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .ToList();

        Assert.True(files.Count >= 5, "Ana sayfada beklenenden az dosya var.");
        foreach (var file in files)
        {
            using var response = await client.GetAsync(file);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.MaxAge >= TimeSpan.FromDays(365), file);
        }
    }

    [Theory]
    [InlineData("/css/site.css", HttpStatusCode.OK)] // etiketsiz: yeni sürüm gecikmesin
    [InlineData("/js/yok.js?v=1", HttpStatusCode.NotFound)]
    [InlineData("/en?v=1", HttpStatusCode.OK)] // sayfa: fiyat ülkeye ve ziyaretçiye göre değişir
    public async Task Other_responses_are_not_kept(string path, HttpStatusCode expected)
    {
        using var response = await factory.CreateBrowser().GetAsync(path);

        Assert.Equal(expected, response.StatusCode);
        Assert.False(response.Headers.CacheControl?.MaxAge > TimeSpan.FromHours(1), path);
    }
}
