using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.IntegrationTests.Infrastructure;

namespace CrochetSweett.IntegrationTests;

/// <summary>İki adımlı doğrulama: kurulum → kodla giriş → kurtarma koduyla giriş (tek kullanımlık).</summary>
public sealed partial class AdminTwoFactorTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Two_factor_setup_and_sign_in_flow()
    {
        // 1) Şifreyle giriş (2FA henüz kapalı) ve kurulum sayfası
        var client = factory.CreateBrowser();
        using (var login = await PostAsync(client, "/admin/account/login", "/admin/account/login", PasswordFields()))
        {
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        }

        using var setupPage = await client.GetAsync("/admin/security/setup");
        Assert.True(setupPage.Headers.CacheControl?.NoStore, "Gizli anahtarı içeren sayfa önbelleğe alınmamalı.");
        var setupHtml = await setupPage.Content.ReadAsStringAsync();
        var key = SecretKeyRegex().Match(setupHtml).Groups["key"].Value;
        Assert.False(string.IsNullOrWhiteSpace(key), "Kurulum anahtarı sayfada bulunamadı.");

        // QR kodu satır içi SVG; CSP gereği style niteliği yok.
        Assert.Contains("<svg class=\"qr\"", setupHtml, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", setupHtml, StringComparison.Ordinal);

        // 2) Yanlış kod reddedilir, 2FA açılmaz
        using (var wrong = await PostAsync(client, "/admin/security/setup", "/admin/security/setup", new() { ["Code"] = "000000" }))
        {
            Assert.Contains("Kod doğrulanamadı", await wrong.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // 3) Doğru kod → 2FA açılır, 10 kurtarma kodu bir kez gösterilir
        List<string> recoveryCodes;
        using (var ok = await PostAsync(client, "/admin/security/setup", "/admin/security/setup", new() { ["Code"] = Totp.Compute(key, DateTimeOffset.UtcNow) }))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            Assert.True(ok.Headers.CacheControl?.NoStore, "Kurtarma kodu sayfası önbelleğe alınmamalı.");
            recoveryCodes = [.. RecoveryCodeRegex().Matches(await ok.Content.ReadAsStringAsync()).Select(m => m.Groups["code"].Value)];
        }

        Assert.Equal(10, recoveryCodes.Count);

        // 4) Yeni oturum: şifre artık yetmez, kod adımına yönlendirir
        var second = factory.CreateBrowser();
        using (var login = await PostAsync(second, "/admin/account/login", "/admin/account/login", PasswordFields()))
        {
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
            Assert.Contains("/admin/Account/LoginTwoFactor", login.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        using (var dashboard = await second.GetAsync("/admin"))
        {
            Assert.Equal(HttpStatusCode.Redirect, dashboard.StatusCode); // henüz giriş yapılmadı
        }

        using (var wrongCode = await PostAsync(second, "/admin/account/logintwofactor", "/admin/account/logintwofactor", new() { ["Code"] = "123456" }))
        {
            Assert.Contains("Kod hatalı", await wrongCode.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        using (var codeLogin = await PostAsync(second, "/admin/account/logintwofactor", "/admin/account/logintwofactor", new() { ["Code"] = Totp.Compute(key, DateTimeOffset.UtcNow) }))
        {
            Assert.Equal(HttpStatusCode.Redirect, codeLogin.StatusCode);
        }

        using (var dashboard = await second.GetAsync("/admin"))
        {
            Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        }

        // 5) Kurtarma kodu bir kez çalışır
        Assert.Equal(HttpStatusCode.OK, (await RecoveryLoginAsync(recoveryCodes[0])).StatusCode);
        var reused = await RecoveryLoginAsync(recoveryCodes[0]);
        Assert.Equal(HttpStatusCode.OK, reused.StatusCode);
        Assert.Contains("Kod hatalı", await reused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_factor_step_without_password_redirects_to_login()
    {
        using var response = await factory.CreateBrowser().GetAsync("/admin/account/logintwofactor");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/Account/Login", response.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Şifre + kurtarma koduyla giriş. Başarılıysa panel (200), değilse kod sayfası (200, hata mesajıyla).</summary>
    private async Task<HttpResponseMessage> RecoveryLoginAsync(string recoveryCode)
    {
        var client = factory.CreateBrowser();
        using (await PostAsync(client, "/admin/account/login", "/admin/account/login", PasswordFields()))
        {
        }

        using var step = await PostAsync(client, "/admin/account/logintwofactor", "/admin/account/logintwofactor", new()
        {
            ["Code"] = recoveryCode,
            ["UseRecoveryCode"] = "true",
        });

        return step.StatusCode == HttpStatusCode.Redirect ? await client.GetAsync("/admin") : await CloneAsync(step);
    }

    private static async Task<HttpResponseMessage> CloneAsync(HttpResponseMessage response) =>
        new(response.StatusCode) { Content = new StringContent(await response.Content.ReadAsStringAsync()) };

    private static Dictionary<string, string> PasswordFields() => new()
    {
        ["Email"] = SiteFactory.AdminEmail,
        ["Password"] = SiteFactory.AdminPassword,
    };

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string formPage, string action, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = await Forms.GetAntiforgeryTokenAsync(client, formPage);
        using var form = new FormUrlEncodedContent(fields);
        return await client.PostAsync(action, form);
    }

    [GeneratedRegex("<kbd class=\"secret-key\">(?<key>[A-Z2-7 ]+)</kbd>")]
    private static partial Regex SecretKeyRegex();

    [GeneratedRegex("<li><kbd>(?<code>[^<]+)</kbd></li>")]
    private static partial Regex RecoveryCodeRegex();
}
