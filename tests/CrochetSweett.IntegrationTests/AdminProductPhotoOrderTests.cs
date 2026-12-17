using System.Globalization;
using System.Net;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>Ürün fotoğraflarını yeniden sıralama (servis + admin uç noktası), en fazla 5 fotoğraf ve düzenleme sayfası işaretlemesi.</summary>
public sealed class AdminProductPhotoOrderTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private const string ListChangedText = "Fotoğraf listesi değişmiş";

    // ---- Servis

    [Fact]
    public async Task Reorder_applies_the_new_order_and_the_first_image_becomes_the_cover()
    {
        var productId = await NewProductAsync(3);
        var before = await GetViewAsync(productId);
        var ids = before.Images.Select(i => i.Id).ToList();
        var wanted = new List<int> { ids[2], ids[0], ids[1] };

        var result = await ReorderAsync(productId, wanted, before.Version);

        Assert.True(result.Succeeded);
        var after = await GetViewAsync(productId);
        Assert.Equal(wanted, after.Images.Select(i => i.Id).ToList());
        Assert.Equal(ids[2], after.Images[0].Id);
    }

    [Fact]
    public async Task Reorder_with_a_missing_extra_or_foreign_id_fails_and_keeps_the_order()
    {
        var productId = await NewProductAsync(3);
        var otherProductId = await NewProductAsync(1);
        var before = await GetViewAsync(productId);
        var ids = before.Images.Select(i => i.Id).ToList();
        var foreign = (await GetViewAsync(otherProductId)).Images[0].Id;

        var attempts = new List<List<int>>
        {
            new() { ids[1], ids[0] },                  // eksik
            new() { ids[2], ids[1], ids[0], ids[0] },  // fazla
            new() { ids[0], ids[1], foreign },         // başka ürünün görseli
            new() { ids[0], ids[0], ids[1] },          // yinelenen
            new(),                                     // boş
        };

        foreach (var attempt in attempts)
        {
            var result = await ReorderAsync(productId, attempt, before.Version);

            Assert.False(result.Succeeded);
            Assert.Contains(ListChangedText, string.Join(" ", result.Errors.Values), StringComparison.Ordinal);
        }

        Assert.Equal(ids, (await GetViewAsync(productId)).Images.Select(i => i.Id).ToList());
    }

    [Fact]
    public async Task Reorder_with_a_stale_version_returns_a_conflict_and_changes_nothing()
    {
        var productId = await NewProductAsync(2);
        var before = await GetViewAsync(productId);
        var ids = before.Images.Select(i => i.Id).ToList();

        // Başka bir yerde ürün değişti: eldeki sürüm eskidi.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
            var details = (await service.GetAsync(productId))!.Details;
            details.DescriptionTr = "Değişti " + Guid.NewGuid().ToString("N")[..6];
            Assert.True((await service.UpdateDetailsAsync(productId, details)).Succeeded);
        }

        var result = await ReorderAsync(productId, [ids[1], ids[0]], before.Version);

        Assert.False(result.Succeeded);
        Assert.True(result.IsConcurrencyConflict);
        Assert.Equal(ids, (await GetViewAsync(productId)).Images.Select(i => i.Id).ToList());
    }

    [Fact]
    public async Task Reorder_with_the_same_order_succeeds_without_changing_anything()
    {
        var productId = await NewProductAsync(2);
        var before = await GetViewAsync(productId);
        var ids = before.Images.Select(i => i.Id).ToList();

        var result = await ReorderAsync(productId, ids, before.Version);

        Assert.True(result.Succeeded);
        var after = await GetViewAsync(productId);
        Assert.Equal(ids, after.Images.Select(i => i.Id).ToList());
        Assert.Equal(before.Version, after.Version);
    }

    [Fact]
    public async Task Reorder_of_an_unknown_product_is_not_found()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IProductAdminService>().ReorderImagesAsync(int.MaxValue, [1], "x");

        Assert.True(result.IsNotFound);
    }

    // ---- Admin uç noktası

    [Fact]
    public async Task Reorder_endpoint_requires_login()
    {
        var productId = await NewProductAsync(2);
        var before = await GetViewAsync(productId);
        var client = factory.CreateBrowser();

        using var form = new FormUrlEncodedContent(new List<KeyValuePair<string, string>>
        {
            new("Version", before.Version),
            new("order", before.Images[1].Id.ToString(CultureInfo.InvariantCulture)),
            new("order", before.Images[0].Id.ToString(CultureInfo.InvariantCulture)),
        });
        using var response = await client.PostAsync($"/admin/Products/ReorderImages/{productId}", form);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("login", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before.Images.Select(i => i.Id), (await GetViewAsync(productId)).Images.Select(i => i.Id));
    }

    [Fact]
    public async Task Reorder_endpoint_rejects_a_post_without_the_antiforgery_token()
    {
        var productId = await NewProductAsync(2);
        var before = await GetViewAsync(productId);
        var client = await NotificationProbe.AdminAsync(factory);

        using var form = new FormUrlEncodedContent(new List<KeyValuePair<string, string>>
        {
            new("Version", before.Version),
            new("order", before.Images[1].Id.ToString(CultureInfo.InvariantCulture)),
            new("order", before.Images[0].Id.ToString(CultureInfo.InvariantCulture)),
        });
        using var response = await client.PostAsync($"/admin/Products/ReorderImages/{productId}", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(before.Images.Select(i => i.Id), (await GetViewAsync(productId)).Images.Select(i => i.Id));
    }

    [Fact]
    public async Task Reorder_endpoint_saves_the_order_redirects_to_the_images_section_and_flashes()
    {
        var productId = await NewProductAsync(3);
        var before = await GetViewAsync(productId);
        var ids = before.Images.Select(i => i.Id).ToList();
        var client = await NotificationProbe.AdminAsync(factory);

        using var response = await PostOrderAsync(client, productId, before.Version, [ids[1], ids[2], ids[0]], message: null);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith($"/admin/Products/Edit/{productId}", response.Headers.Location!.OriginalString, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("#images", response.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal([ids[1], ids[2], ids[0]], (await GetViewAsync(productId)).Images.Select(i => i.Id).ToList());

        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");
        Assert.Contains("Fotoğraf sırası kaydedildi.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Kapak fotoğrafı değişti.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reorder_endpoint_with_message_cover_flashes_the_cover_message()
    {
        var productId = await NewProductAsync(2);
        var before = await GetViewAsync(productId);
        var ids = before.Images.Select(i => i.Id).ToList();
        var client = await NotificationProbe.AdminAsync(factory);

        using var response = await PostOrderAsync(client, productId, before.Version, [ids[1], ids[0]], message: "cover");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.EndsWith("#images", response.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal(ids[1], (await GetViewAsync(productId)).Images[0].Id);

        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");
        Assert.Contains("Kapak fotoğrafı değişti.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reorder_endpoint_with_a_changed_photo_list_shows_the_error_and_keeps_the_order()
    {
        var productId = await NewProductAsync(2);
        var before = await GetViewAsync(productId);
        var ids = before.Images.Select(i => i.Id).ToList();
        var client = await NotificationProbe.AdminAsync(factory);

        using var response = await PostOrderAsync(client, productId, before.Version, [ids[1]], message: null);
        var html = System.Net.WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(ListChangedText, html, StringComparison.Ordinal);
        Assert.Equal(ids, (await GetViewAsync(productId)).Images.Select(i => i.Id).ToList());
    }

    [Fact]
    public async Task Reorder_endpoint_for_an_unknown_product_is_not_found()
    {
        var client = await NotificationProbe.AdminAsync(factory);

        using var response = await PostOrderAsync(client, int.MaxValue, "x", [1], message: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---- Düzenleme sayfası işaretlemesi

    [Fact]
    public async Task Edit_page_with_two_images_has_sort_markup_a_cover_badge_and_one_make_cover_button()
    {
        var productId = await NewProductAsync(2);
        var client = await NotificationProbe.AdminAsync(factory);

        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");

        Assert.Contains("data-image-sort-form", html, StringComparison.Ordinal);
        Assert.Contains("data-image-sort", html, StringComparison.Ordinal);
        Assert.Contains("data-drag-handle", html, StringComparison.Ordinal);
        Assert.Equal(1, Count(html, ">Kapak yap</button>"));
        Assert.Equal(1, Count(html, ">Kapak</span>"));
        Assert.Contains($"/admin/Products/ReorderImages/{productId}", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("name=\"message\" value=\"cover\"", html, StringComparison.Ordinal);
        Assert.Contains("data-max-photos=\"3\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_page_with_one_image_has_no_drag_handle_or_make_cover_button()
    {
        var productId = await NewProductAsync(1);
        var client = await NotificationProbe.AdminAsync(factory);

        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");

        Assert.DoesNotContain("data-drag-handle", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Kapak yap</button>", html, StringComparison.Ordinal);
        Assert.Equal(1, Count(html, ">Kapak</span>"));
        Assert.Contains("data-max-photos=\"4\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_page_with_five_images_has_no_upload_form_and_quick_page_allows_five_photos()
    {
        var productId = await NewProductAsync(5);
        var client = await NotificationProbe.AdminAsync(factory);

        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");
        var quick = await client.GetStringAsync("/admin/products/quick");

        Assert.Equal(4, Count(html, ">Kapak yap</button>"));
        Assert.DoesNotContain("name=\"photos\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"/admin/Products/UploadImages/{productId}", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data-photo-input", html, StringComparison.Ordinal);
        Assert.Contains("data-max-photos=\"5\"", quick, StringComparison.Ordinal);
    }

    // ---- Vitrin kartı

    [Fact]
    public async Task Card_second_photo_is_a_picture_that_a_phone_does_not_download()
    {
        var u = "q" + Guid.NewGuid().ToString("N")[..8];
        var category = await CatalogSeed.CategoryAsync(factory, "Pics " + u, "Resimler " + u);
        var two = await CatalogSeed.ProductAsync(factory, category, $"Two {u}", $"İki {u}", secondImage: true);
        var one = await CatalogSeed.ProductAsync(factory, category, $"One {u}", $"Bir {u}");
        var client = factory.CreateBrowser();

        var html = await ShopClient.GetHtmlAsync(client, $"/en/search?q={u}");

        var cards = html.Split("<a class=\"product-card\"", StringSplitOptions.RemoveEmptyEntries).Where(c => c.Contains("href=\"/en/p/", StringComparison.Ordinal)).ToList();
        var twoCard = Assert.Single(cards, c => c.Contains($"/en/p/{two.SlugEn}\"", StringComparison.Ordinal));
        var oneCard = Assert.Single(cards, c => c.Contains($"/en/p/{one.SlugEn}\"", StringComparison.Ordinal));
        Assert.Contains("<picture class=\"product-card__alt-pic\">", twoCard, StringComparison.Ordinal);
        Assert.Contains("<source media=\"(hover: hover) and (pointer: fine)\"", twoCard, StringComparison.Ordinal);
        Assert.Contains("class=\"product-card__alt\" src=\"data:image/gif", twoCard, StringComparison.Ordinal);
        Assert.DoesNotContain("<picture", oneCard, StringComparison.Ordinal);
        Assert.DoesNotContain("product-card__alt", oneCard, StringComparison.Ordinal);
    }

    // ---- Yardımcılar

    private static int Count(string text, string part) => text.Split(part, StringSplitOptions.None).Length - 1;

    private static async Task<HttpResponseMessage> PostOrderAsync(HttpClient client, int productId, string version, IReadOnlyList<int> order, string? message)
    {
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/products/quick");
        var fields = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", token),
            new("Version", version),
        };
        if (message is not null)
        {
            fields.Add(new("message", message));
        }

        fields.AddRange(order.Select(id => new KeyValuePair<string, string>("order", id.ToString(CultureInfo.InvariantCulture))));
        using var form = new FormUrlEncodedContent(fields);
        return await client.PostAsync($"/admin/Products/ReorderImages/{productId}", form);
    }

    private async Task<Application.Common.OperationResult> ReorderAsync(int productId, IReadOnlyList<int> order, string version)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IProductAdminService>().ReorderImagesAsync(productId, order, version);
    }

    private async Task<ProductEditView> GetViewAsync(int productId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IProductAdminService>().GetAsync(productId))!;
    }

    /// <summary>Cloudinary'ye gitmeden, görselleri doğrudan domain üzerinden ekleyerek ürün oluşturur.</summary>
    private async Task<int> NewProductAsync(int imageCount)
    {
        var u = Guid.NewGuid().ToString("N")[..8];
        var categoryId = await CatalogSeed.CategoryAsync(factory, "Order " + u, "Sıra " + u);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = Product.CreateDraft(categoryId, new LocalizedText("Sort " + u, "Sırala " + u));
        for (var i = 0; i < imageCount; i++)
        {
            product.AddImage($"products/{u}-{i}", 1200, 1500);
        }

        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }
}
