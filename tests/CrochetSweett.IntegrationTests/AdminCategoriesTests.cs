using System.Net;
using CrochetSweett.IntegrationTests.Infrastructure;

namespace CrochetSweett.IntegrationTests;

/// <summary>Örnek admin modülünün uçtan uca akışı: giriş → kategori ekle/düzenle → vitrinde görün.</summary>
public sealed class AdminCategoriesTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Category_pages_require_login()
    {
        using var response = await factory.CreateBrowser().GetAsync("/admin/categories");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task Created_category_appears_in_admin_and_storefront_in_both_languages()
    {
        var client = await LoggedInAsync();

        using (var created = await PostAsync(client, "/admin/categories/create", "/admin/categories/create", new()
        {
            ["NameTr"] = "Şapkalar",
            ["NameEn"] = "Hats",
            ["SortOrder"] = "1",
            ["IsVisible"] = "true",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        }

        var list = await client.GetStringAsync("/admin/categories");
        Assert.Contains("kategorisi eklendi", list, StringComparison.Ordinal); // flash mesajı
        Assert.Contains("Şapkalar", list, StringComparison.Ordinal);

        var storefront = factory.CreateBrowser();
        var tr = await storefront.GetStringAsync("/tr/c/sapkalar");
        Assert.Contains("<h1>Şapkalar</h1>", tr, StringComparison.Ordinal);
        Assert.Contains("hreflang=\"en\" href=\"https://localhost/en/c/hats\"", tr, StringComparison.Ordinal);

        // Henüz satışta ürünü yok: sayfası açılır ama ana sayfada ve menüde bağlantı verilmez.
        var home = await storefront.GetStringAsync("/en");
        Assert.DoesNotContain("href=\"/en/c/hats\"", home, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_english_name_is_reported_on_the_form()
    {
        var client = await LoggedInAsync();

        using var response = await PostAsync(client, "/admin/categories/create", "/admin/categories/create", new()
        {
            ["NameTr"] = "Sadece Türkçe",
            ["NameEn"] = "",
        });
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("iki dilde", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hidden_category_is_not_shown_in_storefront()
    {
        var client = await LoggedInAsync();

        using (await PostAsync(client, "/admin/categories/create", "/admin/categories/create", new()
        {
            ["NameTr"] = "Gizli Raf",
            ["NameEn"] = "Hidden Shelf",
            ["IsVisible"] = "false",
        }))
        {
        }

        using var response = await factory.CreateBrowser().GetAsync("/en/c/hidden-shelf");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Editing_unknown_category_returns_404()
    {
        var client = await LoggedInAsync();

        using var response = await client.GetAsync("/admin/categories/edit/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<HttpClient> LoggedInAsync()
    {
        var client = factory.CreateBrowser();
        using var login = await PostAsync(client, "/admin/account/login", "/admin/account/login", new()
        {
            ["Email"] = SiteFactory.AdminEmail,
            ["Password"] = SiteFactory.AdminPassword,
        });
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string formPage, string action, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = await Forms.GetAntiforgeryTokenAsync(client, formPage);
        using var form = new FormUrlEncodedContent(fields);
        return await client.PostAsync(action, form);
    }
}
