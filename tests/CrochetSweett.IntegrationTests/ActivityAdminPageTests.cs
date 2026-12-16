using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Activity;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ActivityProbe;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>"Kayıtlar" ekranı: erişim, filtreler, sayfalama, bozuk adresler, kaçırma ve bağlantılar.</summary>
public sealed partial class ActivityAdminPageTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Anonymous_visitor_is_redirected_to_login()
    {
        using var response = await factory.CreateBrowser().GetAsync("/admin/Activity");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/account/login", response.Headers.Location?.OriginalString, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Category_filter_keeps_only_that_category()
    {
        var id = Unique();
        await WriteAsync(ActivityCategory.Order, ActivityLevel.Info, "Sipariş olayı", "siparis-" + id);
        await WriteAsync(ActivityCategory.Catalog, ActivityLevel.Info, "Ürün olayı", "urun-" + id);
        var admin = await NotificationProbe.AdminAsync(factory);

        var all = await GetHtmlAsync(admin, $"/admin/Activity?query={id}");
        var orders = await GetHtmlAsync(admin, $"/admin/Activity?query={id}&category=Order");

        Assert.Contains("siparis-" + id, all, StringComparison.Ordinal);
        Assert.Contains("urun-" + id, all, StringComparison.Ordinal);
        Assert.Contains("siparis-" + id, orders, StringComparison.Ordinal);
        Assert.DoesNotContain("urun-" + id, orders, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Problems_filter_hides_info_and_shows_warnings_and_errors()
    {
        var id = Unique();
        await WriteAsync(ActivityCategory.System, ActivityLevel.Info, "Bilgi", "bilgi-" + id);
        await WriteAsync(ActivityCategory.System, ActivityLevel.Warning, "Uyarı", "uyari-" + id);
        await WriteAsync(ActivityCategory.System, ActivityLevel.Error, "Hata", "hata-" + id);
        var admin = await NotificationProbe.AdminAsync(factory);

        var html = await GetHtmlAsync(admin, $"/admin/Activity?query={id}&problems=true");

        Assert.DoesNotContain("bilgi-" + id, html, StringComparison.Ordinal);
        Assert.Contains("uyari-" + id, html, StringComparison.Ordinal);
        Assert.Contains("hata-" + id, html, StringComparison.Ordinal);
        Assert.Contains("Dikkat", html, StringComparison.Ordinal);
        Assert.Contains("Sorun", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_search_matches_subject_actor_and_changed_values_but_nothing_else()
    {
        var id = Unique();
        await WriteAsync(ActivityCategory.Catalog, ActivityLevel.Info, "Birinci", "konu-" + id);
        await factory.Services.GetRequiredService<IActivityLog>().WriteAsync(new ActivityEntry(ActivityCategory.Catalog, ActivityLevel.Info, "İkinci")
        {
            Subject = "baska-" + id,
            Actor = "kisi-" + id + "@example.com",
            Changes = [new ActivityChange("Alan", "eski", "degeri-" + id)],
        });
        var admin = await NotificationProbe.AdminAsync(factory);

        var bySubject = await GetHtmlAsync(admin, $"/admin/Activity?query=konu-{id}");
        var byActor = await GetHtmlAsync(admin, $"/admin/Activity?query=kisi-{id}");
        var byChange = await GetHtmlAsync(admin, $"/admin/Activity?query=degeri-{id}");
        var none = await GetHtmlAsync(admin, $"/admin/Activity?query=yok-{id}");

        Assert.Contains("konu-" + id, bySubject, StringComparison.Ordinal);
        Assert.DoesNotContain("baska-" + id, bySubject, StringComparison.Ordinal);
        Assert.Contains("baska-" + id, byActor, StringComparison.Ordinal);
        Assert.Contains("baska-" + id, byChange, StringComparison.Ordinal);
        Assert.DoesNotContain("konu-" + id, byChange, StringComparison.Ordinal);
        Assert.Contains("Bu filtreye uyan kayıt yok.", none, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Date_range_uses_turkish_days_so_21_utc_belongs_to_the_next_day()
    {
        var id = Unique();
        var utc = TimeSpan.Zero;
        (string Subject, DateTimeOffset At)[] records =
        [
            ("gun10-" + id, new DateTimeOffset(2026, 3, 10, 20, 59, 59, utc)), // Türkiye 10 Mart 23:59:59
            ("gun11a-" + id, new DateTimeOffset(2026, 3, 10, 21, 0, 0, utc)),  // Türkiye 11 Mart 00:00:00
            ("gun11b-" + id, new DateTimeOffset(2026, 3, 11, 20, 59, 59, utc)), // Türkiye 11 Mart 23:59:59
            ("gun12-" + id, new DateTimeOffset(2026, 3, 11, 21, 0, 0, utc)),   // Türkiye 12 Mart 00:00:00
        ];
        foreach (var (subject, at) in records)
        {
            await WriteAsync(ActivityCategory.System, ActivityLevel.Info, "Zamanlı kayıt", subject);
            await SetTimeAsync(factory, subject, at);
        }

        var admin = await NotificationProbe.AdminAsync(factory);

        var day11 = await GetHtmlAsync(admin, $"/admin/Activity?query={id}&from=2026-03-11&to=2026-03-11");
        Assert.Contains("gun11a-" + id, day11, StringComparison.Ordinal);
        Assert.Contains("gun11b-" + id, day11, StringComparison.Ordinal);
        Assert.DoesNotContain("gun10-" + id, day11, StringComparison.Ordinal);
        Assert.DoesNotContain("gun12-" + id, day11, StringComparison.Ordinal);

        var upTo10 = await GetHtmlAsync(admin, $"/admin/Activity?query={id}&to=2026-03-10");
        Assert.Contains("gun10-" + id, upTo10, StringComparison.Ordinal);
        Assert.DoesNotContain("gun11a-" + id, upTo10, StringComparison.Ordinal);

        var from12 = await GetHtmlAsync(admin, $"/admin/Activity?query={id}&from=2026-03-12");
        Assert.Contains("gun12-" + id, from12, StringComparison.Ordinal);
        Assert.DoesNotContain("gun11b-" + id, from12, StringComparison.Ordinal);

        var wide = await GetHtmlAsync(admin, $"/admin/Activity?query={id}&from=2026-03-01&to=2026-03-31");
        foreach (var (subject, _) in records)
        {
            Assert.Contains(subject, wide, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Paging_shows_fifty_per_page_and_the_older_link_keeps_the_filters()
    {
        var id = Unique();
        for (var i = 0; i < 55; i++)
        {
            await WriteAsync(ActivityCategory.System, ActivityLevel.Warning, "Sayfalama denemesi", $"{id}-{i}");
        }

        var admin = await NotificationProbe.AdminAsync(factory);
        var url = $"/admin/Activity?query={id}&category=System&problems=true";

        using var firstResponse = await admin.GetAsync(url);
        var first = await firstResponse.Content.ReadAsStringAsync();
        Assert.Equal(50, first.Split("activity__row").Length - 1);
        Assert.DoesNotContain("rel=\"prev\"", first, StringComparison.Ordinal);

        var tag = NextLinkRegex().Match(first);
        Assert.True(tag.Success, "\"Daha eski\" bağlantısı yok.");
        var href = WebUtility.HtmlDecode(HrefRegex().Match(tag.Value).Groups["href"].Value);
        Assert.Contains("page=2", href, StringComparison.Ordinal);
        Assert.Contains("category=System", href, StringComparison.Ordinal);
        Assert.Contains("problems=true", href, StringComparison.Ordinal);
        Assert.Contains("query=" + id, href, StringComparison.Ordinal);

        using var secondResponse = await admin.GetAsync(href);
        var second = await secondResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        Assert.Equal(5, second.Split("activity__row").Length - 1);
        Assert.Contains("rel=\"prev\"", second, StringComparison.Ordinal);
        Assert.DoesNotContain("rel=\"next\"", second, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("category=bozuk")]
    [InlineData("from=abc")]
    [InlineData("to=2026-13-45")]
    [InlineData("page=-5")]
    [InlineData("page=0")]
    [InlineData("page=abc")]
    [InlineData("page=99999999999")]
    [InlineData("problems=belki")]
    [InlineData("from=0001-01-01&to=9999-12-31")]
    [InlineData("query=%00%27%3B--")]
    public async Task Broken_query_strings_still_render_the_list(string query)
    {
        var admin = await NotificationProbe.AdminAsync(factory);

        using var response = await admin.GetAsync("/admin/Activity?" + query);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<h1>Kayıtlar</h1>", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Html_in_a_record_is_escaped()
    {
        var id = Unique();
        await factory.Services.GetRequiredService<IActivityLog>().WriteAsync(new ActivityEntry(ActivityCategory.System, ActivityLevel.Info, "Kaçırma denemesi")
        {
            Subject = "<script>x</script>" + id,
            Actor = "<img src=x>",
            Changes = [new ActivityChange("<b>alan</b>", "<i>eski</i>", "<u>yeni</u>")],
        });
        var admin = await NotificationProbe.AdminAsync(factory);

        using var response = await admin.GetAsync($"/admin/Activity?query={id}");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("&lt;script&gt;x&lt;/script&gt;" + id, html, StringComparison.Ordinal);
        foreach (var raw in new[] { "<script>x</script>", "<img src=x>", "<b>alan</b>", "<i>eski</i>", "<u>yeni</u>" })
        {
            Assert.DoesNotContain(raw, html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Order_record_links_to_the_order_detail_page()
    {
        var order = await OrderSeed.PlaceAsync(factory, TimeProvider.System.GetUtcNow(), OrderStatus.Paid, Currency.TRY, new OrderSeed.LineSpec(null, "Özel dikiş", 1, 100m));
        var admin = await NotificationProbe.AdminAsync(factory);

        using var response = await admin.GetAsync($"/admin/Activity?query={order.Number}");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Yeni sipariş oluşturuldu", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/admin/Orders/Detail/{order.OrderId}\"", html, StringComparison.OrdinalIgnoreCase);
        using var detail = await admin.GetAsync($"/admin/Orders/Detail/{order.OrderId}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..8];

    private Task WriteAsync(ActivityCategory category, ActivityLevel level, string summary, string subject) =>
        LogOf(factory).WriteAsync(new ActivityEntry(category, level, summary) { Subject = subject });

    [GeneratedRegex("<a\\b[^>]*\\brel=\"next\"[^>]*>")]
    private static partial Regex NextLinkRegex();

    [GeneratedRegex("href=\"(?<href>[^\"]*)\"")]
    private static partial Regex HrefRegex();
}

/// <summary>
/// Giriş denemeleri. Giriş hız sınırlıdır (IP başına 5 dakikada 10 POST); bu sınıfın kendi sitesi vardır ve toplam 8 giriş POST'u yapar.
/// Hesap kilitleme ayrı bir kullanıcıyla denenir, yönetici hesabı etkilenmez.
/// </summary>
public sealed class ActivityLoginTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Wrong_password_for_a_known_account_is_a_warning_and_the_password_is_never_stored()
    {
        var password = "Yanlis-" + Guid.NewGuid().ToString("N");
        var lastId = await LastIdAsync(factory);

        using var response = await PostLoginAsync(SiteFactory.AdminEmail, password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var records = await AfterAsync(factory, lastId);
        var attempt = Assert.Single(records, r => r.Summary == "Hatalı giriş denemesi");
        Assert.Equal(ActivityCategory.Security, attempt.Category);
        Assert.Equal(ActivityLevel.Warning, attempt.Level);
        Assert.Equal(SiteFactory.AdminEmail, attempt.Subject);
        Assert.Equal("Bilinmeyen kişi", attempt.Actor);
        Assert.All(records, r => Assert.DoesNotContain(password, Flatten(r), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unknown_address_is_recorded_as_a_warning_without_the_address_or_password()
    {
        var token = Guid.NewGuid().ToString("N")[..10];
        var email = $"kimse-{token}@example.com";
        var password = "Yanlis-" + Guid.NewGuid().ToString("N");
        var lastId = await LastIdAsync(factory);

        using var response = await PostLoginAsync(email, password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var records = await AfterAsync(factory, lastId);
        var attempt = Assert.Single(records, r => r.Summary == "Hatalı giriş denemesi");
        Assert.Equal(ActivityLevel.Warning, attempt.Level);
        Assert.Equal("kayıtlı olmayan bir e-posta", attempt.Subject);
        Assert.Equal("Bilinmeyen kişi", attempt.Actor);
        Assert.All(records, r =>
        {
            var text = Flatten(r);
            Assert.DoesNotContain(token, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(password, text, StringComparison.Ordinal);
        });
        Assert.Empty(await FindAsync(factory, email));
    }

    [Fact]
    public async Task Successful_login_is_recorded_with_who_logged_in()
    {
        var lastId = await LastIdAsync(factory);

        using var response = await PostLoginAsync(SiteFactory.AdminEmail, SiteFactory.AdminPassword);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var records = await AfterAsync(factory, lastId);
        var login = Assert.Single(records, r => r.Summary == "Yönetim paneline giriş yapıldı");
        Assert.Equal(ActivityCategory.Security, login.Category);
        Assert.Equal(ActivityLevel.Info, login.Level);
        Assert.False(string.IsNullOrEmpty(login.Ip) && string.IsNullOrEmpty(login.Actor));
        Assert.Equal(SiteFactory.AdminEmail, login.Actor); // test sunucusunda IP adresi olmayabilir; kim girdiği her zaman vardır
        Assert.All(records, r => Assert.DoesNotContain(SiteFactory.AdminPassword, Flatten(r), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_and_the_lockout_is_an_error()
    {
        var email = "kilit-" + Guid.NewGuid().ToString("N")[..12] + "@example.com";
        var password = "Dogru-" + Guid.NewGuid().ToString("N");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var created = await users.CreateAsync(new IdentityUser { UserName = email, Email = email, EmailConfirmed = true }, password);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        var lastId = await LastIdAsync(factory);
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        var lastHtml = string.Empty;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await PostAsync(client, "/admin/account/login", token, new() { ["Email"] = email, ["Password"] = "Yanlis-" + attempt });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            lastHtml = await ReadHtmlAsync(response);
        }

        Assert.Contains("15 dakika", lastHtml, StringComparison.Ordinal);
        var records = await AfterAsync(factory, lastId, email);
        Assert.Equal(4, records.Count(r => r.Summary == "Hatalı giriş denemesi" && r.Level == ActivityLevel.Warning));
        var lockout = Assert.Single(records, r => r.Level == ActivityLevel.Error);
        Assert.Equal(ActivityCategory.Security, lockout.Category);
        Assert.Equal("Çok sayıda hatalı deneme: hesap 15 dakika kilitlendi", lockout.Summary);
        Assert.Equal(email, lockout.Subject);
    }

    private async Task<HttpResponseMessage> PostLoginAsync(string email, string password)
    {
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        return await PostAsync(client, "/admin/account/login", token, new() { ["Email"] = email, ["Password"] = password });
    }
}

/// <summary>Panel uyarısı. Kendi sitesi vardır: "hata yok" durumu başka testlerin yazdığı kayıtlardan etkilenmesin.</summary>
public sealed class ActivityDashboardAlertTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Dashboard_warns_only_about_errors_from_the_last_seven_days()
    {
        var admin = await NotificationProbe.AdminAsync(factory);
        var id = Guid.NewGuid().ToString("N")[..8];
        Task Write(ActivityLevel level, string subject) => LogOf(factory).WriteAsync(new ActivityEntry(ActivityCategory.System, level, "Panel uyarısı denemesi") { Subject = subject });

        Assert.DoesNotContain("sorun kaydedildi", await GetHtmlAsync(admin, "/admin"), StringComparison.Ordinal);

        // Uyarı düzeyi ve sekiz günlük hata sayılmaz.
        await Write(ActivityLevel.Warning, "uyari-" + id);
        await Write(ActivityLevel.Error, "eski-hata-" + id);
        await SetTimeAsync(factory, "eski-hata-" + id, TimeProvider.System.GetUtcNow().AddDays(-8));
        Assert.DoesNotContain("sorun kaydedildi", await GetHtmlAsync(admin, "/admin"), StringComparison.Ordinal);

        await Write(ActivityLevel.Error, "yeni-hata-" + id);

        var html = await GetHtmlAsync(admin, "/admin");
        Assert.Contains("Son 7 günde bakmanız gereken 1 sorun kaydedildi.", html, StringComparison.Ordinal);
        Assert.Contains("/admin/Activity?problems=true", html, StringComparison.OrdinalIgnoreCase);
    }
}
