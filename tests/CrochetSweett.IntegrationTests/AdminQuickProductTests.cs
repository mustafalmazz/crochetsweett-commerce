using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>Hızlı ürün ekleme (/admin/products/quick) ve telefon için yeniden düzenlenen düzenleme sayfası işaretlemesi.</summary>
public sealed class AdminQuickProductTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private const string PixelPngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    [Fact]
    public async Task Quick_pages_require_login()
    {
        var client = factory.CreateBrowser();

        using var get = await client.GetAsync("/admin/products/quick");
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);

        using var content = new MultipartFormDataContent { { new StringContent("Gizli ürün"), "NameTr" } };
        using var post = await client.PostAsync("/admin/products/quick", content);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Contains("login", post.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Quick_form_has_camera_friendly_multi_file_input_and_no_inline_styles()
    {
        var client = await LoggedInAsync();
        var html = await client.GetStringAsync("/admin/products/quick");

        Assert.Contains("type=\"file\"", html, StringComparison.Ordinal);
        Assert.Contains("accept=\"image/*\"", html, StringComparison.Ordinal);
        Assert.Contains("multiple", html, StringComparison.Ordinal);
        Assert.Contains("enctype=\"multipart/form-data\"", html, StringComparison.Ordinal);
        Assert.Contains("data-photo-previews", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quick_creates_a_draft_with_usd_price_description_and_several_photos()
    {
        var categoryId = await NewCategoryAsync();
        var client = await LoggedInAsync();
        var name = "Hızlı Sepet " + Unique();

        using var response = await QuickPostAsync(client, categoryId, name, "25,50", "Elde örülmüş sepet.", Photo("a.png"), Photo("b.png"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(new Uri("https://localhost"), response.Headers.Location!).PathAndQuery;
        Assert.StartsWith("/admin/products/edit/", location, StringComparison.OrdinalIgnoreCase);
        var id = int.Parse(location[(location.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture);

        var view = await GetViewAsync(id);
        Assert.Equal(ProductStatus.Draft, view.Status);
        Assert.Equal(name, view.Details.NameTr);
        Assert.Equal(string.Empty, view.Details.NameEn);
        Assert.Equal("Elde örülmüş sepet.", view.Details.DescriptionTr);
        Assert.Equal(categoryId, view.Details.CategoryId);
        Assert.False(string.IsNullOrEmpty(view.Details.SlugTr)); // addan otomatik
        Assert.Equal(2, view.Images.Count);

        // 25,50 $ girildi; TL (1.020) ve euro (22,95 → 23) kurla hesaplandı.
        var prices = view.Prices.ToDictionary(p => p.Currency, p => p.Amount);
        Assert.Equal(25.50m, prices[Currency.USD]);
        Assert.Equal(1020m, prices[Currency.TRY]);
        Assert.Equal(23m, prices[Currency.EUR]);

        // Düzenleme sayfası: "kalanlar" kutusu, eksikler ilgili bölüme bağlı.
        var html = await client.GetStringAsync(location);
        Assert.Contains("Taslak kaydedildi. Yayınlamak için kalanlar:", html, StringComparison.Ordinal);
        Assert.Contains("data-tab-link", html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"#prices\" data-tab-link", html, StringComparison.Ordinal); // fiyat tamam
        Assert.Contains("href=\"#details\" data-tab-link", html, StringComparison.Ordinal); // İngilizce ad/adres/açıklama eksik
        Assert.DoesNotContain("En az bir görsel eklenmeli", html, StringComparison.Ordinal);

        // Kutu bir kez gösterilir; sayfa yenilenince kaybolur.
        var again = await client.GetStringAsync(location);
        Assert.DoesNotContain("Yayınlamak için kalanlar:", again, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quick_without_photos_price_or_description_still_creates_a_draft()
    {
        var categoryId = await NewCategoryAsync();
        var client = await LoggedInAsync();

        using var response = await QuickPostAsync(client, categoryId, "Sade Taslak " + Unique(), price: null, description: null);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(new Uri("https://localhost"), response.Headers.Location!).PathAndQuery;
        var view = await GetViewAsync(int.Parse(location[(location.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture));
        Assert.Empty(view.Images);
        Assert.All(view.Prices, p => Assert.Null(p.Amount));
        Assert.Contains("En az bir görsel eklenmeli.", view.PublishProblems);
    }

    [Fact]
    public async Task Quick_keeps_the_product_and_names_the_photo_that_failed_to_upload()
    {
        var categoryId = await NewCategoryAsync();
        var client = await LoggedInAsync();

        using var response = await QuickPostAsync(
            client,
            categoryId,
            "Yarım Kalan " + Unique(),
            "100",
            null,
            Photo("iyi.png"),
            new QuickFile("bozuk.txt", "text/plain", Encoding.UTF8.GetBytes("bu bir fotoğraf değil")),
            Photo("iyi2.png"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(new Uri("https://localhost"), response.Headers.Location!).PathAndQuery;
        var view = await GetViewAsync(int.Parse(location[(location.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture));
        Assert.Equal(2, view.Images.Count); // geçerli ikisi yüklendi, ürün duruyor

        var html = System.Net.WebUtility.HtmlDecode(await client.GetStringAsync(location));
        Assert.Contains("Fotoğraf yüklenemedi: bozuk.txt", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Fotoğraf yüklenemedi: iyi.png", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quick_validation_errors_stay_next_to_the_fields_and_keep_what_was_typed()
    {
        var client = await LoggedInAsync();

        // Ad yok, kategori yok, fiyat okunamıyor; açıklama ve fotoğraf var.
        using var response = await QuickPostAsync(client, categoryId: 0, name: "", price: "abc", description: "Yazdığım açıklama", Photo("a.png"));
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Ürünün adını yazın.", html, StringComparison.Ordinal);
        Assert.Contains("Kategori seçin.", html, StringComparison.Ordinal);
        Assert.Contains("Fiyatı rakamla yazın", html, StringComparison.Ordinal);
        Assert.Contains("Yazdığım açıklama", html, StringComparison.Ordinal);
        Assert.Contains("value=\"abc\"", html, StringComparison.Ordinal);
        Assert.Contains("Fotoğrafları tekrar seçin", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quick_keeps_name_and_category_after_a_price_error_and_creates_nothing()
    {
        var categoryId = await NewCategoryAsync();
        var client = await LoggedInAsync();
        var name = "Hatalı Fiyat " + Unique();

        using var response = await QuickPostAsync(client, categoryId, name, "-5", null);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Fiyat sıfırdan büyük olmalı.", html, StringComparison.Ordinal);
        Assert.Contains($"value=\"{name}\"", html, StringComparison.Ordinal);
        Assert.Contains($"value=\"{categoryId.ToString(CultureInfo.InvariantCulture)}\" selected", html, StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IProductAdminService>().ListAsync(new ProductListFilter(Query: name)));
    }

    [Fact]
    public async Task Quick_reports_a_duplicate_name_on_the_name_field()
    {
        var categoryId = await NewCategoryAsync();
        var client = await LoggedInAsync();
        var name = "Aynı Ad " + Unique();

        using var first = await QuickPostAsync(client, categoryId, name, null, null);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);

        using var second = await QuickPostAsync(client, categoryId, name, null, null);
        var html = await second.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Contains("Bu adla bir ürün zaten var.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Product_list_offers_a_prominent_quick_add_button_next_to_new_product()
    {
        var client = await LoggedInAsync();
        var html = await client.GetStringAsync("/admin/products");

        Assert.Contains("+ Hızlı ekle", html, StringComparison.Ordinal);
        Assert.Contains("+ Yeni ürün", html, StringComparison.Ordinal);
        Assert.Contains("/admin/products/quick", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("btn--quick", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_page_has_tab_panels_advanced_sections_and_a_compact_more_menu()
    {
        var productId = await NewProductAsync();
        var client = await LoggedInAsync();
        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");

        // Beş bölümün hepsi sekme paneli; sekme çubuğu, sekmenin hatırlanacağı anahtarı ve düzenleme adresini taşır.
        Assert.Equal(5, html.Split("data-tab-panel").Length - 1);
        Assert.Contains("data-section-tabs", html, StringComparison.Ordinal);
        Assert.Contains($"data-tab-key=\"product-{productId}\"", html, StringComparison.Ordinal);
        Assert.Contains($"data-edit-url=\"/admin/Products/Edit/{productId}\"", html, StringComparison.OrdinalIgnoreCase);

        // Gelişmiş: iki <details>; adresler ve eski fiyat içinde (alanlar yine formda, adlar aynı). Sıra artık formda yok (ok düğmeleri).
        Assert.Equal(2, html.Split("class=\"advanced\"").Length - 1);
        Assert.Contains("Gelişmiş", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"SortOrder\"", html, StringComparison.Ordinal);
        var firstAdvanced = html.IndexOf("class=\"advanced\"", StringComparison.Ordinal);
        foreach (var field in new[] { "name=\"SlugTr\"", "name=\"SlugEn\"" })
        {
            Assert.True(html.IndexOf(field, firstAdvanced, StringComparison.Ordinal) > firstAdvanced, field + " Gelişmiş içinde olmalı.");
        }

        var secondAdvanced = html.IndexOf("class=\"advanced\"", firstAdvanced + 1, StringComparison.Ordinal);
        Assert.True(html.IndexOf("name=\"Prices[0].CompareAtAmount\"", secondAdvanced, StringComparison.Ordinal) > secondAdvanced);

        // Satıcı tek dolar alanı görür; TL/euro satırları forma hiç gelmez.
        Assert.DoesNotContain("name=\"Prices[1]", html, StringComparison.Ordinal);

        // Adres alanları üstte (ad/açıklama bölümünde) değil; yani ilk "SlugTr" Gelişmiş'ten önce görünmez.
        Assert.True(html.IndexOf("name=\"SlugTr\"", StringComparison.Ordinal) > firstAdvanced);

        // Önizle düğmesi görünür, diğerleri "⋯ Diğer" menüsünde; form yolları değişmedi.
        Assert.Contains("⋯ Diğer", html, StringComparison.Ordinal);
        Assert.Contains("Önizle", html, StringComparison.Ordinal);
        Assert.Contains($"/admin/Products/Duplicate/{productId}", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"/admin/Products/Details/{productId}", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"/admin/Products/Prices/{productId}", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Yayınlamak için kalanlar:", html, StringComparison.Ordinal); // hızlı eklemeden gelinmedi
    }

    [Fact]
    public async Task Failed_save_marks_the_section_with_the_error_so_it_opens_automatically()
    {
        var productId = await NewProductAsync();
        var client = await LoggedInAsync();

        using var response = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/prices/{productId}", new()
        {
            ["Version"] = (await GetViewAsync(productId)).Version,
            ["Prices[0].Currency"] = "USD",
            ["Prices[0].Amount"] = "abc",
        });
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("data-error-section=\"prices\"", html, StringComparison.Ordinal);
        Assert.Contains("value=\"abc\"", html, StringComparison.Ordinal); // girilen korunur
    }

    [Fact]
    public void Publish_problems_link_to_the_section_that_fixes_them()
    {
        Assert.Equal("details", Web.Areas.Admin.Controllers.ProductSections.ForProblem("Ürün adı iki dilde de girilmeli."));
        Assert.Equal("details", Web.Areas.Admin.Controllers.ProductSections.ForProblem("Adres (slug) iki dilde de girilmeli."));
        Assert.Equal("details", Web.Areas.Admin.Controllers.ProductSections.ForProblem("Açıklama iki dilde de girilmeli."));
        Assert.Equal("prices", Web.Areas.Admin.Controllers.ProductSections.ForProblem("Dolar fiyatı girilmeli."));
        Assert.Equal("images", Web.Areas.Admin.Controllers.ProductSections.ForProblem("En az bir görsel eklenmeli."));
        Assert.Equal("options", Web.Areas.Admin.Controllers.ProductSections.ForProblem("Zorunlu \"Renk\" seçeneğinde en az bir aktif değer olmalı."));
        Assert.Equal("options", Web.Areas.Admin.Controllers.ProductSections.ForProblem("\"Renk / Kırmızı\" fiyat farkı tüm para birimlerinde girilmeli."));
    }

    // ---- Yardımcılar

    private sealed record QuickFile(string Name, string ContentType, byte[] Bytes);

    private static QuickFile Photo(string name) => new(name, "image/png", Convert.FromBase64String(PixelPngBase64));

    private static string Unique() => Guid.NewGuid().ToString("N")[..8];

    private static async Task<HttpResponseMessage> QuickPostAsync(HttpClient client, int categoryId, string name, string? price, string? description, params QuickFile[] photos)
    {
        using var content = new MultipartFormDataContent
        {
            { new StringContent(await Forms.GetAntiforgeryTokenAsync(client, "/admin/products/quick")), "__RequestVerificationToken" },
            { new StringContent(categoryId == 0 ? string.Empty : categoryId.ToString(CultureInfo.InvariantCulture)), "CategoryId" },
            { new StringContent(name), "NameTr" },
            { new StringContent(price ?? string.Empty), "PriceUsd" },
            { new StringContent(description ?? string.Empty), "DescriptionTr" },
        };

        foreach (var photo in photos)
        {
            var file = new ByteArrayContent(photo.Bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue(photo.ContentType);
            content.Add(file, "photos", photo.Name);
        }

        return await client.PostAsync("/admin/products/quick", content);
    }

    private async Task<int> NewCategoryAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var categories = scope.ServiceProvider.GetRequiredService<ICategoryAdminService>();
        var token = Unique();
        var result = await categories.CreateAsync(new CategoryInput { NameTr = "Kategori " + token, NameEn = "Category " + token });
        Assert.True(result.Succeeded);
        return result.Id!.Value;
    }

    private async Task<int> NewProductAsync()
    {
        var categoryId = await NewCategoryAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var products = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        var token = Unique();
        var result = await products.CreateDraftAsync(new ProductCreateInput { CategoryId = categoryId, NameTr = "Ürün " + token, NameEn = "Product " + token });
        Assert.True(result.Succeeded);
        return result.Id!.Value;
    }

    private async Task<ProductEditView> GetViewAsync(int productId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IProductAdminService>().GetAsync(productId))!;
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
