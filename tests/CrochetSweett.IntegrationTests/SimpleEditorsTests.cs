using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Content;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Content;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// Sade düzenleyiciler: sıra numarası yerine yukarı/aşağı okları, hazır renk paleti ve otomatik görünüm,
/// ülke adlarıyla kargo bölgesi seçimi. Her sınıfın kendi geçici veritabanı vardır; sınıf içindeki testler sıralı çalışır.
/// </summary>
public sealed class SimpleEditorsTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private static string Unique() => Guid.NewGuid().ToString("N")[..8];

    // ---- Kategoriler

    [Fact]
    public async Task Category_move_swaps_with_the_neighbour_and_is_safe_at_both_ends()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var categories = scope.ServiceProvider.GetRequiredService<ICategoryAdminService>();
        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var created = await categories.CreateAsync(new CategoryInput { NameTr = "Sıra " + Unique(), NameEn = "Order " + Unique() });
            Assert.True(created.Succeeded);
            ids.Add(created.Id!.Value);
        }

        // Yeni kategori sona düşer: eklenme sırasıyla dizilidir.
        var before = (await categories.ListAsync()).Select(c => c.Id).ToList();
        Assert.True(before.IndexOf(ids[0]) < before.IndexOf(ids[1]) && before.IndexOf(ids[1]) < before.IndexOf(ids[2]));

        // Son eklenen bir yukarı çıkar; komşusuyla yer değiştirir.
        Assert.True((await categories.MoveAsync(ids[2], MoveDirection.Up)).Succeeded);
        var after = (await categories.ListAsync()).Select(c => c.Id).ToList();
        Assert.Equal(before.IndexOf(ids[2]) - 1, after.IndexOf(ids[2]));
        Assert.Equal(before.IndexOf(ids[1]) + 1, after.IndexOf(ids[1]));
        Assert.Equal(before.Count, after.Count);

        // Aşağı: geri döner.
        Assert.True((await categories.MoveAsync(ids[2], MoveDirection.Down)).Succeeded);
        Assert.Equal(before, (await categories.ListAsync()).Select(c => c.Id).ToList());

        // Uçlarda güvenli: ilki yukarı, sonuncusu aşağı sırayı değiştirmez.
        Assert.True((await categories.MoveAsync(before[0], MoveDirection.Up)).Succeeded);
        Assert.True((await categories.MoveAsync(before[^1], MoveDirection.Down)).Succeeded);
        Assert.Equal(before, (await categories.ListAsync()).Select(c => c.Id).ToList());

        Assert.True((await categories.MoveAsync(999_999, MoveDirection.Up)).IsNotFound);
    }

    [Fact]
    public async Task Category_screens_use_arrows_keep_the_order_when_saved_and_hide_addresses_under_advanced()
    {
        int id;
        int sortOrder;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var categories = scope.ServiceProvider.GetRequiredService<ICategoryAdminService>();
            Assert.True((await categories.CreateAsync(new CategoryInput { NameTr = "Önce " + Unique(), NameEn = "First " + Unique() })).Succeeded);
            var created = await categories.CreateAsync(new CategoryInput { NameTr = "Sonra " + Unique(), NameEn = "Later " + Unique() });
            id = created.Id!.Value;
            sortOrder = (await categories.ListAsync()).Single(c => c.Id == id).SortOrder;
            Assert.True(sortOrder > 0);
        }

        var client = await LoggedInAsync();

        var list = await client.GetStringAsync("/admin/categories");
        Assert.Contains("aria-label=\"Yukarı taşı\"", list, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Aşağı taşı\"", list, StringComparison.Ordinal);
        Assert.Contains($"/admin/Categories/Move/{id}", list, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" style=\"", list, StringComparison.Ordinal);

        var edit = await client.GetStringAsync($"/admin/categories/edit/{id}");
        Assert.DoesNotContain("name=\"SortOrder\"", edit, StringComparison.Ordinal);
        var advanced = edit.IndexOf("class=\"advanced\"", StringComparison.Ordinal);
        Assert.True(advanced > 0);
        Assert.True(edit.IndexOf("name=\"SlugTr\"", StringComparison.Ordinal) > advanced);
        Assert.True(edit.IndexOf("name=\"SlugEn\"", StringComparison.Ordinal) > advanced);

        // Sıra gönderilmeden kaydedilince mevcut sıra korunur; boş adres addan üretilir.
        using (var saved = await PostAsync(client, $"/admin/categories/edit/{id}", $"/admin/categories/edit/{id}", new()
        {
            ["NameTr"] = "Yeni Ad " + Unique(),
            ["NameEn"] = "New Name " + Unique(),
            ["SlugTr"] = "",
            ["SlugEn"] = "",
            ["IsVisible"] = "true",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

        await using var scope2 = factory.Services.CreateAsyncScope();
        var categories2 = scope2.ServiceProvider.GetRequiredService<ICategoryAdminService>();
        Assert.Equal(sortOrder, (await categories2.ListAsync()).Single(c => c.Id == id).SortOrder);
        var input = (await categories2.GetForEditAsync(id))!;
        Assert.StartsWith("yeni-ad-", input.SlugTr, StringComparison.Ordinal);

        // Taşıma düğmesi (POST) sırayı değiştirir.
        var beforeMove = (await categories2.ListAsync()).Select(c => c.Id).ToList();
        using (var moved = await PostAsync(client, "/admin/categories", $"/admin/categories/move/{id}", new() { ["direction"] = "Up" }))
        {
            Assert.Equal(HttpStatusCode.Redirect, moved.StatusCode);
        }

        var afterMove = (await categories2.ListAsync()).Select(c => c.Id).ToList();
        Assert.Equal(beforeMove.IndexOf(id) - 1, afterMove.IndexOf(id));
    }

    // ---- Ürünler, fotoğraflar, seçenekler

    [Fact]
    public async Task Product_move_works_inside_its_category_new_and_copied_products_go_last()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var categories = scope.ServiceProvider.GetRequiredService<ICategoryAdminService>();
        var products = scope.ServiceProvider.GetRequiredService<IProductAdminService>();

        var categoryId = (await categories.CreateAsync(new CategoryInput { NameTr = "Raf " + Unique(), NameEn = "Shelf " + Unique() })).Id!.Value;
        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var created = await products.CreateDraftAsync(new ProductCreateInput { CategoryId = categoryId, NameTr = "Ürün " + Unique(), NameEn = "Product " + Unique() });
            Assert.True(created.Succeeded);
            ids.Add(created.Id!.Value);
        }

        async Task<List<int>> OrderAsync() => [.. (await products.ListAsync(new ProductListFilter(CategoryId: categoryId))).Select(p => p.Id)];

        Assert.Equal(ids, await OrderAsync());

        Assert.True((await products.MoveProductAsync(ids[2], MoveDirection.Up)).Succeeded);
        Assert.Equal([ids[0], ids[2], ids[1]], await OrderAsync());

        Assert.True((await products.MoveProductAsync(ids[2], MoveDirection.Down)).Succeeded);
        Assert.Equal(ids, await OrderAsync());

        // Uçlarda güvenli.
        Assert.True((await products.MoveProductAsync(ids[0], MoveDirection.Up)).Succeeded);
        Assert.True((await products.MoveProductAsync(ids[2], MoveDirection.Down)).Succeeded);
        Assert.Equal(ids, await OrderAsync());
        Assert.True((await products.MoveProductAsync(999_999, MoveDirection.Up)).IsNotFound);

        // Kopya kategorinin sonuna düşer.
        var copy = await products.DuplicateAsync(ids[0]);
        Assert.Equal([.. ids, copy.Id!.Value], await OrderAsync());

        // Bilgiler kaydedilince (sıra gönderilmeden) sıra korunur.
        await products.MoveProductAsync(ids[1], MoveDirection.Up);
        var order = await OrderAsync();
        var details = (await products.GetAsync(ids[1]))!.Details;
        details.SortOrder = null;
        Assert.True((await products.UpdateDetailsAsync(ids[1], details)).Succeeded);
        Assert.Equal(order, await OrderAsync());

        // Ekranlar: kategori seçiliyken oklar var, formda sıra alanı yok.
        var client = await LoggedInAsync();
        var filtered = await client.GetStringAsync($"/admin/products?categoryId={categoryId}");
        Assert.Contains("aria-label=\"Yukarı taşı\"", filtered, StringComparison.Ordinal);
        Assert.Contains($"/admin/Products/Move/{ids[0]}", filtered, StringComparison.OrdinalIgnoreCase);
        var all = await client.GetStringAsync("/admin/products");
        Assert.DoesNotContain("aria-label=\"Yukarı taşı\"", all, StringComparison.Ordinal);
        Assert.Contains("önce bir kategori seçin", all, StringComparison.Ordinal);

        using (var moved = await PostAsync(client, $"/admin/products?categoryId={categoryId}", $"/admin/products/move/{order[0]}", new()
        {
            ["direction"] = "Down",
            ["categoryId"] = categoryId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, moved.StatusCode);
            Assert.Contains($"categoryId={categoryId}", moved.Headers.Location!.OriginalString, StringComparison.Ordinal);
        }

        Assert.Equal(order[1], (await OrderAsync())[0]);
    }

    [Fact]
    public async Task Option_groups_and_values_move_with_the_version_check_and_the_edit_page_has_no_order_fields()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var products = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        var productId = await NewProductAsync(scope.ServiceProvider);
        var groupIds = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var version = (await products.GetAsync(productId))!.Version;
            Assert.True((await products.AddOptionGroupAsync(productId, new OptionGroupInput { NameTr = "Grup " + i, NameEn = "Group " + i, Version = version })).Succeeded);
        }

        groupIds.AddRange((await products.GetAsync(productId))!.OptionGroups.Select(g => g.Id));
        Assert.Equal(3, groupIds.Count);

        async Task<List<int>> GroupOrderAsync() => [.. (await products.GetAsync(productId))!.OptionGroups.Select(g => g.Id)];
        async Task<string> VersionAsync() => (await products.GetAsync(productId))!.Version;

        Assert.True((await products.MoveOptionGroupAsync(productId, groupIds[2], MoveDirection.Up, await VersionAsync())).Succeeded);
        Assert.Equal([groupIds[0], groupIds[2], groupIds[1]], await GroupOrderAsync());

        // Uçlarda güvenli; eski sürümle çakışma.
        Assert.True((await products.MoveOptionGroupAsync(productId, groupIds[0], MoveDirection.Up, await VersionAsync())).Succeeded);
        Assert.Equal([groupIds[0], groupIds[2], groupIds[1]], await GroupOrderAsync());
        Assert.True((await products.MoveOptionGroupAsync(productId, groupIds[1], MoveDirection.Up, "bozuk")).IsConcurrencyConflict);

        // Yeni grup sona eklenir ve düğme görünümüyle açılır; güncelleme görünümü ve sırayı korur.
        Assert.True((await products.AddOptionGroupAsync(productId, new OptionGroupInput { NameTr = "Son", NameEn = "Last", Version = await VersionAsync() })).Succeeded);
        var last = (await products.GetAsync(productId))!.OptionGroups[^1];
        Assert.Equal("Son", last.NameTr);
        Assert.Equal(OptionDisplay.Buttons, last.Display);
        Assert.True((await products.UpdateOptionGroupAsync(productId, last.Id, new OptionGroupInput { NameTr = "Son 2", NameEn = "Last 2", Version = await VersionAsync() })).Succeeded);
        var updated = (await products.GetAsync(productId))!.OptionGroups[^1];
        Assert.Equal(last.Id, updated.Id);
        Assert.Equal(OptionDisplay.Buttons, updated.Display);
        Assert.Equal(last.SortOrder, updated.SortOrder);

        // Değerler.
        var groupId = groupIds[0];
        for (var i = 0; i < 3; i++)
        {
            Assert.True((await products.AddOptionValueAsync(productId, groupId, new OptionValueInput { LabelTr = "Değer " + i, LabelEn = "Value " + i, Version = await VersionAsync() })).Succeeded);
        }

        async Task<List<int>> ValueOrderAsync() => [.. (await products.GetAsync(productId))!.OptionGroups.Single(g => g.Id == groupId).Values.Select(v => v.Id)];
        var valueIds = await ValueOrderAsync();
        Assert.Equal(3, valueIds.Count);

        Assert.True((await products.MoveOptionValueAsync(productId, groupId, valueIds[0], MoveDirection.Down, await VersionAsync())).Succeeded);
        Assert.Equal([valueIds[1], valueIds[0], valueIds[2]], await ValueOrderAsync());
        Assert.True((await products.MoveOptionValueAsync(productId, groupId, valueIds[2], MoveDirection.Down, await VersionAsync())).Succeeded);
        Assert.Equal([valueIds[1], valueIds[0], valueIds[2]], await ValueOrderAsync());
        Assert.False((await products.MoveOptionValueAsync(productId, groupId, 999_999, MoveDirection.Up, await VersionAsync())).Succeeded);

        // Güncelleme (sıra gönderilmeden) sırayı korur.
        var second = (await products.GetAsync(productId))!.OptionGroups.Single(g => g.Id == groupId).Values[1];
        Assert.True((await products.UpdateOptionValueAsync(productId, groupId, second.Id, new OptionValueInput { LabelTr = "Yeni", LabelEn = "New", IsAvailable = true, Version = await VersionAsync() })).Succeeded);
        Assert.Equal([valueIds[1], valueIds[0], valueIds[2]], await ValueOrderAsync());

        var client = await LoggedInAsync();
        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");
        Assert.DoesNotContain("name=\"SortOrder\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"Display\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Yukarı taşı\"", html, StringComparison.Ordinal);
        Assert.Contains("/admin/Products/MoveGroup/" + productId, html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/admin/Products/MoveValue/" + productId, html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);

        using var moved = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/movegroup/{productId}", new()
        {
            ["Version"] = await VersionAsync(),
            ["groupId"] = groupIds[1].ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["direction"] = "Up",
        });
        Assert.Equal(HttpStatusCode.Redirect, moved.StatusCode);
    }

    // ---- Renk

    [Fact]
    public async Task Palette_colours_are_saved_as_swatch_hex_and_the_group_look_follows_the_colours()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var products = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        var productId = await NewProductAsync(scope.ServiceProvider);
        var client = await LoggedInAsync();
        async Task<string> VersionAsync() => (await products.GetAsync(productId))!.Version;
        async Task<OptionGroupRow> GroupAsync(int id) => (await products.GetAsync(productId))!.OptionGroups.Single(g => g.Id == id);

        // Grup görünüm seçilmeden eklenir: düğmeler.
        using (var added = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/addgroup/{productId}", new()
        {
            ["Version"] = await VersionAsync(),
            ["NameTr"] = "Renk",
            ["NameEn"] = "Colour",
            ["IsRequired"] = "false",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        }

        var groupId = (await products.GetAsync(productId))!.OptionGroups.Single().Id;
        Assert.Equal(OptionDisplay.Buttons, (await GroupAsync(groupId)).Display);

        // Hazır renk (palet): değer SwatchHex olarak kaydedilir, grup renk kutucuklarına döner.
        using (var red = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/addvalue/{productId}", ValueFields(await VersionAsync(), groupId, "Kırmızı", "Red", "#D32F2F")))
        {
            Assert.Equal(HttpStatusCode.Redirect, red.StatusCode);
        }

        var group = await GroupAsync(groupId);
        Assert.Equal(OptionDisplay.Swatch, group.Display);
        Assert.Equal("#D32F2F", group.Values.Single().SwatchHex);

        // Renksiz değer (boş SwatchHex) kaydedilir; grup renk kutucuklarında kalır (başka değer renkli).
        using (var plain = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/addvalue/{productId}", ValueFields(await VersionAsync(), groupId, "Doğal", "Natural", "")))
        {
            Assert.Equal(HttpStatusCode.Redirect, plain.StatusCode);
        }

        group = await GroupAsync(groupId);
        Assert.Null(group.Values[1].SwatchHex);
        Assert.Equal(OptionDisplay.Swatch, group.Display);

        // "Başka renk": küçük harfli seçici değeri büyük harfle saklanır; ekranda "Başka renk" seçili gelir.
        var plainValue = group.Values[1];
        using (var custom = await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/updatevalue/{productId}", ValueFields(await VersionAsync(), groupId, "Doğal", "Natural", "#123abc", plainValue.Id)))
        {
            Assert.Equal(HttpStatusCode.Redirect, custom.StatusCode);
        }

        Assert.Equal("#123ABC", (await GroupAsync(groupId)).Values[1].SwatchHex);
        var html = await client.GetStringAsync($"/admin/products/edit/{productId}");
        Assert.Matches("value=\"#123ABC\"[^>]*checked", html);
        Assert.Matches("value=\"#D32F2F\"[^>]*checked", html);

        // Palet: 20 hazır renk, her değer formunda (2 değer + "Değer ekle") birer palet; renk kodu kutusu yok, "Görünüm" seçimi yok.
        Assert.Equal(3, Regex.Count(html, "data-swatch-picker", RegexOptions.None, TimeSpan.FromSeconds(5)));
        Assert.Equal(20 * 3, Regex.Count(html, "swatch-pick__dot swc-", RegexOptions.None, TimeSpan.FromSeconds(5)));
        Assert.Contains("data-swatch-color", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"Display\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);

        // Renkler kalkınca grup düğmelere döner.
        var firstValue = (await GroupAsync(groupId)).Values[0];
        using (await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/updatevalue/{productId}", ValueFields(await VersionAsync(), groupId, "Kırmızı", "Red", "", firstValue.Id)))
        {
        }

        var secondValue = (await GroupAsync(groupId)).Values[1];
        using (await PostAsync(client, $"/admin/products/edit/{productId}", $"/admin/products/updatevalue/{productId}", ValueFields(await VersionAsync(), groupId, "Doğal", "Natural", "", secondValue.Id)))
        {
        }

        group = await GroupAsync(groupId);
        Assert.All(group.Values, v => Assert.Null(v.SwatchHex));
        Assert.Equal(OptionDisplay.Buttons, group.Display);
    }

    [Fact]
    public async Task Existing_dropdown_groups_without_colours_are_left_alone_and_invalid_colours_are_rejected()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var products = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
        var productId = await NewProductAsync(scope.ServiceProvider);
        async Task<string> VersionAsync() => (await products.GetAsync(productId))!.Version;

        Assert.True((await products.AddOptionGroupAsync(productId, new OptionGroupInput { NameTr = "Boy", NameEn = "Size", Display = OptionDisplay.Dropdown, Version = await VersionAsync() })).Succeeded);
        var groupId = (await products.GetAsync(productId))!.OptionGroups.Single().Id;
        Assert.True((await products.AddOptionValueAsync(productId, groupId, new OptionValueInput { LabelTr = "Küçük", LabelEn = "Small", Version = await VersionAsync() })).Succeeded);

        Assert.Equal(OptionDisplay.Dropdown, (await products.GetAsync(productId))!.OptionGroups.Single().Display);

        var bad = await products.AddOptionValueAsync(productId, groupId, new OptionValueInput { LabelTr = "Garip", LabelEn = "Odd", SwatchHex = "kırmızı", Version = await VersionAsync() });
        Assert.False(bad.Succeeded);
        Assert.Equal(OptionDisplay.Dropdown, (await products.GetAsync(productId))!.OptionGroups.Single().Display);
    }

    // ---- SSS ve ana sayfa vitrini

    [Fact]
    public async Task Faq_questions_move_up_and_down_and_keep_their_place_when_saved()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var content = scope.ServiceProvider.GetRequiredService<ISiteContentService>();
        var ids = new List<int>();
        for (var i = 0; i < 3; i++)
        {
            var saved = await content.SaveFaqAsync(null, new FaqInput { QuestionTr = $"Soru {i} {Unique()}", QuestionEn = $"Question {i} {Unique()}", AnswerTr = "Cevap", AnswerEn = "Answer" });
            Assert.True(saved.Succeeded);
            ids.Add(saved.Id!.Value);
        }

        async Task<List<int>> OrderAsync() => [.. (await content.ListFaqForAdminAsync()).Select(f => f.Id)];
        var before = await OrderAsync();
        Assert.True(before.IndexOf(ids[0]) < before.IndexOf(ids[1]) && before.IndexOf(ids[1]) < before.IndexOf(ids[2]));

        Assert.True((await content.MoveFaqAsync(ids[2], MoveDirection.Up)).Succeeded);
        var after = await OrderAsync();
        Assert.Equal(before.IndexOf(ids[2]) - 1, after.IndexOf(ids[2]));

        Assert.True((await content.MoveFaqAsync(after[0], MoveDirection.Up)).Succeeded);
        Assert.True((await content.MoveFaqAsync(after[^1], MoveDirection.Down)).Succeeded);
        Assert.Equal(after, await OrderAsync());
        Assert.True((await content.MoveFaqAsync(999_999, MoveDirection.Up)).IsNotFound);

        // Düzenleyip kaydetmek (sıra gönderilmeden) yerini değiştirmez.
        var item = (await content.GetFaqAsync(ids[2]))!;
        var edit = new FaqInput { QuestionTr = item.QuestionTr, QuestionEn = item.QuestionEn, AnswerTr = "Yeni cevap", AnswerEn = "New answer" };
        Assert.True((await content.SaveFaqAsync(ids[2], edit)).Succeeded);
        Assert.Equal(after, await OrderAsync());

        var client = await LoggedInAsync();
        var list = await client.GetStringAsync("/admin/faq");
        Assert.Contains("aria-label=\"Yukarı taşı\"", list, StringComparison.Ordinal);
        Assert.Contains($"/admin/Faq/Move/{ids[0]}", list, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("name=\"SortOrder\"", await client.GetStringAsync($"/admin/faq/edit/{ids[0]}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Home_slides_move_up_and_down_and_new_slides_go_last()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var slides = scope.ServiceProvider.GetRequiredService<IHomeSlideService>();
        var ids = new List<int>();
        foreach (var i in new[] { 0, 1, 2 })
        {
            await using var png = new MemoryStream(MultipartForms.PixelPng());
            var created = await slides.CreateAsync(
                new HomeSlideInput { TitleTr = "Başlık " + i, TitleEn = "Title " + i, Link = SlideLink.AllProducts },
                png,
                "pixel.png");
            Assert.True(created.Succeeded, string.Join(" | ", created.Errors.Values));
            ids.Add(created.Id!.Value);
        }

        async Task<List<int>> OrderAsync() => [.. (await slides.ListForAdminAsync()).Select(s => s.Id)];
        var before = await OrderAsync();
        Assert.Equal(ids, before.Where(ids.Contains).ToList());

        Assert.True((await slides.MoveAsync(ids[2], MoveDirection.Up)).Succeeded);
        var after = await OrderAsync();
        Assert.Equal(before.IndexOf(ids[2]) - 1, after.IndexOf(ids[2]));

        Assert.True((await slides.MoveAsync(after[0], MoveDirection.Up)).Succeeded);
        Assert.True((await slides.MoveAsync(after[^1], MoveDirection.Down)).Succeeded);
        Assert.Equal(after, await OrderAsync());
        Assert.True((await slides.MoveAsync(999_999, MoveDirection.Down)).IsNotFound);

        // Kaydetmek (sıra gönderilmeden) yerini korur.
        var item = (await slides.GetAsync(ids[1]))!;
        item.Input.SortOrder = null;
        Assert.True((await slides.UpdateAsync(ids[1], item.Input, null, null)).Succeeded);
        Assert.Equal(after, await OrderAsync());

        var client = await LoggedInAsync();
        var list = await client.GetStringAsync("/admin/homeslides");
        Assert.Contains("aria-label=\"Aşağı taşı\"", list, StringComparison.Ordinal);
        Assert.Contains($"/admin/HomeSlides/Move/{ids[0]}", list, StringComparison.OrdinalIgnoreCase);
        var edit = await client.GetStringAsync($"/admin/homeslides/edit/{ids[0]}");
        Assert.DoesNotContain("name=\"SortOrder\"", edit, StringComparison.Ordinal);
        Assert.Contains("data-slide-link", edit, StringComparison.Ordinal);
    }

    // ---- Kargo bölgeleri

    [Fact]
    public async Task Shipping_page_shows_country_names_with_a_searchable_checkbox_list()
    {
        var client = await LoggedInAsync();
        var html = await client.GetStringAsync("/admin/shipping");

        Assert.Contains("Almanya", html, StringComparison.Ordinal);
        Assert.DoesNotContain("DE, FR", html, StringComparison.Ordinal);
        Assert.Contains("data-filter-input", html, StringComparison.Ordinal);
        Assert.Matches("name=\"countries\" value=\"DE\"[^>]*checked", html);
        // Başka bölgedeki ülke, o bölgenin adıyla soluk (pasif) gelir. Tek ülkeli bölgelerde liste yoktur.
        Assert.Matches("value=\"CA\"[^>]*disabled", html);
        Assert.Contains("(Kanada)", html, StringComparison.Ordinal);
        Assert.Contains("Avrupa: ülkeleri düzenle", html, StringComparison.Ordinal);
        Assert.DoesNotContain("ABD: ülkeleri düzenle", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Zone_countries_are_saved_by_name_and_overlaps_empty_lists_and_the_rest_zone_are_rejected()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var shipping = scope.ServiceProvider.GetRequiredService<IShippingAdminService>();
        var countries = scope.ServiceProvider.GetRequiredService<IShippingZoneCountryService>();
        var zones = await shipping.ListAsync();
        var europe = zones.Single(z => z.Name == "Avrupa");
        var america = zones.Single(z => z.Name == "ABD");
        var rest = zones.Single(z => z.CountryCodes.Count == 0);

        // Başka bölgedeki ülke reddedilir; mesajda ülke ve bölge adı olur.
        var overlap = await countries.SaveCountriesAsync(america.Id, [.. america.CountryCodes, "DE"]);
        Assert.False(overlap.Succeeded);
        Assert.Contains("Almanya", overlap.Errors.Values.Single(), StringComparison.Ordinal);
        Assert.Contains("Avrupa", overlap.Errors.Values.Single(), StringComparison.Ordinal);

        Assert.False((await countries.SaveCountriesAsync(europe.Id, [])).Succeeded);
        Assert.False((await countries.SaveCountriesAsync(europe.Id, ["XX"])).Succeeded);
        Assert.False((await countries.SaveCountriesAsync(rest.Id, ["KZ"])).Succeeded);
        Assert.True((await countries.SaveCountriesAsync(999_999, ["KZ"])).IsNotFound);
        Assert.Equal(europe.CountryCodes, (await shipping.ListAsync()).Single(z => z.Id == europe.Id).CountryCodes);

        // Formdan (ülke adları işaretlenir, kodlar gönderilir): Kazakistan Avrupa'ya eklenir.
        var client = await LoggedInAsync();
        var chosen = new List<KeyValuePair<string, string>> { new("countries", "KZ") };
        chosen.AddRange(europe.CountryCodes.Select(c => new KeyValuePair<string, string>("countries", c)));
        using (var saved = await PostPairsAsync(client, "/admin/shipping", $"/admin/shipping/savecountries/{europe.Id}", chosen))
        {
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

        var updated = (await shipping.ListAsync()).Single(z => z.Id == europe.Id);
        Assert.Contains("KZ", updated.CountryCodes);
        Assert.Equal(europe.CountryCodes.Count + 1, updated.CountryCodes.Count);
        Assert.Contains("kaydedildi", await client.GetStringAsync("/admin/shipping"), StringComparison.Ordinal);

        // Hata: sayfa seçimleri koruyarak yeniden çizilir.
        using var failed = await PostPairsAsync(client, "/admin/shipping", $"/admin/shipping/savecountries/{america.Id}", [new("countries", "DE")]);
        var failedHtml = await failed.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
        Assert.Contains("Almanya zaten", WebUtility.HtmlDecode(failedHtml), StringComparison.Ordinal);
    }

    // ---- Yardımcılar

    private static Dictionary<string, string> ValueFields(string version, int groupId, string labelTr, string labelEn, string swatch, int? valueId = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["Version"] = version,
            ["groupId"] = groupId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["LabelTr"] = labelTr,
            ["LabelEn"] = labelEn,
            ["SwatchHex"] = swatch,
            ["IsAvailable"] = "true",
        };
        if (valueId is { } id)
        {
            fields["valueId"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return fields;
    }

    private static async Task<int> NewProductAsync(IServiceProvider services)
    {
        var categories = services.GetRequiredService<ICategoryAdminService>();
        var products = services.GetRequiredService<IProductAdminService>();
        var categoryId = (await categories.CreateAsync(new CategoryInput { NameTr = "Kategori " + Unique(), NameEn = "Category " + Unique() })).Id!.Value;
        var created = await products.CreateDraftAsync(new ProductCreateInput { CategoryId = categoryId, NameTr = "Ürün " + Unique(), NameEn = "Product " + Unique() });
        Assert.True(created.Succeeded);
        return created.Id!.Value;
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

    private static async Task<HttpResponseMessage> PostPairsAsync(HttpClient client, string formPage, string action, IEnumerable<KeyValuePair<string, string>> fields)
    {
        var all = fields.Append(new KeyValuePair<string, string>("__RequestVerificationToken", await Forms.GetAntiforgeryTokenAsync(client, formPage)));
        using var form = new FormUrlEncodedContent(all);
        return await client.PostAsync(action, form);
    }
}
