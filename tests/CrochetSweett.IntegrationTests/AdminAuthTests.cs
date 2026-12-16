using System.Net;
using CrochetSweett.IntegrationTests.Infrastructure;

namespace CrochetSweett.IntegrationTests;

public sealed class AdminAuthTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/dashboard")]
    public async Task Admin_pages_require_login(string url)
    {
        using var response = await factory.CreateBrowser().GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://localhost/admin/account/login", response.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Admin_can_log_in_and_out()
    {
        var client = factory.CreateBrowser();

        using (var login = await PostLoginAsync(client, SiteFactory.AdminEmail, SiteFactory.AdminPassword))
        {
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        }

        using (var dashboard = await client.GetAsync("/admin"))
        {
            Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
            var html = await dashboard.Content.ReadAsStringAsync();
            Assert.Contains("noindex", html, StringComparison.Ordinal);
        }

        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin");
        using var logoutForm = new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
        using (await client.PostAsync("/admin/account/logout", logoutForm))
        {
        }

        using var after = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_shows_generic_error()
    {
        var client = factory.CreateBrowser();

        using var response = await PostLoginAsync(client, SiteFactory.AdminEmail, "wrong-password-123");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("E-posta veya şifre hatalı.", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// Oturum çerezi SameSite=Strict olduğu için dışarıdan bir bağlantıyla gelince giriş formu "oturumsuz" görünür; form
    /// gönderilince çerez gider. Bu durumda 400 değil, doğrudan panele geçilmeli.
    /// </summary>
    [Fact]
    public async Task Login_form_rendered_without_the_session_cookie_goes_to_the_panel_when_already_signed_in()
    {
        var client = factory.CreateBrowser();
        var anonymousToken = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        using (var login = await PostLoginAsync(client, SiteFactory.AdminEmail, SiteFactory.AdminPassword))
        {
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        }

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = SiteFactory.AdminEmail,
            ["Password"] = "yanlış-olsa-da-fark-etmez",
            ["__RequestVerificationToken"] = anonymousToken,
        });
        using var response = await client.PostAsync("/admin/account/login", form);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/admin", response.Headers.Location?.OriginalString.TrimEnd('/'), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_without_a_form_token_is_rejected()
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = SiteFactory.AdminEmail,
            ["Password"] = SiteFactory.AdminPassword,
        });
        using var response = await factory.CreateBrowser().PostAsync("/admin/account/login", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string email, string password)
    {
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["__RequestVerificationToken"] = token,
        });
        return await client.PostAsync("/admin/account/login", form);
    }
}
