using System.Net;
using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Content;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// Ana sayfa vitrini: servis kuralları, ana sayfanın vitrin/varsayılan karşılama seçimi ve admin listesi.
/// Vitrin tablosu ve "en fazla 3" sınırı veritabanı çapında olduğu için hepsi tek sınıfta toplanır. Her sınıfın kendi geçici
/// veritabanı vardır (SiteFactory), yani başka test sınıflarının ana sayfa testleri bu kayıtları hiç görmez; sınıf içindeki
/// testler sıralı çalışır ve her biri kendi başında tabloyu temizler.
/// </summary>
public sealed class HomeShowcaseTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private static HomeSlideInput Input(string tag, int sortOrder = 0, bool active = true) => new()
    {
        TitleEn = "Title EN " + tag,
        TitleTr = "Başlık TR " + tag,
        TextEn = "Text EN " + tag,
        TextTr = "Metin TR " + tag,
        ButtonEn = "Go EN " + tag,
        ButtonTr = "Git TR " + tag,
        Link = SlideLink.AllProducts,
        SortOrder = sortOrder,
        IsActive = active,
    };

    private async Task ResetAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().HomeSlides.ExecuteDeleteAsync();
    }

    private async Task<int> CreateAsync(HomeSlideInput input)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IHomeSlideService>();
        await using var png = new MemoryStream(MultipartForms.PixelPng());
        var result = await service.CreateAsync(input, png, "pixel.png");
        Assert.True(result.Succeeded, string.Join(" | ", result.Errors.Values));
        return result.Id!.Value;
    }

    private async Task<IReadOnlyList<HomeSlideView>> ActiveAsync(string culture)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IHomeSlideService>().ListActiveAsync(culture);
    }

    [Fact]
    public async Task Creating_a_slide_without_a_photo_fails_and_saves_nothing()
    {
        await ResetAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IHomeSlideService>();

        var none = await service.CreateAsync(Input("a"), null, null);
        await using var empty = new MemoryStream();
        var noName = await service.CreateAsync(Input("b"), empty, null);

        Assert.False(none.Succeeded);
        Assert.Contains("Image", none.Errors.Keys);
        Assert.False(noName.Succeeded);
        Assert.Empty(await service.ListForAdminAsync());
    }

    [Fact]
    public async Task Text_rules_are_checked_before_anything_is_saved()
    {
        await ResetAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IHomeSlideService>();
        var noEnglishTitle = Input("c");
        noEnglishTitle.TitleEn = " ";
        var noTarget = Input("d");
        noTarget.Link = SlideLink.Product;
        var tooLong = Input("e");
        tooLong.TitleTr = new string('x', HomeSlide.TitleMaxLength + 1);

        foreach (var bad in new[] { noEnglishTitle, noTarget, tooLong })
        {
            await using var png = new MemoryStream(MultipartForms.PixelPng());
            Assert.False((await service.CreateAsync(bad, png, "pixel.png")).Succeeded);
        }

        Assert.Empty(await service.ListForAdminAsync());
    }

    [Fact]
    public async Task At_most_three_slides_can_be_created_and_deleting_one_makes_room()
    {
        await ResetAsync();
        var ids = new List<int>();
        for (var i = 0; i < HomeSlide.MaxSlides; i++)
        {
            ids.Add(await CreateAsync(Input("max" + i, i)));
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IHomeSlideService>();
        await using var png = new MemoryStream(MultipartForms.PixelPng());
        var fourth = await service.CreateAsync(Input("max-4", 9), png, "pixel.png");

        Assert.False(fourth.Succeeded);
        Assert.Equal(3, (await service.ListForAdminAsync()).Count);

        Assert.True((await service.DeleteAsync(ids[1])).Succeeded);
        Assert.True((await service.DeleteAsync(ids[1])).IsNotFound);
        await using var again = new MemoryStream(MultipartForms.PixelPng());
        Assert.True((await service.CreateAsync(Input("max-5", 9), again, "pixel.png")).Succeeded);
        Assert.Equal(3, (await service.ListForAdminAsync()).Count);
    }

    [Fact]
    public async Task Active_list_has_only_active_slides_ordered_by_sort_order()
    {
        await ResetAsync();
        await CreateAsync(Input("late", 5));
        await CreateAsync(Input("hidden", 1, active: false));
        await CreateAsync(Input("early", 2));

        var slides = await ActiveAsync("en");

        Assert.Equal(["Title EN early", "Title EN late"], slides.Select(s => s.Title));
        Assert.All(slides, s => Assert.False(string.IsNullOrWhiteSpace(s.ImageUrl)));
        Assert.All(slides, s => Assert.True(s.ImageWidth > 0 && s.ImageHeight > 0));
    }

    [Fact]
    public async Task Active_list_follows_the_requested_language()
    {
        await ResetAsync();
        var category = await CatalogSeed.CategoryAsync(factory, "Hats", "Şapkalar");
        var input = Input("lang");
        input.Link = SlideLink.Category;
        input.CategoryId = category;
        await CreateAsync(input);
        await using var scope = factory.Services.CreateAsyncScope();
        var slug = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Categories
            .Where(c => c.Id == category).Select(c => new { En = c.Slug.En, Tr = c.Slug.Tr }).SingleAsync();

        var en = Assert.Single(await ActiveAsync("en"));
        var tr = Assert.Single(await ActiveAsync("tr"));

        Assert.Equal("Title EN lang", en.Title);
        Assert.Equal("Text EN lang", en.Text);
        Assert.Equal("Go EN lang", en.ButtonLabel);
        Assert.Equal(SlideLink.Category, en.Link);
        Assert.Equal(slug.En, en.TargetSlug);
        Assert.Equal("Başlık TR lang", tr.Title);
        Assert.Equal("Git TR lang", tr.ButtonLabel);
        Assert.Equal(slug.Tr, tr.TargetSlug);
        Assert.NotEqual(en.TargetSlug, tr.TargetSlug);
    }

    [Fact]
    public async Task Button_falls_back_to_all_products_when_the_target_is_hidden_or_unpublished()
    {
        await ResetAsync();
        var u = Guid.NewGuid().ToString("N")[..8];
        var visible = await CatalogSeed.CategoryAsync(factory, "Open " + u, "Açık " + u);
        var hidden = await CatalogSeed.CategoryAsync(factory, "Shut " + u, "Kapalı " + u, visible: false);
        var live = await CatalogSeed.ProductAsync(factory, visible, "Live " + u, "Yayında " + u);
        var draft = await CatalogSeed.ProductAsync(factory, visible, "Draft " + u, "Taslak " + u, ProductStatus.Draft);

        var inputs = new (string Tag, SlideLink Link, int? Category, int? Product)[]
        {
            ("visible-cat", SlideLink.Category, visible, null),
            ("hidden-cat", SlideLink.Category, hidden, null),
            ("live-prod", SlideLink.Product, null, live.Id),
            ("draft-prod", SlideLink.Product, null, draft.Id),
            ("custom", SlideLink.CustomOrder, null, null),
        };
        // Sınır 3 olduğu için kayıtlar iki turda doğrulanır.
        var results = new Dictionary<string, HomeSlideView>();
        foreach (var batch in inputs.Chunk(HomeSlide.MaxSlides))
        {
            await ResetAsync();
            for (var i = 0; i < batch.Length; i++)
            {
                var input = Input(batch[i].Tag, i);
                input.Link = batch[i].Link;
                input.CategoryId = batch[i].Category;
                input.ProductId = batch[i].Product;
                await CreateAsync(input);
            }

            foreach (var slide in await ActiveAsync("en"))
            {
                results[slide.Title["Title EN ".Length..]] = slide;
            }
        }

        Assert.Equal(SlideLink.Category, results["visible-cat"].Link);
        Assert.NotNull(results["visible-cat"].TargetSlug);
        Assert.Equal(SlideLink.AllProducts, results["hidden-cat"].Link);
        Assert.Null(results["hidden-cat"].TargetSlug);
        Assert.Equal(SlideLink.Product, results["live-prod"].Link);
        Assert.Equal(live.SlugEn, results["live-prod"].TargetSlug);
        Assert.Equal(SlideLink.AllProducts, results["draft-prod"].Link);
        Assert.Null(results["draft-prod"].TargetSlug);
        Assert.Equal(SlideLink.CustomOrder, results["custom"].Link);
        Assert.Null(results["custom"].TargetSlug);
    }

    [Fact]
    public async Task Link_to_a_missing_category_or_product_is_rejected()
    {
        await ResetAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IHomeSlideService>();
        var category = Input("nocat");
        category.Link = SlideLink.Category;
        category.CategoryId = 2_000_000_000;
        var product = Input("noprod");
        product.Link = SlideLink.Product;
        product.ProductId = 2_000_000_000;

        foreach (var bad in new[] { category, product })
        {
            await using var png = new MemoryStream(MultipartForms.PixelPng());
            Assert.False((await service.CreateAsync(bad, png, "pixel.png")).Succeeded);
        }

        Assert.Empty(await service.ListForAdminAsync());
    }

    [Fact]
    public async Task Update_changes_text_and_can_replace_the_photo()
    {
        await ResetAsync();
        var id = await CreateAsync(Input("old"));
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IHomeSlideService>();
        var before = (await service.GetAsync(id))!;

        var changed = Input("new", 4, active: false);
        await using var png = new MemoryStream(MultipartForms.PixelPng());
        var result = await service.UpdateAsync(id, changed, png, "other.png");

        Assert.True(result.Succeeded);
        var after = (await service.GetAsync(id))!;
        Assert.Equal("Başlık TR new", after.Input.TitleTr);
        Assert.False(after.Input.IsActive);
        Assert.Equal(4, after.Input.SortOrder);
        Assert.NotEqual(before.ThumbUrl, after.ThumbUrl);
        Assert.True((await service.UpdateAsync(2_000_000_000, changed, null, null)).IsNotFound);
        Assert.Empty(await ActiveAsync("en"));
    }

    [Fact]
    public async Task Home_page_shows_the_showcase_only_while_there_is_an_active_slide()
    {
        await ResetAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var client = factory.CreateBrowser();

        var plain = await GetHtmlAsync(client, "/en");
        Assert.DoesNotContain("data-showcase", plain, StringComparison.Ordinal);
        Assert.Contains("Crocheted", plain, StringComparison.Ordinal);

        await CreateAsync(Input("first-" + tag, 0));
        await CreateAsync(Input("second-" + tag, 1));
        await CreateAsync(Input("off-" + tag, 2, active: false));
        var en = await GetHtmlAsync(client, "/en");
        var tr = await GetHtmlAsync(client, "/tr");

        Assert.Contains("data-showcase", en, StringComparison.Ordinal);
        Assert.Contains($"<h1 class=\"showcase__title\">Title EN first-{tag}</h1>", en, StringComparison.Ordinal);
        Assert.Contains($"<h2 class=\"showcase__title\">Title EN second-{tag}</h2>", en, StringComparison.Ordinal);
        Assert.DoesNotContain("off-" + tag, en, StringComparison.Ordinal);
        Assert.Equal(1, CountOf(en, "<h1"));
        Assert.DoesNotContain("hero__title", en, StringComparison.Ordinal);
        Assert.Contains("data-showcase-dot=\"1\"", en, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", en, StringComparison.Ordinal);
        Assert.Contains($"<h1 class=\"showcase__title\">Başlık TR first-{tag}</h1>", tr, StringComparison.Ordinal);
        Assert.Contains("Git TR first-" + tag, tr, StringComparison.Ordinal);

        await ResetAsync();
        var after = await GetHtmlAsync(client, "/en");
        Assert.DoesNotContain("data-showcase", after, StringComparison.Ordinal);
        Assert.Contains("Crocheted", after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_single_slide_has_no_carousel_controls()
    {
        await ResetAsync();
        await CreateAsync(Input("solo"));

        var html = await GetHtmlAsync(factory.CreateBrowser(), "/en");

        Assert.Contains("data-showcase", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-showcase-next", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-showcase-dot", html, StringComparison.Ordinal);
        await ResetAsync();
    }

    [Fact]
    public async Task Admin_pages_need_a_login_and_the_list_reflects_the_three_slide_limit()
    {
        await ResetAsync();
        foreach (var url in new[] { "/admin/homeslides", "/admin/homeslides/create", "/admin/homeslides/edit/1" })
        {
            using var anonymous = await factory.CreateBrowser().GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
            Assert.Contains("/admin/account/login", anonymous.Headers.Location?.OriginalString, StringComparison.Ordinal);
        }

        var admin = await LoggedInAsync();

        var empty = await GetHtmlAsync(admin, "/admin/homeslides");
        Assert.Contains("Henüz vitrin görseli yok", empty, StringComparison.Ordinal);
        Assert.Contains("Yeni görsel", empty, StringComparison.Ordinal);
        Assert.Contains("Yeni vitrin görseli", await GetHtmlAsync(admin, "/admin/homeslides/create"), StringComparison.Ordinal);

        for (var i = 0; i < HomeSlide.MaxSlides; i++)
        {
            await CreateAsync(Input("adm" + i, i, active: i != 1));
        }

        var full = await GetHtmlAsync(admin, "/admin/homeslides");
        Assert.Contains("Başlık TR adm0", full, StringComparison.Ordinal);
        Assert.Contains("Gizli", full, StringComparison.Ordinal);
        Assert.DoesNotContain("Yeni görsel", full, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", full, StringComparison.Ordinal);

        using var create = await admin.GetAsync("/admin/homeslides/create");
        Assert.Equal(HttpStatusCode.Redirect, create.StatusCode);
        Assert.EndsWith("/admin/HomeSlides", create.Headers.Location?.OriginalString, StringComparison.OrdinalIgnoreCase);

        using var missing = await admin.GetAsync("/admin/homeslides/edit/2000000000");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        await ResetAsync();
    }

    private static int CountOf(string html, string needle)
    {
        var count = 0;
        for (var at = html.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = html.IndexOf(needle, at + needle.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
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
