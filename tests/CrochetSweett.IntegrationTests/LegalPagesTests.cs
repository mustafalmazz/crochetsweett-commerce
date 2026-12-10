using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.IntegrationTests.Infrastructure;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Yasal metinler: admin düzenleme ekranı ve vitrin sayfaları. Kayıt yapan akış tek testte, sırayla.</summary>
public sealed partial class LegalPagesTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private static readonly string[] AllTitles =
    [
        "Ön Bilgilendirme Formu",
        "Mesafeli Satış Sözleşmesi",
        "İade ve Değişim",
        "KVKK Aydınlatma Metni",
        "Çerez Politikası",
    ];

    [GeneratedRegex("name=\"version\" value=\"([^\"]*)\"")]
    private static partial Regex VersionField();

    [Fact]
    public async Task Anonymous_visitor_is_redirected_to_login()
    {
        using var response = await factory.CreateBrowser().GetAsync("/admin/legal");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/account/login", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Empty_document_shows_preparing_message_and_is_not_indexed()
    {
        var shopper = factory.CreateBrowser();

        var en = await GetHtmlAsync(shopper, "/en/legal/cookie-policy");
        Assert.Contains("<h1>Cookie Policy</h1>", en, StringComparison.Ordinal);
        Assert.Contains("This page is being prepared", en, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", en, StringComparison.Ordinal);
        Assert.DoesNotContain("Last updated", en, StringComparison.Ordinal);

        var tr = await GetHtmlAsync(shopper, "/tr/legal/cerez-politikasi");
        Assert.Contains("Bu sayfa hazırlanıyor", tr, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_slug_is_404_and_other_language_slug_redirects_permanently()
    {
        var shopper = factory.CreateBrowser();

        using var unknown = await shopper.GetAsync("/en/legal/nothing-here");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

        using var wrongLanguage = await shopper.GetAsync("/en/legal/cerez-politikasi");
        Assert.Equal(HttpStatusCode.MovedPermanently, wrongLanguage.StatusCode);
        Assert.Equal("/en/legal/cookie-policy", wrongLanguage.Headers.Location?.OriginalString);

        using var wrongTurkish = await shopper.GetAsync("/tr/legal/privacy-notice");
        Assert.Equal(HttpStatusCode.MovedPermanently, wrongTurkish.StatusCode);
        Assert.Equal("/tr/legal/kvkk-aydinlatma-metni", wrongTurkish.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Footer_links_all_five_pages_in_the_current_language()
    {
        var shopper = factory.CreateBrowser();

        var en = await GetHtmlAsync(shopper, "/en");
        foreach (var slug in new[] { "pre-information-form", "distance-sales-agreement", "returns", "privacy-notice", "cookie-policy" })
        {
            Assert.Contains($"href=\"/en/legal/{slug}\"", en, StringComparison.Ordinal);
        }

        Assert.Contains("<strong>Information</strong>", en, StringComparison.Ordinal);

        var tr = await GetHtmlAsync(shopper, "/tr");
        foreach (var slug in new[] { "on-bilgilendirme-formu", "mesafeli-satis-sozlesmesi", "iade-ve-degisim", "kvkk-aydinlatma-metni", "cerez-politikasi" })
        {
            Assert.Contains($"href=\"/tr/legal/{slug}\"", tr, StringComparison.Ordinal);
        }

        Assert.Contains("<strong>Bilgi</strong>", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_saves_documents_and_storefront_renders_them()
    {
        var admin = await LoggedInAsync();

        // Başta beşi de eksik.
        var list = await GetHtmlAsync(admin, "/admin/legal");
        foreach (var title in AllTitles)
        {
            Assert.Contains(title, list, StringComparison.Ordinal);
        }

        // Test sınıfı tek veritabanını paylaşır; başka test DistanceSales'i kaydetmiş olabilir. Bu yüzden sayılar göreli denetlenir.
        var missingBefore = Regex.Count(list, "Eksik: ", RegexOptions.None, TimeSpan.FromSeconds(5));
        var doneBefore = Regex.Count(list, "Tamam", RegexOptions.None, TimeSpan.FromSeconds(5));
        Assert.Equal(5, missingBefore + doneBefore);
        Assert.Contains("Eksik: Türkçe ve İngilizce metin boş", list, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", list, StringComparison.Ordinal);

        // Düzenleme ekranı: iki metin alanı, vitrin bağlantıları.
        var edit = await GetHtmlAsync(admin, "/admin/legal/edit/PreInformation");
        Assert.Contains("name=\"bodyTr\"", edit, StringComparison.Ordinal);
        Assert.Contains("name=\"bodyEn\"", edit, StringComparison.Ordinal);
        Assert.Contains("href=\"/tr/legal/on-bilgilendirme-formu\"", edit, StringComparison.Ordinal);
        Assert.Contains("href=\"/en/legal/pre-information-form\"", edit, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", edit, StringComparison.Ordinal);

        var version = VersionField().Match(edit).Groups[1].Value;
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/legal/edit/PreInformation");
        using var saved = await PostAsync(admin, "/admin/legal/save/PreInformation", token, new()
        {
            ["bodyTr"] = "# Kapsam\n\nBirinci satir\nIkinci satir\n\n- madde bir\n- madde iki\n\n<script>alert(1)</script>",
            ["bodyEn"] = "# Scope\n\nFirst line\nSecond line\n\n- item one\n- item two\n\n<script>alert(1)</script>",
            ["version"] = version,
        });
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        var after = await GetHtmlAsync(admin, "/admin/legal");
        Assert.Contains("\"Ön Bilgilendirme Formu\" kaydedildi.", after, StringComparison.Ordinal);
        Assert.Equal(missingBefore - 1, Regex.Count(after, "Eksik: ", RegexOptions.None, TimeSpan.FromSeconds(5)));
        Assert.Equal(doneBefore + 1, Regex.Count(after, "Tamam", RegexOptions.None, TimeSpan.FromSeconds(5)));

        // Vitrin (İngilizce).
        var shopper = factory.CreateBrowser();
        using var enResponse = await shopper.GetAsync("/en/legal/pre-information-form");
        Assert.Equal(HttpStatusCode.OK, enResponse.StatusCode);
        var en = await enResponse.Content.ReadAsStringAsync();
        Assert.Contains("<h1>Pre-Information Form</h1>", en, StringComparison.Ordinal);
        Assert.Contains("<h2>Scope</h2>", en, StringComparison.Ordinal);
        Assert.Contains("<p>First line<br />Second line</p>", en, StringComparison.Ordinal);
        Assert.Contains("<ul><li>item one</li><li>item two</li></ul>", en, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", en, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert", en, StringComparison.Ordinal);
        Assert.Contains("Last updated: ", en, StringComparison.Ordinal);
        Assert.Contains("hreflang=\"tr\" href=\"https://localhost/tr/legal/on-bilgilendirme-formu\"", en, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"robots\" content=\"noindex\"", en, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", en, StringComparison.Ordinal);

        // Vitrin (Türkçe).
        using var trResponse = await shopper.GetAsync("/tr/legal/on-bilgilendirme-formu");
        Assert.Equal(HttpStatusCode.OK, trResponse.StatusCode);
        var tr = await trResponse.Content.ReadAsStringAsync();
        Assert.Contains("<h2>Kapsam</h2>", tr, StringComparison.Ordinal);
        Assert.Contains("<p>Birinci satir<br />Ikinci satir</p>", tr, StringComparison.Ordinal);
        Assert.Contains("<ul><li>madde bir</li><li>madde iki</li></ul>", tr, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", tr, StringComparison.Ordinal);
        Assert.Contains("Son güncelleme", System.Net.WebUtility.HtmlDecode(tr), StringComparison.Ordinal);
        Assert.Contains("hreflang=\"en\" href=\"https://localhost/en/legal/pre-information-form\"", tr, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stale_version_is_a_conflict_and_changes_nothing()
    {
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/legal/edit/DistanceSales");

        // İki sekme de boş (sürümsüz) formu açtı; ilki kaydeder.
        using var first = await PostAsync(admin, "/admin/legal/save/DistanceSales", token, new()
        {
            ["bodyTr"] = "Ilk metin",
            ["bodyEn"] = "First text",
            ["version"] = string.Empty,
        });
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);

        using var stale = await PostAsync(admin, "/admin/legal/save/DistanceSales", token, new()
        {
            ["bodyTr"] = "Ikinci metin",
            ["bodyEn"] = "Second text",
            ["version"] = string.Empty,
        });
        var html = await ReadHtmlAsync(stale);
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        Assert.Contains("başka bir yerde değiştirildi", html, StringComparison.Ordinal);
        Assert.Contains("Ikinci metin", html, StringComparison.Ordinal);

        var shown = await GetHtmlAsync(factory.CreateBrowser(), "/en/legal/distance-sales-agreement");
        Assert.Contains("First text", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("Second text", shown, StringComparison.Ordinal);
    }

    private async Task<HttpClient> LoggedInAsync()
    {
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        using var login = await PostAsync(client, "/admin/account/login", token, new()
        {
            ["Email"] = SiteFactory.AdminEmail,
            ["Password"] = SiteFactory.AdminPassword,
        });
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }
}
