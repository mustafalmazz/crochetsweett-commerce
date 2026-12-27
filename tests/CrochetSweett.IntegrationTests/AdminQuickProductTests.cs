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
        Assert.Contains("data-photo-crops", html, StringComparison.Ordinal); // her fotoğraf için kırpma çerçevesi
        Assert.Contains("data-photo-step", html, StringComparison.Ordinal);
        Assert.Contains("name=\"photos\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wizard_has_four_steps_with_publish_and_hidden_save_and_no_draft_wording()
    {
        var client = await LoggedInAsync();
        var html = await client.GetStringAsync("/admin/products/quick");

        Assert.Equal(4, html.Split("data-wizard-step=").Length - 1);
        Assert.Contains("data-usd-price", html, StringComparison.Ordinal);
        Assert.Contains("value=\"publish\"", html, StringComparison.Ordinal);
        Assert.Contains("Yayınla", html, StringComparison.Ordinal);
        Assert.Contains("Şimdilik gizli kaydet", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Taslak", html, StringComparison.Ordinal);
        Assert.Contains("name=\"NameEn\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"PriceTry\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wizard_publishes_in_one_go_when_nothing_is_missing_and_writes_the_single_language_to_both()
    {
        var categoryId = await NewCategoryAsync();
        var client = await LoggedInAsync();
        var name = "Wizard Bag " + Unique();

        using var response = await WizardPostAsync(client, "publish", categoryId, name, "40", "Hand crocheted bag.", Photo("a.png"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(new Uri("https://localhost"), response.Headers.Location!).PathAndQuery;
        var view = await GetViewAsync(int.Parse(location[(location.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture));
        Assert.Equal(ProductStatus.Published, view.Status);
        Assert.Empty(view.PublishProblems);
        Assert.Equal(name, view.Details.NameTr);
        Assert.Equal(name, view.Details.NameEn);
        Assert.Equal("Hand crocheted bag.", view.Details.DescriptionTr);
        Assert.Equal("Hand crocheted bag.", view.Details.DescriptionEn);
        Assert.Equal(view.Details.SlugTr, view.Details.SlugEn);
        Assert.Equal(1, view.Details.ProductionDaysMin);
        Assert.Equal(3, view.Details.ProductionDaysMax);
        Assert.Equal(string.Empty, view.Details.CareNotesTr);
        Assert.Equal(string.Empty, view.Details.SizeInfoEn);
        Assert.Null(view.Details.CraftHours);

        var html = await client.GetStringAsync(location);
        Assert.Contains("Ürün satışa açıldı.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wizard_publish_without_photo_keeps_the_product_hidden_and_lists_what_is_missing()
    {
        var categoryId = await NewCategoryAsync();
        var client = await LoggedInAsync();

        using var response = await WizardPostAsync(client, "publish", categoryId, "Fotosuz " + Unique(), "40", "Açıklama");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(new Uri("https://localhost"), response.Headers.Location!).PathAndQuery;
        var view = await GetViewAsync(int.Parse(location[(location.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture));
        Assert.Equal(ProductStatus.Draft, view.Status);

        var html = await client.GetStringAsync(location);
        Assert.Contains("henüz satışta değil", html, StringComparison.Ordinal);
        Assert.Contains("href=\"#images\" data-tab-link", html, StringComparison.Ordinal);
        Assert.Contains("Gizli", html, StringComparison.Ordinal);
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
        Assert.Equal(name, view.Details.NameEn);
        Assert.Equal("Elde örülmüş sepet.", view.Details.DescriptionTr);
        Assert.Equal("Elde örülmüş sepet.", view.Details.DescriptionEn);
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
        Assert.Contains("Ürün kaydedildi, şimdilik gizli.", html, StringComparison.Ordinal); // iki dil de dolu, fotoğraf var: eksik yok
        Assert.DoesNotContain("href=\"#prices\" data-tab-link", html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"#details\" data-tab-link", html, StringComparison.Ordinal);

        // Kutu bir kez gösterilir; sayfa yenilenince kaybolur.
        var again = await client.GetStringAsync(location);
        Assert.DoesNotContain("şimdilik gizli.", again, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quick_without_photos_or_description_still_saves_hidden_and_price_is_required()
    {
        var categoryId = await NewCategoryAsync();
        var client = await LoggedInAsync();

        using var response = await QuickPostAsync(client, categoryId, "Sade Gizli " + Unique(), price: "10", description: null);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(new Uri("https://localhost"), response.Headers.Location!).PathAndQuery;
        var view = await GetViewAsync(int.Parse(location[(location.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture));
        Assert.Empty(view.Images);
        Assert.Equal(10m, view.Prices.Single(p => p.Currency == Currency.USD).Amount);
        Assert.Contains("En az bir görsel eklenmeli.", view.PublishProblems);

        using var noPrice = await QuickPostAsync(client, categoryId, "Fiyatsız " + Unique(), price: null, description: null);
        Assert.Equal(HttpStatusCode.OK, noPrice.StatusCode);
        Assert.Contains("Fiyatı yazın.", await noPrice.Content.ReadAsStringAsync(), StringComparison.Ordinal);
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

        using var first = await QuickPostAsync(client, categoryId, name, "5", null);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);

        using var second = await QuickPostAsync(client, categoryId, name, "5", null);
        var html = await second.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Contains("Bu adla bir ürün zaten var.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Product_list_offers_a_single_prominent_add_button()
    {
        var client = await LoggedInAsync();
        var html = await client.GetStringAsync("/admin/products");

        Assert.Contains("+ Ürün ekle", html, StringComparison.Ordinal);
        Assert.DoesNotContain("+ Yeni ürün", html, StringComparison.Ordinal);
        Assert.DoesNotContain("+ Hızlı ekle", html, StringComparison.Ordinal);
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

        // Kapalı bölümler: bölge fiyatları ve eski fiyat. Adres, sıra, bakım notu, ölçü ve el emeği alanları artık formda yok.
        Assert.Equal(2, html.Split("class=\"advanced\"").Length - 1);
        var advanced = html.IndexOf("class=\"advanced\"", StringComparison.Ordinal);
        Assert.True(html.IndexOf("name=\"Prices[0].CompareAtAmount\"", advanced, StringComparison.Ordinal) > advanced);
        foreach (var gone in new[] { "SortOrder", "SlugTr", "SlugEn", "CareNotesTr", "SizeInfoTr", "CraftHours", "ProductionDaysMin" })
        {
            Assert.DoesNotContain($"name=\"{gone}\"", html, StringComparison.Ordinal);
        }

        // Satıcı tek dolar alanı görür; TL/euro satırları forma hiç gelmez.
        Assert.DoesNotContain("name=\"Prices[1]", html, StringComparison.Ordinal);

        // Bilgiler + fiyat tek formda, tek Kaydet; üretim süresi hazır seçimler.
        Assert.Contains($"/admin/Products/Save/{productId}", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, html.Split("form-actions--sticky").Length - 1);
        Assert.DoesNotContain($"/admin/Products/Details/{productId}", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"/admin/Products/Prices/{productId}", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1–3 gün", html, StringComparison.Ordinal);
        Assert.Contains("3–7 gün", html, StringComparison.Ordinal);
        Assert.Contains("1–2 hafta", html, StringComparison.Ordinal);

        // Önizle düğmesi görünür, diğerleri "⋯ Diğer" menüsünde.
        Assert.Contains("⋯ Diğer", html, StringComparison.Ordinal);
        Assert.Contains("Önizle", html, StringComparison.Ordinal);
        Assert.Contains($"/admin/Products/Duplicate/{productId}", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("şimdilik gizli.", html, StringComparison.Ordinal); // sihirbazdan gelinmedi

        // Durum adları ve düğmeler sade: Satışa aç (eksik varken pasif), Gizle yok (zaten gizli), Kaldır.
        Assert.Contains("Satışa aç", html, StringComparison.Ordinal);
        Assert.Contains("disabled", html[html.IndexOf("Satışa aç", StringComparison.Ordinal)..], StringComparison.Ordinal);
        Assert.Contains(">Kaldır<", html, StringComparison.Ordinal);
        foreach (var old in new[] { "Yayınla<", "Yayından kaldır", "Taslağa al", "Arşivle", "Yayınlamaya hazır", "tüm para birimlerinde girilmelidir", "Grup sırası" })
        {
            Assert.DoesNotContain(old, html, StringComparison.Ordinal);
        }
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

    [Fact]
    public async Task Save_writes_the_single_language_to_both_sides_clears_removed_fields_and_saves_the_price_together()
    {
        var productId = await NewProductAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
            var details = (await service.GetAsync(productId))!.Details;
            details.CareNotesTr = "Elde yıkayın";
            details.SizeInfoEn = "35 cm";
            details.CraftHours = 8;
            Assert.True((await service.UpdateDetailsAsync(productId, details)).Succeeded);
        }

        var before = await GetViewAsync(productId);
        var client = await LoggedInAsync();
        using var response = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/save/{productId}", new()
        {
            ["Version"] = before.Version,
            ["CategoryId"] = before.Details.CategoryId.ToString(CultureInfo.InvariantCulture),
            ["Name"] = "Tek Dil Adı",
            ["Description"] = "Tek dil açıklama",
            ["Production"] = "7-14",
            ["IsFeatured"] = "false",
            ["Prices[0].Currency"] = "USD",
            ["Prices[0].Amount"] = "30",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var after = await GetViewAsync(productId);
        Assert.Equal("Tek Dil Adı", after.Details.NameTr);
        Assert.Equal("Tek Dil Adı", after.Details.NameEn);
        Assert.Equal("Tek dil açıklama", after.Details.DescriptionTr);
        Assert.Equal("Tek dil açıklama", after.Details.DescriptionEn);
        Assert.Equal((7, 14), (after.Details.ProductionDaysMin, after.Details.ProductionDaysMax));
        Assert.Equal(string.Empty, after.Details.CareNotesTr);
        Assert.Equal(string.Empty, after.Details.SizeInfoEn);
        Assert.Null(after.Details.CraftHours);
        Assert.Equal(before.Details.SlugTr, after.Details.SlugTr); // bağlantılar bozulmaz
        Assert.Equal(30m, after.Prices.Single(p => p.Currency == Currency.USD).Amount);
    }

    [Fact]
    public async Task Save_keeps_typed_values_on_a_validation_error_and_a_custom_production_time_is_offered()
    {
        var productId = await NewProductAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
            var details = (await service.GetAsync(productId))!.Details;
            (details.ProductionDaysMin, details.ProductionDaysMax) = (5, 6);
            Assert.True((await service.UpdateDetailsAsync(productId, details)).Succeeded);
        }

        var client = await LoggedInAsync();
        var page = await client.GetStringAsync($"/admin/products/edit/{productId}");
        Assert.Contains("5–6 gün", page, StringComparison.Ordinal); // listede olmayan mevcut süre de gösterilir
        Assert.Matches("value=\"5-6\"[^>]*selected", page);

        var view = await GetViewAsync(productId);
        using var response = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/save/{productId}", new()
        {
            ["Version"] = view.Version,
            ["CategoryId"] = view.Details.CategoryId.ToString(CultureInfo.InvariantCulture),
            ["Name"] = "",
            ["Description"] = "Yazdığım açıklama",
            ["Production"] = "1-3",
            ["Prices[0].Currency"] = "USD",
            ["Prices[0].Amount"] = "abc",
        });
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Ürünün adını yazın.", html, StringComparison.Ordinal);
        Assert.Contains("Yazdığım açıklama", html, StringComparison.Ordinal);
        Assert.Contains("value=\"abc\"", html, StringComparison.Ordinal);
        Assert.Equal(view.Details.NameTr, (await GetViewAsync(productId)).Details.NameTr);
    }

    [Fact]
    public async Task Option_group_and_value_take_a_single_name_for_both_languages_and_show_as_short_rows()
    {
        var productId = await NewProductAsync();
        var client = await LoggedInAsync();

        using (var group = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/addgroup/{productId}", new()
        {
            ["Version"] = (await GetViewAsync(productId)).Version,
            ["name"] = "Color",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, group.StatusCode);
        }

        var groupId = (await GetViewAsync(productId)).OptionGroups.Single().Id;
        using (var value = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/addvalue/{productId}", new()
        {
            ["Version"] = (await GetViewAsync(productId)).Version,
            ["groupId"] = groupId.ToString(CultureInfo.InvariantCulture),
            ["label"] = "Red",
            ["SwatchHex"] = "#D32F2F",
            ["Adjustments[0].Currency"] = "USD",
            ["Adjustments[0].Amount"] = "2",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, value.StatusCode);
        }

        var row = (await GetViewAsync(productId)).OptionGroups.Single();
        Assert.Equal(("Color", "Color"), (row.NameTr, row.NameEn));
        Assert.Equal(("Red", "Red"), (row.Values[0].LabelTr, row.Values[0].LabelEn));

        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");
        Assert.Contains("option-row__summary", html, StringComparison.Ordinal);
        Assert.Contains(">Var<", html, StringComparison.Ordinal);
        Assert.Contains("Müşteri seçmek zorunda", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Zorunlu<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Aktif", html, StringComparison.Ordinal);
        Assert.Matches("name=\"LabelEn\"[^>]*value=\"\"", html); // İngilizcesi Türkçesiyle aynıysa alan boş görünür
    }

    [Fact]
    public async Task Status_buttons_use_the_new_names_and_publish_is_enabled_when_nothing_is_missing()
    {
        var productId = await NewProductAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
            var details = (await service.GetAsync(productId))!.Details;
            details.DescriptionTr = details.DescriptionEn = "Açıklama";
            Assert.True((await service.UpdateDetailsAsync(productId, details)).Succeeded);
            Assert.True((await service.SetPricesAsync(productId, new ProductPricesInput { Version = (await service.GetAsync(productId))!.Version, Prices = [new PriceInput { Currency = Currency.USD, Amount = 20m }] })).Succeeded);
            await using var png = new MemoryStream(Convert.FromBase64String(PixelPngBase64));
            Assert.True((await service.AddImageAsync(productId, png, "p.png", (await service.GetAsync(productId))!.Version)).Succeeded);
        }

        var client = await LoggedInAsync();
        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");
        Assert.Matches("<button type=\"submit\" class=\"btn btn--primary btn--sm\">Satışa aç</button>", html);

        using var published = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/status/{productId}", new()
        {
            ["Version"] = (await GetViewAsync(productId)).Version,
            ["change"] = "Publish",
        });
        Assert.Equal(HttpStatusCode.Redirect, published.StatusCode);
        var live = await client.GetStringAsync($"/admin/products/edit/{productId}");
        Assert.Contains("Ürün satışa açıldı.", live, StringComparison.Ordinal);
        Assert.Contains("badge--sage\">Satışta</span>", live, StringComparison.Ordinal);
        Assert.Contains(">Gizle<", live, StringComparison.Ordinal);
        Assert.DoesNotContain("Satışa aç</button>", live, StringComparison.Ordinal);
    }

    [Fact]
    public void Problem_texts_are_described_in_plain_words()
    {
        Assert.Equal("Ürünün adını yazın.", Web.Areas.Admin.Controllers.ProductSections.Describe("Ürün adı iki dilde de girilmeli."));
        Assert.Contains("\"Var\"", Web.Areas.Admin.Controllers.ProductSections.Describe("Zorunlu \"Renk\" seçeneğinde en az bir aktif değer olmalı."), StringComparison.Ordinal);
        Assert.True(Web.Areas.Admin.Controllers.ProductionChoices.TryParse("3-7", out var min, out var max));
        Assert.Equal((3, 7), (min, max));
        Assert.False(Web.Areas.Admin.Controllers.ProductionChoices.TryParse("7-3", out _, out _));
        Assert.False(Web.Areas.Admin.Controllers.ProductionChoices.TryParse("abc", out _, out _));
    }

    // ---- Yardımcılar

    private sealed record QuickFile(string Name, string ContentType, byte[] Bytes);

    private static QuickFile Photo(string name) => new(name, "image/png", Convert.FromBase64String(PixelPngBase64));

    private static string Unique() => Guid.NewGuid().ToString("N")[..8];

    private static Task<HttpResponseMessage> QuickPostAsync(HttpClient client, int categoryId, string name, string? price, string? description, params QuickFile[] photos) =>
        WizardPostAsync(client, "hide", categoryId, name, price, description, photos);

    private static async Task<HttpResponseMessage> WizardPostAsync(HttpClient client, string intent, int categoryId, string name, string? price, string? description, params QuickFile[] photos)
    {
        using var content = new MultipartFormDataContent
        {
            { new StringContent(await Forms.GetAntiforgeryTokenAsync(client, "/admin/products/quick")), "__RequestVerificationToken" },
            { new StringContent(categoryId == 0 ? string.Empty : categoryId.ToString(CultureInfo.InvariantCulture)), "CategoryId" },
            { new StringContent(name), "Name" },
            { new StringContent(price ?? string.Empty), "PriceUsd" },
            { new StringContent(description ?? string.Empty), "Description" },
            { new StringContent(intent), "Intent" },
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

    // Giriş hız sınırı yüzünden oturum sınıflar arasında paylaşılır (NotificationProbe).
    private Task<HttpClient> LoggedInAsync() => NotificationProbe.AdminAsync(factory);

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string formPage, string action, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = await Forms.GetAntiforgeryTokenAsync(client, formPage);
        using var form = new FormUrlEncodedContent(fields);
        return await client.PostAsync(action, form);
    }
}
