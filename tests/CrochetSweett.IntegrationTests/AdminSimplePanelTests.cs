using System.Text.RegularExpressions;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.IntegrationTests.Infrastructure;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Sade panel: Müşteriler ve Ayarlar giriş sayfaları, menüde doğru sekmenin vurgulanması, sade durum adları, satıcı/teknik hazırlık listesi.</summary>
public sealed class AdminSimplePanelTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Customers_hub_links_to_messages_requests_and_reviews_with_waiting_counts()
    {
        var admin = await NotificationProbe.AdminAsync(factory);
        var seed = await StorefrontSeed.ProductAsync(factory);
        await DashboardSeed.AddMessageAsync(factory);
        await DashboardSeed.AddRequestAsync(factory);

        var html = await GetHtmlAsync(admin, "/admin/customers");

        Assert.Contains("<h1>Müşteriler</h1>", html, StringComparison.Ordinal);
        foreach (var href in new[] { "/admin/Messages", "/admin/CustomRequests", "/admin/Reviews" })
        {
            Assert.Contains($"class=\"hub-card\" href=\"{href}\"", html, StringComparison.Ordinal);
        }

        Assert.Matches(@"Mesajlar\s*<span class=""tabs__count"">1<", html);
        Assert.Matches(@"Özel sipariş talepleri\s*<span class=""tabs__count"">1<", html);
        Assert.DoesNotMatch(@"Yorumlar\s*<span class=""tabs__count""", html);
        Assert.True(seed.ProductId > 0);
    }

    [Fact]
    public async Task Settings_hub_has_big_cards_and_a_closed_technical_section()
    {
        var admin = await NotificationProbe.AdminAsync(factory);

        var html = await GetHtmlAsync(admin, "/admin/settings");

        Assert.Contains("<h1>Ayarlar</h1>", html, StringComparison.Ordinal);
        var start = html.IndexOf("<main", StringComparison.Ordinal);
        var tech = html.IndexOf("<details", start, StringComparison.Ordinal);
        Assert.True(tech > start);
        var techTag = html[tech..html.IndexOf('>', tech)];
        Assert.DoesNotContain("open", techTag, StringComparison.Ordinal); // varsayılan kapalı
        var main = html[start..tech];
        foreach (var (href, title) in new[]
        {
            ("/admin/SiteContent", "Mağaza bilgileri"), ("/admin/HomeSlides", "Ana sayfa"), ("/admin/Categories", "Kategoriler"),
            ("/admin/Shipping", "Bölgeler ve kargo"), ("/admin/Faq", "SSS"),
        })
        {
            Assert.Matches($@"class=""hub-card"" href=""{href}"">\s*<span class=""hub-card__title"">{title}<", main);
        }

        var technical = html[tech..];
        Assert.Contains(">Teknik<", technical, StringComparison.Ordinal);
        foreach (var href in new[] { "/admin/Legal", "/admin/Security", "/admin/Emails", "/admin/Activity" })
        {
            Assert.Contains($"href=\"{href}\"", technical, StringComparison.Ordinal);
            Assert.DoesNotContain($"href=\"{href}\"", main, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("/admin/categories", "/admin/Settings")]
    [InlineData("/admin/shipping", "/admin/Settings")]
    [InlineData("/admin/security", "/admin/Settings")]
    [InlineData("/admin/messages", "/admin/Customers")]
    [InlineData("/admin/reviews", "/admin/Customers")]
    [InlineData("/admin/orders", "/admin/Orders")]
    public async Task Sub_pages_highlight_their_own_group_in_both_menus(string page, string expectedHref)
    {
        var admin = await NotificationProbe.AdminAsync(factory);

        var html = await GetHtmlAsync(admin, page);
        var bar = Slice(html, "<nav class=\"admin-tabbar\"", "</nav>");
        var side = Slice(html, "<nav class=\"admin-nav\"", "</nav>");

        foreach (var menu in new[] { bar, side })
        {
            var current = Regex.Matches(menu, "<a [^>]*aria-current=\"page\"[^>]*>");
            Assert.Single(current);
            Assert.Contains($"href=\"{expectedHref}\"", current[0].Value, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Side_menu_has_only_the_five_main_entries()
    {
        var admin = await NotificationProbe.AdminAsync(factory);

        var html = await GetHtmlAsync(admin, "/admin");
        var side = Slice(html, "<nav class=\"admin-nav\"", "</nav>");

        Assert.Equal(5, Regex.Count(side, "<a "));
        foreach (var label in new[] { "Panel", "Siparişler", "Ürünler", "Müşteriler", "Ayarlar" })
        {
            Assert.Contains(label, side, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Product_statuses_use_plain_words()
    {
        var admin = await NotificationProbe.AdminAsync(factory);
        var category = await CatalogSeed.CategoryAsync(factory, "Plain", "Sade");
        var u = Guid.NewGuid().ToString("N")[..8];
        await CatalogSeed.ProductAsync(factory, category, "Hidden " + u, "Gizli Ürün " + u, ProductStatus.Draft);
        await CatalogSeed.ProductAsync(factory, category, "Live " + u, "Satış Ürünü " + u);
        await CatalogSeed.ProductAsync(factory, category, "Gone " + u, "Kalkan Ürün " + u, ProductStatus.Archived);

        var html = await GetHtmlAsync(admin, "/admin/products?query=" + u);

        Assert.Contains("badge--sun\">Gizli</span>", html, StringComparison.Ordinal);
        Assert.Contains("badge--sage\">Satışta</span>", html, StringComparison.Ordinal);
        Assert.Contains("badge--berry\">Kaldırıldı</span>", html, StringComparison.Ordinal);
        Assert.Contains("Gizli (vitrinde görünmez)", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Taslak<", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Yayında<", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Arşivde<", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Readiness_separates_seller_items_from_a_closed_developer_section_and_todo_counts_only_seller_items()
    {
        var admin = await NotificationProbe.AdminAsync(factory);

        var html = await GetHtmlAsync(admin, "/admin");

        var details = html.IndexOf("<details class=\"readiness-tech\"", StringComparison.Ordinal);
        Assert.True(details > 0, "Teknik bölüm yok.");
        Assert.DoesNotContain("open", html[details..html.IndexOf('>', details)], StringComparison.Ordinal);
        Assert.Contains("Yayına alırken yazılımcı yapacak", html, StringComparison.Ordinal);

        var seller = html[html.IndexOf("id=\"readiness\"", StringComparison.Ordinal)..details];
        var technical = html[details..];
        foreach (var title in new[] { "Hakkımızda", "İletişim bilgileri", "Kargo ücretleri", "İki adımlı doğrulama", "Satıştaki ürünler" })
        {
            Assert.Contains(title, seller, StringComparison.Ordinal);
        }

        foreach (var title in new[] { "Ödeme (iyzico)", "Ürün görselleri (Cloudinary)", "Site adresi", "Zamanlanmış bakım", "E-posta bildirimleri" })
        {
            Assert.Contains(title, technical, StringComparison.Ordinal);
            Assert.DoesNotContain(title, seller, StringComparison.Ordinal);
        }

        var missing = Regex.Count(seller, "checklist__item--todo");
        Assert.True(missing > 0);
        Assert.Contains($"Yayına hazırlık listesinde {missing} eksik var", html, StringComparison.Ordinal);
    }

    private static string Slice(string html, string start, string end)
    {
        var from = html.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0, $"{start} bulunamadı.");
        var to = html.IndexOf(end, from, StringComparison.Ordinal);
        return html[from..(to + end.Length)];
    }
}
