using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.OrderSeed;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Ortak veri kurma: saat sabit, her test başında katalog ve siparişler temizlenir (sınıf içi testler sıralı çalışır).</summary>
internal static class HomeShelfWorld
{
    public static readonly DateTimeOffset Now = new(2040, 6, 1, 12, 0, 0, TimeSpan.Zero);

    public static async Task ResetAsync(ClockSiteFactory factory)
    {
        factory.Clock.Now = Now;
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Orders.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
    }

    /// <summary>Ürünü oluşturur ve CreatedAt değerini doğrudan yazar (sıralama testin kontrolünde olsun).</summary>
    public static async Task<CatalogSeed.Item> ProductAsync(
        ClockSiteFactory factory,
        int categoryId,
        string tag,
        DateTimeOffset createdAt,
        ProductStatus status = ProductStatus.Published,
        bool featured = false)
    {
        var item = await CatalogSeed.ProductAsync(factory, categoryId, "Prod-" + tag, "Urun-" + tag, status, featured);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Products
            .Where(p => p.Id == item.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, createdAt));
        return item;
    }

    /// <summary>Aynı gün sırasıyla (eskiden yeniye) <paramref name="count"/> yayında ürün; son oluşturulan en yeni.</summary>
    public static async Task<List<CatalogSeed.Item>> ProductsAsync(ClockSiteFactory factory, int categoryId, string tag, int count)
    {
        var list = new List<CatalogSeed.Item>();
        for (var i = 0; i < count; i++)
        {
            list.Add(await ProductAsync(factory, categoryId, $"{tag}-P{i:00}", Now.AddDays(-30).AddHours(i)));
        }

        return list;
    }

    /// <summary>Verilen durumda, <paramref name="daysAgo"/> gün önce oluşturulmuş sipariş (CreatedAt doğrudan yazılır).</summary>
    public static async Task SellAsync(ClockSiteFactory factory, OrderStatus status, double daysAgo, params (int ProductId, int Quantity)[] lines)
    {
        var createdAt = Now.AddDays(-daysAgo);
        var placed = await PlaceAsync(
            factory,
            createdAt,
            status,
            Currency.USD,
            [.. lines.Select(l => new LineSpec(l.ProductId, "satır", l.Quantity, 40m))]);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders
            .Where(o => o.Id == placed.OrderId)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, createdAt));
    }
}

/// <summary>IProductCatalog.GetHomeShelfAsync: en çok satanlar / en yeniler kuralları.</summary>
public sealed class HomeShelfTests(ClockSiteFactory factory) : IClassFixture<ClockSiteFactory>
{
    private static string Tag() => Guid.NewGuid().ToString("N")[..6];

