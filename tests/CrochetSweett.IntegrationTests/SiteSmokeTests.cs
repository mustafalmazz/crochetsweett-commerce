using System.Net;
using CrochetSweett.IntegrationTests.Infrastructure;

namespace CrochetSweett.IntegrationTests;

public sealed class SiteSmokeTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Theory]
    [InlineData("tr-TR,tr;q=0.9", "/tr")]
    [InlineData("en-US,en;q=0.9", "/en")]
    [InlineData("fr-FR", "/en")]
    public async Task Root_redirects_to_browser_language(string acceptLanguage, string expected)
    {
        var client = factory.CreateBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.AcceptLanguage.ParseAdd(acceptLanguage);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(expected, response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("/en", "lang=\"en\"", "Crocheted")]
    [InlineData("/tr", "lang=\"tr\"", "El emeği,")]
    public async Task Home_renders_in_url_language(string url, string langAttribute, string heading)
    {
        var html = await factory.CreateBrowser().GetStringAsync(url);

        Assert.Contains(langAttribute, html, StringComparison.Ordinal);
        Assert.Contains(heading, html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/tr", "TR", "TRY")]
    [InlineData("/en", "US", "USD")]
    public async Task Default_country_and_currency_follow_the_language(string url, string country, string currency)
    {
        var html = await factory.CreateBrowser().GetStringAsync(url);

        Assert.Contains($"<option value=\"{country}\" selected=\"selected\">", html, StringComparison.Ordinal);
        Assert.Contains($"<span>{country} · {currency}</span>", System.Net.WebUtility.HtmlDecode(html), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chosen_country_is_remembered_and_redirect_stays_local()
    {
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/tr");

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["country"] = "DE",
            ["returnUrl"] = "https://evil.example/phish",
            ["__RequestVerificationToken"] = token,
        });
        using var response = await client.PostAsync("/tr/Country/Set", form);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("evil.example", response.Headers.Location?.OriginalString ?? string.Empty, StringComparison.Ordinal);

        var html = await client.GetStringAsync("/tr");
        Assert.Contains("<span>DE · EUR</span>", System.Net.WebUtility.HtmlDecode(html), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Post_without_antiforgery_token_is_rejected()
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["country"] = "DE" });

        using var response = await factory.CreateBrowser().PostAsync("/en/Country/Set", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_page_returns_localized_404()
    {
        using var response = await factory.CreateBrowser().GetAsync("/en/does-not-exist/here");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("404", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Security_headers_are_present()
    {
        using var response = await factory.CreateBrowser().GetAsync("/en");

        var csp = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("script-src 'self'", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", csp, StringComparison.Ordinal);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
    }

    [Fact]
    public async Task Health_endpoint_reports_healthy_database()
    {
        using var response = await factory.CreateBrowser().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
