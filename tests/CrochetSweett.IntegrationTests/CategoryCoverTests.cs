using System.Globalization;
using System.Net;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// Ana sayfa kategori kartları ve menü: boş kategori listelenmez, kapak fotoğrafı seçilen / ilk üründen gelir, panelde kapak seçimi.
/// Her test kendi kategori ve ürünlerini benzersiz adresle açar; sınıf veritabanını paylaşsa da birbirini etkilemez.
/// </summary>
public sealed class CategoryCoverTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private sealed record Seeded(int CategoryId, string SlugEn, string SlugTr, string Key);

    private sealed record Prod(int Id, string PublicId);

    private async Task<Seeded> CategoryAsync(bool visible = true)
    {
        var key = Guid.NewGuid().ToString("N")[..8];
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var category = Category.Create(
            new LocalizedText("Cover EN " + key, "Kapak TR " + key),
            new LocalizedText("cover-en-" + key, "kapak-tr-" + key),
            0,
            visible);
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return new Seeded(category.Id, "cover-en-" + key, "kapak-tr-" + key, key);
    }

    private async Task<Prod> ProductAsync(
        Seeded category,
        string name,
        int sortOrder = 0,
        ProductStatus status = ProductStatus.Published,
        bool withPhoto = true)
    {
        var publicId = "local/" + Guid.NewGuid().ToString("N") + ".png";
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var product = Product.CreateDraft(category.CategoryId, new LocalizedText(name + " EN " + category.Key, name + " TR " + category.Key));
        product.UpdateDetails(category.CategoryId, product.Name, product.Slug, new LocalizedText("Nice.", "Güzel."), LocalizedText.Empty, 3, 5, false, sortOrder);
        product.SetPrice(Currency.USD, 40m);
        product.SetPrice(Currency.EUR, 36m);
        product.SetPrice(Currency.TRY, 1400m);
        if (withPhoto)
        {
            product.AddImage(publicId, 1200, 1500);
        }

        if (withPhoto)
        {
            product.Publish();
        }

        db.Products.Add(product);
        await db.SaveChangesAsync();

        if (!withPhoto && status == ProductStatus.Published)
        {
            // Fotoğrafsız ürün domain'de yayınlanamaz; durumu doğrudan yazarak "satışta ama fotoğrafsız" durumu kurulur.
            await db.Products.Where(p => p.Id == product.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, ProductStatus.Published));
        }
        else if (withPhoto && status == ProductStatus.Draft)
        {
            product.Unpublish();
            await db.SaveChangesAsync();
        }
        else if (withPhoto && status == ProductStatus.Archived)
        {
            product.Archive();
            await db.SaveChangesAsync();
        }

        return new Prod(product.Id, publicId);
    }

    private async Task SetStatusAsync(int productId, ProductStatus status)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Products
            .Where(p => p.Id == productId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, status));
    }

    private async Task SetCoverAsync(int categoryId, int? productId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var category = await db.Categories.SingleAsync(c => c.Id == categoryId);
        category.SetCoverProduct(productId);
        await db.SaveChangesAsync();
    }

    private async Task<CategoryTile?> TileAsync(Seeded category, string culture = "en")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tiles = await scope.ServiceProvider.GetRequiredService<ICategoryCatalog>().ListWithProductsAsync(culture);
        return tiles.FirstOrDefault(t => t.Id == category.CategoryId);
    }

    private async Task<string> CoverUrlAsync(Seeded category) => (await TileAsync(category))?.CoverUrl ?? "";

    private static string FileOf(Prod product) => product.PublicId["local/".Length..];

    /// <summary>Ana sayfadaki kartın HTML'i (bağlantıdan kapanış etiketine kadar); yoksa null.</summary>
    private static string? CardOf(string html, string path)
    {
        var strip = html.IndexOf("class=\"cat-strip", StringComparison.Ordinal);
        if (strip < 0)
        {
            return null;
        }

        var at = html.IndexOf($"href=\"{path}\"", strip, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var end = html.IndexOf("</a>", at, StringComparison.Ordinal);
        return html[at..end];
    }

    private static string MainNavOf(string html)
    {
        var start = html.IndexOf("<nav class=\"main-nav\"", StringComparison.Ordinal);
        Assert.True(start >= 0, "main-nav bulunamadı");
        return html[start..html.IndexOf("</nav>", start, StringComparison.Ordinal)];
    }

    [Fact]
    public async Task Domain_lists_only_visible_categories_with_published_products()
    {
        var withProduct = await CategoryAsync();
        await ProductAsync(withProduct, "Live");
        var empty = await CategoryAsync();
        var hidden = await CategoryAsync(visible: false);
        await ProductAsync(hidden, "Hidden shelf item");
        var onlyDraft = await CategoryAsync();
        await ProductAsync(onlyDraft, "Draft", status: ProductStatus.Draft);
        var onlyArchived = await CategoryAsync();
        await ProductAsync(onlyArchived, "Archived", status: ProductStatus.Archived);

        Assert.NotNull(await TileAsync(withProduct));
        Assert.Null(await TileAsync(empty));
        Assert.Null(await TileAsync(hidden));
        Assert.Null(await TileAsync(onlyDraft));
        Assert.Null(await TileAsync(onlyArchived));
    }

    [Fact]
    public async Task Tile_follows_the_requested_language()
    {
        var category = await CategoryAsync();
        await ProductAsync(category, "Live");

        var en = await TileAsync(category, "en");
        var tr = await TileAsync(category, "tr");

        Assert.Equal(category.SlugEn, en!.Slug);
        Assert.Equal(category.SlugTr, en.AlternateSlug);
        Assert.Equal("Cover EN " + category.Key, en.Name);
        Assert.Equal(category.SlugTr, tr!.Slug);
        Assert.Equal("Kapak TR " + category.Key, tr.Name);
    }

    [Fact]
    public async Task Home_and_main_nav_link_only_categories_that_have_products_on_sale()
    {
        var live = await CategoryAsync();
        await ProductAsync(live, "Live");
        var empty = await CategoryAsync();
        var hidden = await CategoryAsync(visible: false);
        await ProductAsync(hidden, "Hidden shelf item");
        var draftOnly = await CategoryAsync();
        await ProductAsync(draftOnly, "Draft", status: ProductStatus.Draft);
        var archivedOnly = await CategoryAsync();
        await ProductAsync(archivedOnly, "Archived", status: ProductStatus.Archived);

        var home = await GetHtmlAsync(factory.CreateBrowser(), "/en");
        var nav = MainNavOf(home);

        Assert.NotNull(CardOf(home, "/en/c/" + live.SlugEn));
        Assert.Contains($"href=\"/en/c/{live.SlugEn}\"", nav, StringComparison.Ordinal);
        foreach (var missing in new[] { empty, hidden, draftOnly, archivedOnly })
        {
            Assert.Null(CardOf(home, "/en/c/" + missing.SlugEn));
            Assert.DoesNotContain(missing.SlugEn, nav, StringComparison.Ordinal);
            Assert.DoesNotContain(missing.SlugEn, home, StringComparison.Ordinal);
        }

        // Boş kategorinin sayfası yine açılır; sadece bağlantı verilmez.
        using var page = await factory.CreateBrowser().GetAsync("/en/c/" + empty.SlugEn);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
    }

    [Fact]
    public async Task Home_in_turkish_uses_turkish_names_and_addresses()
    {
        var category = await CategoryAsync();
        await ProductAsync(category, "Live");

        var home = await GetHtmlAsync(factory.CreateBrowser(), "/tr");

        var card = CardOf(home, "/tr/c/" + category.SlugTr);
        Assert.NotNull(card);
        Assert.Contains("Kapak TR " + category.Key, card, StringComparison.Ordinal);
        Assert.Contains($"href=\"/tr/c/{category.SlugTr}\"", MainNavOf(home), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pages_have_no_inline_style_or_onclick()
    {
        var category = await CategoryAsync();
        var first = await ProductAsync(category, "Live");
        await SetCoverAsync(category.CategoryId, first.Id);
        var admin = await LoggedInAsync();

        var home = await GetHtmlAsync(factory.CreateBrowser(), "/en");
        var edit = await GetHtmlAsync(admin, $"/admin/categories/edit/{category.CategoryId}");

        foreach (var html in new[] { home, edit })
        {
            Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
            Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Without_a_chosen_cover_the_first_product_in_category_order_is_used()
    {
        var category = await CategoryAsync();
        var later = await ProductAsync(category, "Later", sortOrder: 5);
        var first = await ProductAsync(category, "First", sortOrder: 1);
        var sameOrderNewer = await ProductAsync(category, "Newer", sortOrder: 1);

        var url = await CoverUrlAsync(category);
        var home = await GetHtmlAsync(factory.CreateBrowser(), "/en");

        Assert.Contains(FileOf(first), url, StringComparison.Ordinal);
        Assert.DoesNotContain(FileOf(later), url, StringComparison.Ordinal);
        Assert.DoesNotContain(FileOf(sameOrderNewer), url, StringComparison.Ordinal);
        Assert.Contains(FileOf(first), CardOf(home, "/en/c/" + category.SlugEn), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cover_skips_a_product_without_photo_and_ignores_unpublished_products()
    {
        var category = await CategoryAsync();
        await ProductAsync(category, "No photo", sortOrder: 0, withPhoto: false);
        await ProductAsync(category, "Draft with photo", sortOrder: 1, status: ProductStatus.Draft);
        var third = await ProductAsync(category, "With photo", sortOrder: 2);

        var tile = await TileAsync(category);

        Assert.NotNull(tile);
        Assert.Contains(FileOf(third), tile.CoverUrl, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Category_with_products_but_no_photos_still_gets_a_card_without_image()
    {
        var category = await CategoryAsync();
        await ProductAsync(category, "No photo", withPhoto: false);

        var tile = await TileAsync(category);
        var card = CardOf(await GetHtmlAsync(factory.CreateBrowser(), "/en"), "/en/c/" + category.SlugEn);

        Assert.NotNull(tile);
        Assert.Null(tile.CoverUrl);
        Assert.NotNull(card);
        Assert.DoesNotContain("<img", card, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chosen_cover_product_photo_is_used_on_the_card()
    {
        var category = await CategoryAsync();
        var first = await ProductAsync(category, "First", sortOrder: 0);
        var chosen = await ProductAsync(category, "Chosen", sortOrder: 3);
        await SetCoverAsync(category.CategoryId, chosen.Id);

        var tile = await TileAsync(category);
        var home = await GetHtmlAsync(factory.CreateBrowser(), "/en");

        Assert.Contains(FileOf(chosen), tile!.CoverUrl, StringComparison.Ordinal);
        var card = CardOf(home, "/en/c/" + category.SlugEn);
        Assert.Contains(FileOf(chosen), card, StringComparison.Ordinal);
        Assert.DoesNotContain(FileOf(first), card, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chosen_cover_falls_back_to_the_first_product_when_it_is_archived_or_drafted()
    {
        var category = await CategoryAsync();
        var first = await ProductAsync(category, "First", sortOrder: 0);
        var chosen = await ProductAsync(category, "Chosen", sortOrder: 3);
        await SetCoverAsync(category.CategoryId, chosen.Id);
        Assert.Contains(FileOf(chosen), await CoverUrlAsync(category), StringComparison.Ordinal);

        await SetStatusAsync(chosen.Id, ProductStatus.Archived);
        var afterArchive = await CoverUrlAsync(category);
        await SetStatusAsync(chosen.Id, ProductStatus.Draft);
        var afterDraft = await CoverUrlAsync(category);

        Assert.Contains(FileOf(first), afterArchive, StringComparison.Ordinal);
        Assert.Contains(FileOf(first), afterDraft, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cover_chosen_from_another_category_is_ignored()
    {
        var category = await CategoryAsync();
        var mine = await ProductAsync(category, "Mine");
        var other = await CategoryAsync();
        var foreign = await ProductAsync(other, "Foreign");
        await SetCoverAsync(category.CategoryId, foreign.Id);

        var url = await CoverUrlAsync(category);

        Assert.Contains(FileOf(mine), url, StringComparison.Ordinal);
        Assert.DoesNotContain(FileOf(foreign), url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_category_pages_still_need_a_login()
    {
        var category = await CategoryAsync();

        using var response = await factory.CreateBrowser().GetAsync($"/admin/categories/edit/{category.CategoryId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/account/login", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_page_lists_cover_choices_with_automatic_option_and_marks_the_saved_one()
    {
        var category = await CategoryAsync();
        var first = await ProductAsync(category, "First", sortOrder: 0);
        var chosen = await ProductAsync(category, "Chosen", sortOrder: 1);
        var draft = await ProductAsync(category, "Draft one", sortOrder: 2, status: ProductStatus.Draft);
        var archived = await ProductAsync(category, "Archived one", sortOrder: 3, status: ProductStatus.Archived);
        var noPhoto = await ProductAsync(category, "No photo one", sortOrder: 4, withPhoto: false);
        var admin = await LoggedInAsync();

        var automatic = await GetHtmlAsync(admin, $"/admin/categories/edit/{category.CategoryId}");
        await SetCoverAsync(category.CategoryId, chosen.Id);
        var saved = await GetHtmlAsync(admin, $"/admin/categories/edit/{category.CategoryId}");

        Assert.Contains("Otomatik", automatic, StringComparison.Ordinal);
        Assert.Equal(4, RadiosOf(automatic).Count); // Otomatik + yayındaki iki ürün + taslak ürün
        Assert.Contains(RadiosOf(automatic), r => r.Contains("value=\"\"", StringComparison.Ordinal) && IsChecked(r));
        Assert.Contains(RadiosOf(automatic), r => r.Contains($"value=\"{first.Id}\"", StringComparison.Ordinal) && !IsChecked(r));
        Assert.Contains(RadiosOf(automatic), r => r.Contains($"value=\"{draft.Id}\"", StringComparison.Ordinal));
        Assert.DoesNotContain(RadiosOf(automatic), r => r.Contains($"value=\"{archived.Id}\"", StringComparison.Ordinal));
        Assert.DoesNotContain(RadiosOf(automatic), r => r.Contains($"value=\"{noPhoto.Id}\"", StringComparison.Ordinal));
        Assert.Contains("(gizli)", automatic, StringComparison.Ordinal);

        Assert.Contains(RadiosOf(saved), r => r.Contains($"value=\"{chosen.Id}\"", StringComparison.Ordinal) && IsChecked(r));
        Assert.Contains(RadiosOf(saved), r => r.Contains("value=\"\"", StringComparison.Ordinal) && !IsChecked(r));
        Assert.DoesNotContain("Bu kategoride fotoğraflı ürün yok", saved, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_page_of_a_category_without_photographed_products_shows_the_info_text()
    {
        var category = await CategoryAsync();
        var admin = await LoggedInAsync();

        var html = await GetHtmlAsync(admin, $"/admin/categories/edit/{category.CategoryId}");

        Assert.Contains("Bu kategoride fotoğraflı ürün yok", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"CoverProductId\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task New_category_form_has_no_cover_picker()
    {
        var admin = await LoggedInAsync();

        var html = await GetHtmlAsync(admin, "/admin/categories/create");

        Assert.DoesNotContain("CoverProductId", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_the_edit_form_persists_the_chosen_cover_and_automatic_clears_it()
    {
        var category = await CategoryAsync();
        await ProductAsync(category, "First", sortOrder: 0);
        var chosen = await ProductAsync(category, "Chosen", sortOrder: 1);
        var admin = await LoggedInAsync();

        using (var saved = await PostEditAsync(admin, category, chosen.Id.ToString(CultureInfo.InvariantCulture)))
        {
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

        Assert.Equal(chosen.Id, await StoredCoverAsync(category));
        Assert.Contains(FileOf(chosen), await CoverUrlAsync(category), StringComparison.Ordinal);
        var reopened = await GetHtmlAsync(admin, $"/admin/categories/edit/{category.CategoryId}");
        Assert.Contains(RadiosOf(reopened), r => r.Contains($"value=\"{chosen.Id}\"", StringComparison.Ordinal) && IsChecked(r));

        using (var cleared = await PostEditAsync(admin, category, ""))
        {
            Assert.Equal(HttpStatusCode.Redirect, cleared.StatusCode);
        }

        Assert.Null(await StoredCoverAsync(category));
    }

    [Fact]
    public async Task Saving_a_category_that_has_no_cover_radios_keeps_it_automatic()
    {
        var category = await CategoryAsync();
        var admin = await LoggedInAsync();

        using var saved = await PostEditAsync(admin, category, null);

        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Null(await StoredCoverAsync(category));
    }

    [Fact]
    public async Task Edit_post_without_antiforgery_token_is_rejected_and_keeps_the_cover()
    {
        var category = await CategoryAsync();
        var chosen = await ProductAsync(category, "Chosen");
        await SetCoverAsync(category.CategoryId, chosen.Id);
        var admin = await LoggedInAsync();
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["NameTr"] = "Kapak TR " + category.Key,
            ["NameEn"] = "Cover EN " + category.Key,
            ["CoverProductId"] = "",
        });

        using var response = await admin.PostAsync($"/admin/categories/edit/{category.CategoryId}", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(chosen.Id, await StoredCoverAsync(category));
    }

    [Fact]
    public async Task Edit_post_by_an_anonymous_visitor_does_not_change_the_cover()
    {
        var category = await CategoryAsync();
        var chosen = await ProductAsync(category, "Chosen");
        await SetCoverAsync(category.CategoryId, chosen.Id);
        var anonymous = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(anonymous, "/en");

        using var response = await PostAsync(anonymous, $"/admin/categories/edit/{category.CategoryId}", token, new()
        {
            ["NameTr"] = "Ele geçirildi",
            ["NameEn"] = "Hijacked",
            ["CoverProductId"] = "",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/account/login", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
        Assert.Equal(chosen.Id, await StoredCoverAsync(category));
    }

    private async Task<int?> StoredCoverAsync(Seeded category)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Categories
            .AsNoTracking().Where(c => c.Id == category.CategoryId).Select(c => c.CoverProductId).SingleAsync();
    }

    private static async Task<HttpResponseMessage> PostEditAsync(HttpClient admin, Seeded category, string? coverProductId)
    {
        var page = $"/admin/categories/edit/{category.CategoryId}";
        var fields = new Dictionary<string, string>
        {
            ["NameTr"] = "Kapak TR " + category.Key,
            ["NameEn"] = "Cover EN " + category.Key,
            ["SlugTr"] = category.SlugTr,
            ["SlugEn"] = category.SlugEn,
            ["SortOrder"] = "0",
            ["IsVisible"] = "true",
        };
        if (coverProductId is not null)
        {
            fields["CoverProductId"] = coverProductId;
        }

        return await PostAsync(admin, page, await Forms.GetAntiforgeryTokenAsync(admin, page), fields);
    }

    /// <summary>Kapak seçimi radyo girdileri (etiketin tamamı).</summary>
    private static List<string> RadiosOf(string html)
    {
        var result = new List<string>();
        const string marker = "<input type=\"radio\" name=\"CoverProductId\"";
        for (var at = html.IndexOf(marker, StringComparison.Ordinal); at >= 0; at = html.IndexOf(marker, at + marker.Length, StringComparison.Ordinal))
        {
            result.Add(html[at..(html.IndexOf('>', at) + 1)]);
        }

        return result;
    }

    private static bool IsChecked(string radio) => radio.Contains("checked", StringComparison.Ordinal);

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
