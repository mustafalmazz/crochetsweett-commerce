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

        var list = await client.GetStringAsync("/admin/products");
        Assert.Contains("Örgü Çanta " + token, list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prices_accept_turkish_and_english_decimal_formats()
    {
        var client = await LoggedInAsync();
        var productId = await NewProductAsync();
        var view = await GetViewAsync(productId);

        using var response = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/prices/{productId}", new()
        {
            ["Version"] = view.Version,
            ["Prices[0].Currency"] = "TRY",
            ["Prices[0].Amount"] = "2000",
            ["Prices[1].Currency"] = "USD",
            ["Prices[1].Amount"] = "12.50",
            ["Prices[2].Currency"] = "EUR",
            ["Prices[2].Amount"] = "1.250,50",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var prices = (await GetViewAsync(productId)).Prices.ToDictionary(p => p.Currency, p => p.Amount);
        Assert.Equal(12.50m, prices[Currency.USD]);
        Assert.Equal(1250.50m, prices[Currency.EUR]);
        Assert.Equal(2000m, prices[Currency.TRY]);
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
    public async Task Published_product_rejects_option_value_with_adjustment_in_a_single_currency()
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

        using var response = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/addvalue/{productId}", new()
        {
            ["Version"] = (await GetViewAsync(productId)).Version,
            ["groupId"] = groupId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["LabelTr"] = "Kırmızı",
            ["LabelEn"] = "Red",
            ["Adjustments[0].Currency"] = "TRY",
            ["Adjustments[0].Amount"] = "50",
            ["Adjustments[1].Currency"] = "USD",
            ["Adjustments[1].Amount"] = "",
            ["Adjustments[2].Currency"] = "EUR",
            ["Adjustments[2].Amount"] = "",
        });
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("tüm para birimlerinde", html, StringComparison.Ordinal);
        Assert.Empty((await GetViewAsync(productId)).OptionGroups.Single().Values);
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

        // USD geçerli, EUR geçersiz (eski fiyat yeni fiyattan küçük): hiçbiri kaydedilmez.
        var result = await service.SetPricesAsync(productId, new ProductPricesInput
        {
            Version = (await service.GetAsync(productId))!.Version,
            Prices =
            [
                new PriceInput { Currency = Currency.USD, Amount = 60m },
                new PriceInput { Currency = Currency.EUR, Amount = 55m, CompareAtAmount = 10m },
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
        Assert.DoesNotContain("hx-get", trHtml, StringComparison.Ordinal);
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
        Assert.Contains("₺2.000", System.Net.WebUtility.HtmlDecode(await priced.Content.ReadAsStringAsync()), StringComparison.Ordinal);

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
                new PriceInput { Currency = Currency.TRY, Amount = 2000m },
                new PriceInput { Currency = Currency.USD, Amount = 60m },
                new PriceInput { Currency = Currency.EUR, Amount = 55m },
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
