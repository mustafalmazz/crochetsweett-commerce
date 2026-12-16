using System.Text.RegularExpressions;
using CrochetSweett.Application.Activity;
using CrochetSweett.Application.Maintenance;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ActivityProbe;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Telefon alt menüsü: sekmeler, rozetler, "Daha fazla" paneli ve giriş sayfasında görünmemesi.</summary>
public sealed class AdminMobileNavTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private static readonly string[] MoreLinks =
    [
        "/admin/Messages", "/admin/CustomRequests", "/admin/Reviews",
        "/admin/Categories", "/admin/Shipping",
        "/admin/SiteContent", "/admin/HomeSlides", "/admin/Faq", "/admin/Legal", "/admin/Emails", "/admin/Security", "/admin/Activity",
    ];

    [Fact]
    public async Task Login_page_has_no_bottom_menu()
    {
        var html = await GetHtmlAsync(factory.CreateBrowser(), "/admin/account/login");

        Assert.DoesNotContain("admin-tabbar", html, StringComparison.Ordinal);
        Assert.DoesNotContain("admin-more", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bottom_menu_has_five_tabs_and_marks_the_open_page()
    {
        var admin = await NotificationProbe.AdminAsync(factory);

        var html = await GetHtmlAsync(admin, "/admin/orders");
        var bar = Section(html, "<nav class=\"admin-tabbar\"", "</nav>");

        foreach (var label in new[] { "Panel", "Siparişler", "Ürünler", "Müşteriler", "Ayarlar" })
        {
            Assert.Contains($"<span class=\"admin-tabbar__label\">{label}</span>", bar, StringComparison.Ordinal);
        }

        Assert.Equal(5, Regex.Count(bar, "class=\"admin-tabbar__item"));
        foreach (var href in new[] { "/admin", "/admin/Orders", "/admin/Products", "/admin/Customers", "/admin/Settings" })
        {
            Assert.Contains($"href=\"{href}\"", bar, StringComparison.Ordinal);
        }

        // Sadece açık sayfanın sekmesi aria-current="page" taşır.
        var current = Regex.Matches(bar, "aria-current=\"page\"");
        Assert.Single(current);
        Assert.Contains("/admin/Orders", Regex.Match(bar, "<a [^>]*aria-current=\"page\"[^>]*>").Value, StringComparison.Ordinal);
        // "Daha fazla" paneli artık üst başlıktaki menü düğmesinden açılır.
        Assert.DoesNotContain("data-more-open", bar, StringComparison.Ordinal);
        Assert.Contains("data-more-open", Section(html, "<header class=\"admin-top\"", "</header>"), StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task More_panel_lists_every_remaining_page_with_site_link_and_logout()
    {
        var admin = await NotificationProbe.AdminAsync(factory);

        var html = await GetHtmlAsync(admin, "/admin");
        var panel = Section(html, "<dialog id=\"admin-more\"", "</dialog>");

        foreach (var href in MoreLinks)
        {
            Assert.Contains($"href=\"{href}\"", panel, StringComparison.Ordinal);
        }

        foreach (var group in new[] { ">Müşteriler<", ">Ayarlar<", ">Teknik<" })
        {
            Assert.Contains(group, panel, StringComparison.Ordinal);
        }

        Assert.Contains("Siteyi aç ↗", panel, StringComparison.Ordinal);
        Assert.Contains("Çıkış yap", panel, StringComparison.Ordinal);
        Assert.Matches("<form[^>]*action=\"/admin/Account/Logout\"", panel);
        Assert.Contains("name=\"__RequestVerificationToken\"", panel, StringComparison.Ordinal);
        Assert.Contains("data-more-close", panel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Badges_show_only_for_waiting_work_and_disappear_at_zero()
    {
        var admin = await NotificationProbe.AdminAsync(factory);
        var before = await GetHtmlAsync(admin, "/admin");
        Assert.DoesNotContain("admin-tabbar__badge", before, StringComparison.Ordinal);

        var seed = await StorefrontSeed.ProductAsync(factory);
        await OrderSeed.PlaceAsync(factory, DateTimeOffset.UtcNow, OrderStatus.Paid, Currency.USD, new OrderSeed.LineSpec(seed.ProductId, "x", 1, 20m));
        await DashboardSeed.AddMessageAsync(factory);
        await DashboardSeed.AddRequestAsync(factory);

        var html = await GetHtmlAsync(admin, "/admin/faq");
        var bar = Section(html, "<nav class=\"admin-tabbar\"", "</nav>");
        var panel = Section(html, "<dialog id=\"admin-more\"", "</dialog>");

        Assert.Matches(@"href=""/admin/Orders""[\s\S]*?admin-tabbar__badge"">1<span class=""visually-hidden""> bekleyen</span></span>[\s\S]*?Siparişler", bar);
        // Müşteriler rozeti: 1 mesaj + 1 özel sipariş talebi.
        Assert.Matches(@"href=""/admin/Customers""[\s\S]*?admin-tabbar__badge"">2<span class=""visually-hidden""> bekleyen</span></span>[\s\S]*?Müşteriler", bar);
        Assert.Equal(2, Regex.Count(bar, "admin-tabbar__badge")); // Panel, Ürünler ve Ayarlar rozetsiz
        Assert.Matches(@"Özel siparişler\s*<span class=""admin-nav__badge"">1<", panel);
        Assert.DoesNotMatch(@"Yorumlar\s*<span class=""admin-nav__badge""", panel); // onay bekleyen yorum yok: rozet yok
    }

    private static string Section(string html, string start, string end)
    {
        var from = html.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0, $"{start} bulunamadı.");
        var to = html.IndexOf(end, from, StringComparison.Ordinal);
        Assert.True(to > from, $"{end} bulunamadı.");
        return html[from..(to + end.Length)];
    }
}

/// <summary>Panel "Yapılacaklar": sadece sayısı sıfırdan büyük işler görünür ve her satır ilgili ekrana gider.</summary>
public sealed class AdminDashboardTodoTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Todo_rows_appear_only_when_there_is_work_and_link_to_the_right_screen()
    {
        var admin = await NotificationProbe.AdminAsync(factory);

        // Boş veritabanı: sadece yayına hazırlık eksikleri var (test sitesi yayına hazır değil).
        var empty = await GetHtmlAsync(admin, "/admin");
        var emptyTodo = TodoOf(empty);
        Assert.Contains("Yapılacaklar", empty, StringComparison.Ordinal);
        Assert.DoesNotContain("sipariş hazırlanacak", emptyTodo, StringComparison.Ordinal);
        Assert.DoesNotContain("mesaj yanıt bekliyor", emptyTodo, StringComparison.Ordinal);
        Assert.DoesNotContain("özel sipariş talebi", emptyTodo, StringComparison.Ordinal);
        Assert.DoesNotContain("yorum onayınızı bekliyor", emptyTodo, StringComparison.Ordinal);
        Assert.DoesNotContain("sorun kaydedildi", emptyTodo, StringComparison.Ordinal);
        Assert.Matches(@"href=""#readiness""[\s\S]*?Yayına hazırlık listesinde [1-9]\d* eksik var", emptyTodo);
        Assert.Contains("id=\"readiness\"", empty, StringComparison.Ordinal);
        Assert.DoesNotContain("Her şey yolunda", empty, StringComparison.Ordinal);

        var seed = await StorefrontSeed.ProductAsync(factory);
        var placed = await OrderSeed.PlaceAsync(factory, DateTimeOffset.UtcNow, OrderStatus.Paid, Currency.USD, new OrderSeed.LineSpec(seed.ProductId, "x", 1, 20m));
        await OrderSeed.PlaceAsync(factory, DateTimeOffset.UtcNow, OrderStatus.Paid, Currency.USD, new OrderSeed.LineSpec(seed.ProductId, "y", 1, 20m));
        await DashboardSeed.AddMessageAsync(factory);
        await DashboardSeed.AddRequestAsync(factory);
        await DashboardSeed.AddReviewAsync(factory, seed.ProductId, placed.OrderId, placed.LineIds[0]);
        await LogOf(factory).WriteAsync(new ActivityEntry(ActivityCategory.System, ActivityLevel.Error, "Yapılacaklar denemesi") { Subject = "todo-" + Guid.NewGuid().ToString("N")[..8] });

        var html = await GetHtmlAsync(admin, "/admin");
        var todo = TodoOf(html);

        Assert.Matches(@"href=""/admin/Orders\?filter=ToPrepare""[\s\S]*?2 sipariş hazırlanacak", todo);
        Assert.Matches(@"href=""/admin/Messages""[\s\S]*?1 mesaj yanıt bekliyor", todo);
        Assert.Matches(@"href=""/admin/CustomRequests""[\s\S]*?1 yeni özel sipariş talebi var", todo);
        Assert.Matches(@"href=""/admin/Reviews""[\s\S]*?1 yorum onayınızı bekliyor", todo);
        Assert.Matches(@"href=""/admin/Activity\?problems=true""[\s\S]*?Son 7 günde 1 sorun kaydedildi", todo);
        Assert.Matches(@"href=""#readiness""[\s\S]*?Yayına hazırlık listesinde", todo);
        Assert.DoesNotContain("Her şey yolunda", html, StringComparison.Ordinal);
        Assert.DoesNotContain("alert--info", html, StringComparison.Ordinal); // eski ayrı uyarı kutusu kalktı
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);

        // Yapılacaklar, "Hoş geldiniz" başlığının hemen altında; satış ve hazırlık bölümleri aşağıda kalır.
        Assert.True(html.IndexOf("Hoş geldiniz", StringComparison.Ordinal) < html.IndexOf("id=\"todo-title\"", StringComparison.Ordinal));
        Assert.True(html.IndexOf("id=\"todo-title\"", StringComparison.Ordinal) < html.IndexOf("id=\"readiness\"", StringComparison.Ordinal));
        Assert.Contains("Satışlar", html, StringComparison.Ordinal);
    }

    private static string TodoOf(string html)
    {
        var from = html.IndexOf("aria-labelledby=\"todo-title\"", StringComparison.Ordinal);
        Assert.True(from >= 0, "Yapılacaklar bölümü yok.");
        var to = html.IndexOf("</section>", from, StringComparison.Ordinal);
        return html[from..to];
    }
}

/// <summary>Yayına hazır, bekleyen işi olmayan site: "Her şey yolunda" durumu. Kendi veritabanı vardır.</summary>
public sealed class AdminDashboardTodoEmptyTests(AllReadySiteFactory ready) : IClassFixture<AllReadySiteFactory>
{
    [Fact]
    public async Task Calm_message_replaces_the_list_when_nothing_is_waiting()
    {
        var admin = await NotificationProbe.AdminAsync(ready);
        await using (var scope = ready.Services.CreateAsyncScope())
        {
            // İki adımlı doğrulama açık sayılsın (güvenlik damgası değişmesin diye doğrudan sütun).
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.TwoFactorEnabled, true));
        }

        var html = await GetHtmlAsync(admin, "/admin");

        Assert.Contains("Her şey yolunda", html, StringComparison.Ordinal);
        Assert.Contains("Bekleyen iş yok.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("todo__row", html, StringComparison.Ordinal);
        Assert.DoesNotContain("🌿", html, StringComparison.Ordinal);
        // Satıcı maddeleri tamam: hazırlık listesi (teknik maddeler dahil) panelden kalkar.
        Assert.DoesNotContain("id=\"readiness\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Yayına hazırlık", html, StringComparison.Ordinal);
    }
}

/// <summary>Yayına hazırlık listesinin tamamı yeşil olan site (sahte hazırlık raporu + site adresi ayarı).</summary>
public sealed class AllReadySiteFactory : SiteFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.ConfigureWebHost(builder);
        builder.UseSetting("Site:PublicBaseUrl", "https://shop.test");
    }

    protected override void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<ISiteReadiness>(new ReadyReadiness());

    private sealed class ReadyReadiness : ISiteReadiness
    {
        public Task<ReadinessReport> CheckAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ReadinessReport(true, true, true, [], [], 1) { HasAbout = true, HasContact = true, EmailLive = true, HasSellerEmail = true });
    }
}

internal static class DashboardSeed
{
    public static async Task AddMessageAsync(SiteFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ContactMessages.Add(ContactMessage.Create("Ayşe", "ayse@example.com", null, "Merhaba, siparişim nerede?", "tr", DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
    }

    public static async Task AddRequestAsync(SiteFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.CustomRequests.Add(CustomRequest.Create(
            new CustomRequestDraft("Can Yılmaz", "can@example.com", "+49 151 1234 5678", null, null, "Mavi bir bebek battaniyesi istiyorum.", "Mavi, beyaz", "80x100 cm", null, null, "DE", "tr"),
            [],
            DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
    }

    public static async Task AddReviewAsync(SiteFactory factory, int productId, int orderId, int lineId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ProductReviews.Add(ProductReview.Create(productId, orderId, lineId, 4, "Ada", "Harika çanta, çok sağlam.", "DE", "en", []));
        await db.SaveChangesAsync();
    }
}
