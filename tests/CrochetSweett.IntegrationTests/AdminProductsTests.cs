using System.Net;
using System.Text;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>Ürün admin modülünün uçtan uca akışı (gerçek SQL Server, yerel görsel deposu).</summary>
public sealed class AdminProductsTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private const string PixelPngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    [Fact]
    public async Task Product_pages_require_login()
    {
        var client = factory.CreateBrowser();

        foreach (var url in new[] { "/admin/products", "/admin/products/create", "/admin/products/edit/1" })
        {
            using var response = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }
    }

    [Fact]
    public async Task Create_redirects_to_edit_and_edit_page_shows_the_product()
    {
        var categoryId = await NewCategoryAsync();
        var client = await LoggedInAsync();
        var token = Unique();

        using var created = await PostAsync(client, "/admin/products/create", "/admin/products/create", new()
        {
            ["CategoryId"] = categoryId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["NameTr"] = "Örgü Çanta " + token,
            ["NameEn"] = "Knit Bag " + token,
        });

        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var location = new Uri(new Uri("https://localhost"), created.Headers.Location!).PathAndQuery;
        Assert.StartsWith("/admin/products/edit/", location, StringComparison.OrdinalIgnoreCase);

        var html = await client.GetStringAsync(location);
        Assert.Contains("Örgü Çanta " + token, html, StringComparison.Ordinal);
        Assert.Contains("Taslak", html, StringComparison.Ordinal);

        // Bölüm sekmeleri ve kaydedilmemiş değişiklik izleyen yapışkan kaydet çubukları (bilgiler + fiyatlar).
        Assert.Contains("data-section-tabs", html, StringComparison.Ordinal);
        foreach (var id in new[] { "status", "details", "prices", "images", "options" })
        {
            Assert.Contains($"href=\"#{id}\"", html, StringComparison.Ordinal);
            Assert.Contains($"id=\"{id}\"", html, StringComparison.Ordinal);
        }

        Assert.Equal(2, html.Split("data-dirty-watch").Length - 1);
        Assert.Equal(2, html.Split("form-actions--sticky").Length - 1);

        var list = await client.GetStringAsync("/admin/products");
        Assert.Contains("Örgü Çanta " + token, list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prices_accept_turkish_and_english_decimal_formats()
    {
        var client = await LoggedInAsync();
        var productId = await NewProductAsync();
        var view = await GetViewAsync(productId);

        // İngilizce biçim: 12.50 $ → 500 ₺ (10'un katı), 11,25 € → 12 € (tam sayıya yukarı).
        using (var english = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/prices/{productId}", new()
        {
            ["Version"] = view.Version,
            ["Prices[0].Currency"] = "USD",
            ["Prices[0].Amount"] = "12.50",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, english.StatusCode);
        }

        var prices = (await GetViewAsync(productId)).Prices.ToDictionary(p => p.Currency, p => p.Amount);
        Assert.Equal(12.50m, prices[Currency.USD]);
        Assert.Equal(500m, prices[Currency.TRY]);
        Assert.Equal(12m, prices[Currency.EUR]);

        // Türkçe biçim (binlik nokta, ondalık virgül): 1.250,50 $ → 50.020 ₺, 1.125,45 € → 1.126 €.
        using var turkish = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/prices/{productId}", new()
        {
            ["Version"] = (await GetViewAsync(productId)).Version,
            ["Prices[0].Currency"] = "USD",
            ["Prices[0].Amount"] = "1.250,50",
        });

        Assert.Equal(HttpStatusCode.Redirect, turkish.StatusCode);
        prices = (await GetViewAsync(productId)).Prices.ToDictionary(p => p.Currency, p => p.Amount);
        Assert.Equal(1250.50m, prices[Currency.USD]);
        Assert.Equal(50020m, prices[Currency.TRY]);
        Assert.Equal(1126m, prices[Currency.EUR]);
    }

    [Fact]
    public async Task Image_upload_adds_a_valid_image_and_rejects_a_text_file()
    {
        var client = await LoggedInAsync();
        var productId = await NewProductAsync();

        using (var ok = await UploadAsync(client, productId, (await GetViewAsync(productId)).Version, "pixel.png", "image/png", Convert.FromBase64String(PixelPngBase64)))
        {
            Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        }

        Assert.Single((await GetViewAsync(productId)).Images);

        using var bad = await UploadAsync(client, productId, (await GetViewAsync(productId)).Version, "merhaba.txt", "text/plain", Encoding.UTF8.GetBytes("merhaba dünya"));
        var html = await bad.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
        Assert.Contains("Desteklenen biçimler", html, StringComparison.Ordinal);
        Assert.Single((await GetViewAsync(productId)).Images);
    }

    [Fact]
    public async Task Incomplete_product_cannot_be_published_but_complete_product_can()
    {
        var client = await LoggedInAsync();
        var productId = await NewProductAsync();

        using (var rejected = await StatusAsync(client, productId, "Publish"))
        {
            var html = await rejected.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            Assert.Contains("yayınlanamaz", html, StringComparison.Ordinal);
        }

        Assert.Equal(ProductStatus.Draft, (await GetViewAsync(productId)).Status);

        await CompleteProductAsync(productId);

        using var published = await StatusAsync(client, productId, "Publish");
        Assert.Equal(HttpStatusCode.Redirect, published.StatusCode);
        var view = await GetViewAsync(productId);
        Assert.Equal(ProductStatus.Published, view.Status);
        Assert.Empty(view.PublishProblems);
    }

    [Fact]
    public async Task Stale_version_is_reported_and_leaves_data_unchanged()
    {
        var client = await LoggedInAsync();
        var productId = await NewProductAsync();
        var stale = await GetViewAsync(productId);

        // Başka bir yerde değişiklik: sürüm ilerler.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
            var details = stale.Details;
            details.SortOrder = 7;
            Assert.True((await service.UpdateDetailsAsync(productId, details)).Succeeded);
        }

        using var response = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/details/{productId}", new()
        {
            ["Version"] = stale.Version,
            ["CategoryId"] = stale.Details.CategoryId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["NameTr"] = "Eski sürümden ad",
            ["NameEn"] = "Name from stale version",
            ["ProductionDaysMin"] = "1",
            ["ProductionDaysMax"] = "1",
            ["SortOrder"] = "0",
        });
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("başka bir yerde değiştirildi", html, StringComparison.Ordinal);
        var after = await GetViewAsync(productId);
        Assert.Equal(stale.Details.NameTr, after.Details.NameTr);
        Assert.Equal(7, after.Details.SortOrder);
    }

    [Fact]
    public async Task Published_product_option_value_takes_a_dollar_adjustment_and_ignores_try_and_eur_input()
    {
        var client = await LoggedInAsync();
        var productId = await NewProductAsync();
        await CompleteProductAsync(productId);

        int groupId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
            Assert.True((await service.ChangeStatusAsync(productId, ProductStatusChange.Publish, (await service.GetAsync(productId))!.Version)).Succeeded);
            Assert.True((await service.AddOptionGroupAsync(productId, new OptionGroupInput
            {
                NameTr = "Renk",
                NameEn = "Color",
                Version = (await service.GetAsync(productId))!.Version,
            })).Succeeded);
            groupId = (await service.GetAsync(productId))!.OptionGroups.Single().Id;
        }

        // Yalnızca TL gönderilirse yok sayılır: değer farksız eklenir, yayın kontrol listesi bozulmaz (kısmi para birimi oluşmaz).
        using (var tryOnly = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/addvalue/{productId}", new()
        {
            ["Version"] = (await GetViewAsync(productId)).Version,
            ["groupId"] = groupId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["LabelTr"] = "Mavi",
            ["LabelEn"] = "Blue",
            ["Adjustments[0].Currency"] = "TRY",
            ["Adjustments[0].Amount"] = "50",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, tryOnly.StatusCode);
        }

        // Dolar farkı: TL ve euro karşılıkları kurla eklenir, yayındaki ürün yayınlanabilir kalır.
        using var response = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/addvalue/{productId}", new()
        {
            ["Version"] = (await GetViewAsync(productId)).Version,
            ["groupId"] = groupId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["LabelTr"] = "Kırmızı",
            ["LabelEn"] = "Red",
            ["Adjustments[0].Currency"] = "USD",
            ["Adjustments[0].Amount"] = "2.50",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var view = await GetViewAsync(productId);
        Assert.Empty(view.PublishProblems);
        var values = view.OptionGroups.Single().Values;
        Assert.Equal(2, values.Count);

        var blue = values.Single(v => v.LabelEn == "Blue");
        Assert.DoesNotContain(blue.Adjustments, a => a.Amount is not null);

        var red = values.Single(v => v.LabelEn == "Red");
        Assert.Equal(2.50m, red.Adjustments.Single(a => a.Currency == Currency.USD).Amount);
        Assert.Equal(100m, red.Adjustments.Single(a => a.Currency == Currency.TRY).Amount); // 2,5 × 40
        Assert.Equal(3m, red.Adjustments.Single(a => a.Currency == Currency.EUR).Amount); // 2,25 → 3
    }

    [Fact]
    public async Task Moving_images_reorders_them_and_edges_are_no_ops()
    {
        var productId = await NewProductAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();

        for (var i = 0; i < 2; i++)
        {
            await using var png = new MemoryStream(Convert.FromBase64String(PixelPngBase64));
            Assert.True((await service.AddImageAsync(productId, png, "pixel.png", (await service.GetAsync(productId))!.Version)).Succeeded);
        }

        var before = (await service.GetAsync(productId))!;
        var first = before.Images[0].Id;
        var second = before.Images[1].Id;

        Assert.True((await service.MoveImageAsync(productId, first, MoveDirection.Up, before.Version)).Succeeded); // sınır: değişmez
        Assert.True((await service.MoveImageAsync(productId, first, MoveDirection.Down, before.Version)).Succeeded);

        var after = (await service.GetAsync(productId))!;
        Assert.Equal([second, first], after.Images.Select(i => i.Id));
    }

    [Fact]
    public async Task Slug_conflict_on_create_is_reported_on_the_name_field()
    {
        var categoryId = await NewCategoryAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        var token = Unique();

        Assert.True((await service.CreateDraftAsync(new ProductCreateInput { CategoryId = categoryId, NameTr = "Aynı " + token, NameEn = "Same " + token })).Succeeded);
        var duplicate = await service.CreateDraftAsync(new ProductCreateInput { CategoryId = categoryId, NameTr = "Başka " + token, NameEn = "Same " + token });

        Assert.False(duplicate.Succeeded);
        Assert.True(duplicate.Errors.ContainsKey(nameof(ProductCreateInput.NameEn)));

        var unknownCategory = await service.CreateDraftAsync(new ProductCreateInput { CategoryId = 999_999, NameTr = "X", NameEn = "X" });
        Assert.True(unknownCategory.Errors.ContainsKey(nameof(ProductCreateInput.CategoryId)));
        Assert.True((await service.UpdateDetailsAsync(999_999, new ProductDetailsInput())).IsNotFound);
    }

    [Fact]
    public async Task Failed_save_does_not_leak_unsaved_changes_into_the_redrawn_page()
    {
        var productId = await NewProductAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();

        // İlk dolar satırı geçerli (bellekte uygulanır), ikincisi geçersiz (eski fiyat yeni fiyattan küçük): hiçbiri kaydedilmez.
        var result = await service.SetPricesAsync(productId, new ProductPricesInput
        {
            Version = (await service.GetAsync(productId))!.Version,
            Prices =
            [
                new PriceInput { Currency = Currency.USD, Amount = 60m },
                new PriceInput { Currency = Currency.USD, Amount = 55m, CompareAtAmount = 10m },
            ],
        });
        Assert.False(result.Succeeded);

        // Aynı istek kapsamında sayfa yeniden çizilir: USD kaydedilmiş gibi görünmemeli.
        var view = (await service.GetAsync(productId))!;
        Assert.Null(view.Prices.Single(p => p.Currency == Currency.USD).Amount);
    }

    [Fact]
    public async Task Draft_preview_renders_storefront_view_for_admin_only()
    {
        var productId = await NewProductAsync(); // taslak, fiyatsız, görselsiz
        var view = await GetViewAsync(productId);

        using (var anonymous = await factory.CreateBrowser().GetAsync($"/admin/products/preview/{productId}"))
        {
            Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        }

        var client = await LoggedInAsync();
        using var tr = await client.GetAsync($"/admin/products/preview/{productId}");
        var trHtml = await tr.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, tr.StatusCode);
        Assert.True(tr.Headers.CacheControl?.NoStore);
        Assert.Contains("class=\"preview-bar\"", trHtml, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", trHtml, StringComparison.Ordinal);
        Assert.Contains(view.Details.NameTr, System.Net.WebUtility.HtmlDecode(trHtml), StringComparison.Ordinal);
        Assert.DoesNotContain("/price\"", trHtml, StringComparison.Ordinal); // canlı fiyat isteği yok (başlıktaki arama hx-get'i hariç)
        Assert.DoesNotContain("hx-post", trHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("application/ld+json", trHtml, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", trHtml, StringComparison.Ordinal);

        var enHtml = await client.GetStringAsync($"/admin/products/preview/{productId}?lang=en");
        Assert.Contains("<html lang=\"en\"", enHtml, StringComparison.Ordinal);
        Assert.Contains(view.Details.NameEn, System.Net.WebUtility.HtmlDecode(enHtml), StringComparison.Ordinal);

        using var missing = await client.GetAsync("/admin/products/preview/999999");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        // Fiyatı ve görseli olan taslak: fiyat parçası admin bölgesinden çizilirken de bulunmalı.
        await CompleteProductAsync(productId);
        using var priced = await client.GetAsync($"/admin/products/preview/{productId}");
        Assert.Equal(HttpStatusCode.OK, priced.StatusCode);
        Assert.Contains("₺2.400", System.Net.WebUtility.HtmlDecode(await priced.Content.ReadAsStringAsync()), StringComparison.Ordinal);

        var pricedEn = System.Net.WebUtility.HtmlDecode(await client.GetStringAsync($"/admin/products/preview/{productId}?lang=en"));
        Assert.Contains("$60", pricedEn, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_pages_have_no_inline_styles()
    {
        // CSP style-src 'self': style="" engellenir. asp-validation-summary="All" hata yokken bunu basıyordu.
        var productId = await NewProductAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
            var version = (await service.GetAsync(productId))!.Version;
            Assert.True((await service.AddOptionGroupAsync(productId, new OptionGroupInput { NameTr = "Renk", NameEn = "Color", Display = OptionDisplay.Swatch, Version = version })).Succeeded);
        }

        var client = await LoggedInAsync();
        foreach (var page in new[] { "/admin", "/admin/products", "/admin/products/create", $"/admin/products/edit/{productId}", "/admin/categories", "/admin/categories/create", "/admin/security" })
        {
            var html = await client.GetStringAsync(page);
            Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Duplicate_copies_fields_prices_and_options_as_an_imageless_draft()
    {
        var productId = await NewProductAsync();
        await CompleteProductAsync(productId); // açıklama + 3 fiyat + 1 görsel

        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();

        var details = (await service.GetAsync(productId))!.Details;
        details.SizeInfoTr = "35 cm";
        details.SizeInfoEn = "35 cm wide";
        details.CareNotesTr = "Elde yıkayın";
        details.CareNotesEn = "Hand wash";
        details.ProductionDaysMin = 3;
        details.ProductionDaysMax = 7;
        details.IsFeatured = true;
        Assert.True((await service.UpdateDetailsAsync(productId, details)).Succeeded);

        Assert.True((await service.AddOptionGroupAsync(productId, new OptionGroupInput { NameTr = "Renk", NameEn = "Color", Display = OptionDisplay.Swatch, Version = (await service.GetAsync(productId))!.Version })).Succeeded);
        var groupId = (await service.GetAsync(productId))!.OptionGroups.Single().Id;
        Assert.True((await service.AddOptionValueAsync(productId, groupId, new OptionValueInput
        {
            LabelTr = "Kırmızı",
            LabelEn = "Red",
            SwatchHex = "#FF0000",
            Version = (await service.GetAsync(productId))!.Version,
            Adjustments =
            [
                new AdjustmentInput { Currency = Currency.USD, Amount = 2m },
            ],
        })).Succeeded);
        Assert.True((await service.ChangeStatusAsync(productId, ProductStatusChange.Publish, (await service.GetAsync(productId))!.Version)).Succeeded);

        var result = await service.DuplicateAsync(productId);
        Assert.True(result.Succeeded);
        var copyId = result.Id!.Value;
        Assert.NotEqual(productId, copyId);

        var source = (await service.GetAsync(productId))!;
        var copy = (await service.GetAsync(copyId))!;

        Assert.Equal(ProductStatus.Draft, copy.Status);
        Assert.Empty(copy.Images);
        Assert.False(copy.Details.IsFeatured);
        Assert.Equal(source.Details.NameTr + " (kopya)", copy.Details.NameTr);
        Assert.Equal(source.Details.NameEn + " (copy)", copy.Details.NameEn);
        Assert.Equal(source.Details.SlugTr + "-kopya", copy.Details.SlugTr);
        Assert.Equal(source.Details.SlugEn + "-copy", copy.Details.SlugEn);
        Assert.Equal(source.Details.CategoryId, copy.Details.CategoryId);
        Assert.Equal("Elde örülmüş.", copy.Details.DescriptionTr);
        Assert.Equal("Hand crocheted.", copy.Details.DescriptionEn);
        Assert.Equal("35 cm", copy.Details.SizeInfoTr);
        Assert.Equal("35 cm wide", copy.Details.SizeInfoEn);
        Assert.Equal("Elde yıkayın", copy.Details.CareNotesTr);
        Assert.Equal(3, copy.Details.ProductionDaysMin);
        Assert.Equal(7, copy.Details.ProductionDaysMax);
        Assert.Equal(source.Prices.Select(p => (p.Currency, p.Amount)), copy.Prices.Select(p => (p.Currency, p.Amount)));

        var group = copy.OptionGroups.Single();
        Assert.Equal("Renk", group.NameTr);
        Assert.Equal(OptionDisplay.Swatch, group.Display);
        var value = group.Values.Single();
        Assert.Equal("Kırmızı", value.LabelTr);
        Assert.Equal("#FF0000", value.SwatchHex);
        Assert.Equal(3, value.Adjustments.Count);
        Assert.Equal(80m, value.Adjustments.Single(a => a.Currency == Currency.TRY).Amount); // 2 $ × 40
        Assert.Equal(2m, value.Adjustments.Single(a => a.Currency == Currency.EUR).Amount); // 1,8 → 2

        // Kaynak etkilenmez.
        Assert.Equal(ProductStatus.Published, source.Status);
        Assert.Single(source.Images);

        // Aynı kaynaktan ikinci kopya: adres çakışmaz, sonek -2 olur.
        var second = await service.DuplicateAsync(productId);
        Assert.True(second.Succeeded);
        var secondView = (await service.GetAsync(second.Id!.Value))!;
        Assert.Equal(source.Details.SlugTr + "-kopya-2", secondView.Details.SlugTr);
        Assert.Equal(source.Details.SlugEn + "-copy-2", secondView.Details.SlugEn);

        Assert.True((await service.DuplicateAsync(999_999)).IsNotFound);
    }

    [Fact]
    public async Task Duplicate_truncates_long_names_and_slugs_to_their_limits()
    {
        var categoryId = await NewCategoryAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        var token = Unique();
        var longName = new string('a', 150) + token;

        var created = await service.CreateDraftAsync(new ProductCreateInput { CategoryId = categoryId, NameTr = longName, NameEn = longName + "x" });
        Assert.True(created.Succeeded);

        var copy = (await service.GetAsync((await service.DuplicateAsync(created.Id!.Value)).Id!.Value))!;

        Assert.Equal(160, copy.Details.NameTr.Length);
        Assert.EndsWith(" (kopya)", copy.Details.NameTr, StringComparison.Ordinal);
        Assert.EndsWith(" (copy)", copy.Details.NameEn, StringComparison.Ordinal);
        Assert.True(copy.Details.SlugTr!.Length <= Slug.MaxLength);
        Assert.EndsWith("-kopya", copy.Details.SlugTr, StringComparison.Ordinal);
        Assert.True(Slug.IsValid(copy.Details.SlugEn!));
    }

    [Fact]
    public async Task Duplicate_endpoint_redirects_to_the_new_draft_and_returns_404_for_unknown_product()
    {
        var client = await LoggedInAsync();
        var productId = await NewProductAsync();

        using var response = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/duplicate/{productId}", []);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = new Uri(new Uri("https://localhost"), response.Headers.Location!).PathAndQuery;
        Assert.StartsWith("/admin/products/edit/", location, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"/edit/{productId}", location + "/", StringComparison.OrdinalIgnoreCase);

        var html = await client.GetStringAsync(location);
        Assert.Contains("Kopya oluşturuldu", html, StringComparison.Ordinal);
        Assert.Contains("(kopya)", html, StringComparison.Ordinal);

        using var missing = await PostAsync(client, $"/admin/products/edit/{productId}", "/admin/products/duplicate/999999", []);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Search_matches_turkish_name_english_name_and_slug_case_insensitively()
    {
        var categoryId = await NewCategoryAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        var token = Unique();

        var target = await service.CreateDraftAsync(new ProductCreateInput { CategoryId = categoryId, NameTr = "Amigurumi " + token, NameEn = "Plushie " + token });
        var other = await service.CreateDraftAsync(new ProductCreateInput { CategoryId = categoryId, NameTr = "Başka " + Unique(), NameEn = "Other " + Unique() });
        Assert.True(target.Succeeded && other.Succeeded);

        // TR adı (büyük/küçük harf duyarsız), EN adı ve adres.
        foreach (var query in new[] { "AMIGURUMI " + token.ToUpperInvariant(), "plushie " + token, "amigurumi-" + token })
        {
            var items = await service.ListAsync(new ProductListFilter(Query: query));
            Assert.Equal(target.Id, Assert.Single(items).Id);
        }

        // Kenar boşlukları kırpılır.
        Assert.Single(await service.ListAsync(new ProductListFilter(Query: "  plushie " + token + "  ")));

        // Eşleşme yok.
        Assert.Empty(await service.ListAsync(new ProductListFilter(Query: "yok-" + token)));
    }

    [Fact]
    public async Task Blank_search_applies_no_filter_and_index_page_keeps_the_query()
    {
        var categoryId = await NewCategoryAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        var token = Unique();
        Assert.True((await service.CreateDraftAsync(new ProductCreateInput { CategoryId = categoryId, NameTr = "Çanta " + token, NameEn = "Bag " + token })).Succeeded);

        // Filtre yok = kategorideki tüm ürünler. Kategoriyle sınırlanır: paralel çalışan testler başka ürünler ekleyebilir.
        var all = await service.ListAsync(new ProductListFilter(CategoryId: categoryId));
        Assert.Single(all);
        Assert.Single(await service.ListAsync(new ProductListFilter(CategoryId: categoryId, Query: null)));
        Assert.Single(await service.ListAsync(new ProductListFilter(CategoryId: categoryId, Query: "")));
        Assert.Single(await service.ListAsync(new ProductListFilter(CategoryId: categoryId, Query: "   ")));

        var client = await LoggedInAsync();
        var html = await client.GetStringAsync("/admin/products?query=bag+" + token);
        Assert.Contains("type=\"search\"", html, StringComparison.Ordinal);
        Assert.Contains("value=\"bag " + token + "\"", html, StringComparison.Ordinal);
        Assert.Contains("Çanta " + token, WebUtility.HtmlDecode(html), StringComparison.Ordinal);

        var none = await client.GetStringAsync("/admin/products?query=yok-" + token);
        Assert.Contains("Aramanızla eşleşen ürün yok.", WebUtility.HtmlDecode(none), StringComparison.Ordinal);
    }

    // ---- Yardımcılar

    private static string Unique() => Guid.NewGuid().ToString("N")[..8];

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

    /// <summary>Servis üzerinden açıklama, üç para biriminde fiyat ve bir görsel ekler (yayınlanabilir hale getirir).</summary>
    private async Task CompleteProductAsync(int productId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();

        var view = (await service.GetAsync(productId))!;
        var details = view.Details;
        details.DescriptionTr = "Elde örülmüş.";
        details.DescriptionEn = "Hand crocheted.";
        Assert.True((await service.UpdateDetailsAsync(productId, details)).Succeeded);

        view = (await service.GetAsync(productId))!;
        var prices = new ProductPricesInput
        {
            Version = view.Version,
            Prices =
            [
                new PriceInput { Currency = Currency.USD, Amount = 60m }, // TL ve euro kurla hesaplanır: 2.400 ₺, 54 €
            ],
        };
        Assert.True((await service.SetPricesAsync(productId, prices)).Succeeded);

        await using var png = new MemoryStream(Convert.FromBase64String(PixelPngBase64));
        Assert.True((await service.AddImageAsync(productId, png, "pixel.png", (await service.GetAsync(productId))!.Version)).Succeeded);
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

    private async Task<HttpResponseMessage> StatusAsync(HttpClient client, int productId, string change) =>
        await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/status/{productId}", new()
        {
            ["Version"] = (await GetViewAsync(productId)).Version,
            ["change"] = change,
        });

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, int productId, string version, string fileName, string contentType, byte[] bytes)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(await Forms.GetAntiforgeryTokenAsync(client, $"/admin/products/edit/{productId}")), "__RequestVerificationToken");
        content.Add(new StringContent(version), "Version");
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        content.Add(file, "image", fileName);
        return await client.PostAsync($"/admin/products/uploadimage/{productId}", content);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string formPage, string action, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = await Forms.GetAntiforgeryTokenAsync(client, formPage);
        using var form = new FormUrlEncodedContent(fields);
        return await client.PostAsync(action, form);
    }
}