    private async Task<HomeShelf> ShelfAsync(IReadOnlyCollection<int>? exclude = null, int take = 4, string culture = "en")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IProductCatalog>()
            .GetHomeShelfAsync(culture, Currency.USD, exclude ?? [], take);
    }

    [Fact]
    public async Task Bestsellers_are_ranked_by_units_sold_not_by_order_count_and_ties_go_to_the_smaller_id()
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        var p = await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 4);
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 5, (p[1].Id, 5)); // tek siparişte 5 adet
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Shipped, 4, (p[3].Id, 1));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Delivered, 3, (p[3].Id, 1));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.InProduction, 2, (p[3].Id, 1), (p[2].Id, 2));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 1, (p[0].Id, 2));

        var shelf = await ShelfAsync();

        Assert.Equal(HomeShelfKind.Bestsellers, shelf.Kind);
        // p1 = 5, p3 = 3 (üç ayrı sipariş), p0 = p2 = 2 (eşitlikte küçük kimlik önce).
        Assert.Equal([p[1].Id, p[3].Id, p[0].Id, p[2].Id], shelf.Products.Select(x => x.Id));
    }

    [Fact]
    public async Task Names_follow_the_requested_language()
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        var p = await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 3);
        foreach (var item in p)
        {
            await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 2, (item.Id, 1));
        }

        var en = await ShelfAsync(culture: "en");
        var tr = await ShelfAsync(culture: "tr");

        Assert.All(en.Products, x => Assert.StartsWith("Prod-", x.Name, StringComparison.Ordinal));
        Assert.All(tr.Products, x => Assert.StartsWith("Urun-", x.Name, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(OrderStatus.PendingPayment)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Refunded)]
    public async Task Orders_that_are_not_a_completed_sale_do_not_count(OrderStatus status)
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        var p = await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 4);
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 5, (p[0].Id, 1));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 5, (p[1].Id, 1));
        await HomeShelfWorld.SellAsync(factory, status, 5, (p[2].Id, 50)); // çok adetli ama sayılmaz

        var shelf = await ShelfAsync();

        // Satılan ürün sayısı 2 (< 3): en yeniler gösterilir, p2 satış nedeniyle öne çıkmaz.
        Assert.Equal(HomeShelfKind.NewArrivals, shelf.Kind);
        Assert.Equal([p[3].Id, p[2].Id, p[1].Id, p[0].Id], shelf.Products.Select(x => x.Id));
    }

    [Fact]
    public async Task A_sale_of_the_third_product_inside_ninety_days_makes_it_a_bestseller_list_and_one_outside_does_not()
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        var p = await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 4);
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 10, (p[0].Id, 3));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 10, (p[1].Id, 2));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 91, (p[2].Id, 40));

        var outside = await ShelfAsync();

        Assert.Equal(HomeShelfKind.NewArrivals, outside.Kind);
        Assert.Equal(4, outside.Products.Count);

        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 89, (p[2].Id, 1));

        var inside = await ShelfAsync();

        Assert.Equal(HomeShelfKind.Bestsellers, inside.Kind);
        // 91 günlük 40 adet sayılmaz: p2 yalnızca 1 adetle sonda.
        Assert.Equal([p[0].Id, p[1].Id, p[2].Id], inside.Products.Select(x => x.Id));
    }

    [Fact]
    public async Task Unpublished_products_and_products_in_hidden_categories_are_neither_counted_nor_shown()
    {
        await HomeShelfWorld.ResetAsync(factory);
        var tag = Tag();
        var open = await CatalogSeed.CategoryAsync(factory, "Open " + tag, "Acik " + tag);
        var hidden = await CatalogSeed.CategoryAsync(factory, "Shut " + tag, "Kapali " + tag, visible: false);
        var live = await HomeShelfWorld.ProductsAsync(factory, open, tag, 2);
        var draft = await HomeShelfWorld.ProductAsync(factory, open, tag + "-draft", HomeShelfWorld.Now.AddDays(-1), ProductStatus.Draft);
        var archived = await HomeShelfWorld.ProductAsync(factory, open, tag + "-arch", HomeShelfWorld.Now.AddDays(-1), ProductStatus.Archived);
        var inHidden = await HomeShelfWorld.ProductAsync(factory, hidden, tag + "-hid", HomeShelfWorld.Now.AddDays(-1));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 3, (live[0].Id, 1), (live[1].Id, 1));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 3, (draft.Id, 30), (archived.Id, 30), (inHidden.Id, 30));

        // Yalnızca 2 geçerli satılan ürün var (3'ü yayında olmayan): eşik tutmaz, en yeniler gelir.
        var shelf = await ShelfAsync();

        Assert.Equal(HomeShelfKind.NewArrivals, shelf.Kind);
        Assert.Equal(2, shelf.Products.Count);
        Assert.DoesNotContain(shelf.Products, x => x.Id == draft.Id || x.Id == archived.Id || x.Id == inHidden.Id);

        var third = await HomeShelfWorld.ProductAsync(factory, open, tag + "-third", HomeShelfWorld.Now.AddDays(-2));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 3, (third.Id, 1));

        var bestsellers = await ShelfAsync();

        Assert.Equal(HomeShelfKind.Bestsellers, bestsellers.Kind);
        Assert.Equal(3, bestsellers.Products.Count);
        Assert.DoesNotContain(bestsellers.Products, x => x.Id == draft.Id || x.Id == archived.Id || x.Id == inHidden.Id);
    }

    [Fact]
    public async Task Exclude_ids_are_left_out_of_the_list_but_still_count_toward_the_three_product_threshold()
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        var p = await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 5);
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 2, (p[0].Id, 9));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 2, (p[1].Id, 8));
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 2, (p[2].Id, 7));

        var shelf = await ShelfAsync([p[0].Id]);

        // Satılan ürün sayısı 3 (dışlanan dahil) => Bestsellers; liste dışlananı içermez.
        Assert.Equal(HomeShelfKind.Bestsellers, shelf.Kind);
        Assert.Equal([p[1].Id, p[2].Id], shelf.Products.Select(x => x.Id));

        var tooFew = await ShelfAsync([p[0].Id, p[1].Id]);

        // Geriye 1 ürün kalır (< 2): sıra hiç gösterilmez.
        Assert.Empty(tooFew.Products);
    }

    [Fact]
    public async Task Without_enough_sales_the_newest_products_are_listed_by_created_date_without_excluded_ones()
    {
        await HomeShelfWorld.ResetAsync(factory);
        var tag = Tag();
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + tag, "Kat " + tag);
        var now = HomeShelfWorld.Now;
        // Kimlik sırası tarih sırasının tersi: sıralama Id'ye değil CreatedAt'e bakmalı.
        var oldest = await HomeShelfWorld.ProductAsync(factory, category, tag + "-a", now.AddDays(-9));
        var newest = await HomeShelfWorld.ProductAsync(factory, category, tag + "-b", now.AddDays(-1));
        var middle = await HomeShelfWorld.ProductAsync(factory, category, tag + "-c", now.AddDays(-5));
        var excluded = await HomeShelfWorld.ProductAsync(factory, category, tag + "-d", now);
        await HomeShelfWorld.ProductAsync(factory, category, tag + "-e", now, ProductStatus.Draft);

        var all = await ShelfAsync([excluded.Id]);

        Assert.Equal(HomeShelfKind.NewArrivals, all.Kind);
        Assert.Equal([newest.Id, middle.Id, oldest.Id], all.Products.Select(x => x.Id));

        // İki satılan ürün eşiği tutturmaz.
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 2, (oldest.Id, 5), (middle.Id, 5));
        var stillNewest = await ShelfAsync([excluded.Id]);

        Assert.Equal(HomeShelfKind.NewArrivals, stillNewest.Kind);
        Assert.Equal([newest.Id, middle.Id, oldest.Id], stillNewest.Products.Select(x => x.Id));
    }

    [Fact]
    public async Task Fewer_than_two_products_to_show_gives_an_empty_shelf()
    {
        await HomeShelfWorld.ResetAsync(factory);
        Assert.Empty((await ShelfAsync()).Products);

        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        var p = await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 2);

        Assert.Equal(2, (await ShelfAsync()).Products.Count);
        Assert.Empty((await ShelfAsync([p[0].Id])).Products);
        Assert.Empty((await ShelfAsync([p[0].Id, p[1].Id])).Products);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    public async Task Take_limits_the_newest_list(int take, int expected)
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 6);

        var shelf = await ShelfAsync(take: take);

        // take = 1 iken tek ürün kalır; en az 2 ürün koşulu sağlanmadığı için sıra boş döner.
        Assert.Equal(expected, shelf.Products.Count);
    }

    [Fact]
    public async Task Take_limits_the_bestseller_list()
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        var p = await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 6);
        for (var i = 0; i < 5; i++)
        {
            await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 2, (p[i].Id, 10 - i));
        }

        var shelf = await ShelfAsync(take: 3);

        Assert.Equal(HomeShelfKind.Bestsellers, shelf.Kind);
        Assert.Equal([p[0].Id, p[1].Id, p[2].Id], shelf.Products.Select(x => x.Id));
    }
}

/// <summary>Ana sayfadaki ikinci ürün sırası: başlık, ilk satırla çakışmama ve az üründe hiç çıkmama.</summary>
public sealed class HomeShelfPageTests(ClockSiteFactory factory) : IClassFixture<ClockSiteFactory>
{
    private static string Tag() => Guid.NewGuid().ToString("N")[..6];

    private static string Section(string html, string titleId)
    {
        var start = html.IndexOf($"aria-labelledby=\"{titleId}\"", StringComparison.Ordinal);
        if (start < 0)
        {
            return string.Empty;
        }

        var end = html.IndexOf("</section>", start, StringComparison.Ordinal);
        return html[start..end];
    }

    private static string NameOf(CatalogSeed.Item item, string culture) => culture == "tr" ? item.NameTr : item.NameEn;

    [Theory]
    [InlineData("en", "Our picks", "Fresh off the hook")]
    [InlineData("tr", "Seçtiklerimiz", "Yeni tığdan çıkanlar")]
    public async Task Without_enough_sales_the_second_row_shows_the_oldest_products_left_over_from_the_first(string culture, string firstTitle, string shelfTitle)
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        var p = await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 10);

        var html = await GetHtmlAsync(factory.CreateBrowser(), "/" + culture);

        var first = Section(html, "featured-title");
        var second = Section(html, "shelf-title");
        Assert.Contains(firstTitle, first, StringComparison.Ordinal);
        Assert.Contains(shelfTitle, second, StringComparison.Ordinal);
        // İlk satır en yeni 8 ürün, ikinci sıra kalan en eski 2; hiçbiri tekrar etmez.
        foreach (var item in p.Skip(2))
        {
            Assert.Contains(NameOf(item, culture), first, StringComparison.Ordinal);
            Assert.DoesNotContain(NameOf(item, culture), second, StringComparison.Ordinal);
        }

        foreach (var item in p.Take(2))
        {
            Assert.Contains(NameOf(item, culture), second, StringComparison.Ordinal);
            Assert.DoesNotContain(NameOf(item, culture), first, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("en", "Most loved")]
    [InlineData("tr", "En çok sevilenler")]
    public async Task With_three_sold_products_the_second_row_is_the_bestsellers_without_repeating_the_first_row(string culture, string shelfTitle)
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        var p = await HomeShelfWorld.ProductsAsync(factory, category, Tag(), 10);
        await HomeShelfWorld.SellAsync(factory, OrderStatus.Paid, 4, (p[0].Id, 3), (p[1].Id, 2), (p[9].Id, 9)); // p9 ilk satırda

        var html = await GetHtmlAsync(factory.CreateBrowser(), "/" + culture);

        var first = Section(html, "featured-title");
        var second = Section(html, "shelf-title");
        Assert.Contains(shelfTitle, second, StringComparison.Ordinal);
        Assert.DoesNotContain("Fresh off the hook", second, StringComparison.Ordinal);
        Assert.Contains(NameOf(p[0], culture), second, StringComparison.Ordinal);
        Assert.Contains(NameOf(p[1], culture), second, StringComparison.Ordinal);
        Assert.DoesNotContain(NameOf(p[9], culture), second, StringComparison.Ordinal);
        Assert.Contains(NameOf(p[9], culture), first, StringComparison.Ordinal);
        Assert.DoesNotContain(NameOf(p[0], culture), first, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Products_marked_as_featured_fill_the_first_row_and_are_not_repeated_in_the_second()
    {
        await HomeShelfWorld.ResetAsync(factory);
        var tag = Tag();
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + tag, "Kat " + tag);
        var now = HomeShelfWorld.Now;
        var items = new List<CatalogSeed.Item>();
        for (var i = 0; i < 10; i++)
        {
            items.Add(await HomeShelfWorld.ProductAsync(factory, category, $"{tag}-P{i:00}", now.AddDays(-30).AddHours(i), featured: i < 2));
        }

        var html = await GetHtmlAsync(factory.CreateBrowser(), "/en");

        var first = Section(html, "featured-title");
        var second = Section(html, "shelf-title");
        // İlk satır: 2 öne çıkan (en eski) + en yeni 6 (P09..P04); ikinci sıra: P03, P02.
        foreach (var i in new[] { 0, 1, 4, 5, 6, 7, 8, 9 })
        {
            Assert.Contains(items[i].NameEn, first, StringComparison.Ordinal);
            Assert.DoesNotContain(items[i].NameEn, second, StringComparison.Ordinal);
        }

        foreach (var i in new[] { 2, 3 })
        {
            Assert.Contains(items[i].NameEn, second, StringComparison.Ordinal);
            Assert.DoesNotContain(items[i].NameEn, first, StringComparison.Ordinal);
        }

        Assert.Contains("Fresh off the hook", second, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(9)]
    public async Task With_few_products_everything_is_in_the_first_row_and_there_is_no_second_row(int count)
    {
        await HomeShelfWorld.ResetAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Cat " + Tag(), "Kat " + Tag());
        await HomeShelfWorld.ProductsAsync(factory, category, Tag(), count);
        var browser = factory.CreateBrowser();

        foreach (var culture in new[] { "en", "tr" })
        {
            var html = await GetHtmlAsync(browser, "/" + culture);

            Assert.DoesNotContain("id=\"shelf-title\"", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Fresh off the hook", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Most loved", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Yeni tığdan çıkanlar", html, StringComparison.Ordinal);
            Assert.DoesNotContain("En çok sevilenler", html, StringComparison.Ordinal);
        }
    }
}
