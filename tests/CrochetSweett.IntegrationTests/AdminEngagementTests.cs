using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Admin: site içeriği, SSS, mesajlar, özel siparişler ve yorumlar. Test sınıfı tek veritabanını paylaşır; sayılar göreli denetlenir.</summary>
public sealed partial class AdminEngagementTests(PaymentSiteFactory factory) : IClassFixture<PaymentSiteFactory>
{
    public static TheoryData<string> Pages =>
    [
        "/admin/sitecontent",
        "/admin/faq",
        "/admin/faq/create",
        "/admin/messages",
        "/admin/messages?handled=true",
        "/admin/customrequests",
        "/admin/customrequests?filter=All",
        "/admin/reviews",
        "/admin/reviews?status=Approved",
        "/admin/reviews?status=Rejected",
    ];

    [GeneratedRegex("name=\"version\" value=\"([^\"]*)\"", RegexOptions.IgnoreCase)]
    private static partial Regex VersionField();

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Anonymous_visitor_is_redirected_to_login(string url)
    {
        using var response = await factory.CreateBrowser().GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/account/login", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Admin_sees_every_page_without_inline_styles(string url)
    {
        var admin = await LoggedInAsync();

        var html = await GetHtmlAsync(admin, url);

        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Menu_links_the_new_screens_and_dashboard_shows_pending_work()
    {
        var admin = await LoggedInAsync();
        var message = await AddMessageAsync();

        var dashboard = await GetHtmlAsync(admin, "/admin");

        foreach (var href in new[] { "/admin/Messages", "/admin/CustomRequests", "/admin/Reviews", "/admin/Faq", "/admin/SiteContent" })
        {
            Assert.Contains($"href=\"{href}\"", dashboard, StringComparison.Ordinal);
        }

        Assert.Contains("Yapılacaklar", dashboard, StringComparison.Ordinal);
        Assert.Matches(@"[1-9]\d* mesaj yanıt bekliyor", dashboard);
        Assert.Matches(@"admin-nav__badge"">[1-9]\d*<span class=""visually-hidden""> bekleyen", dashboard);
        Assert.NotEmpty(message.Name);
    }

    [Fact]
    public async Task Admin_saves_about_text_and_contact_details_and_stale_forms_are_rejected()
    {
        var admin = await LoggedInAsync();
        var page = await GetHtmlAsync(admin, "/admin/sitecontent");
        Assert.Contains("name=\"aboutTr\"", page, StringComparison.Ordinal);
        Assert.Contains("name=\"whatsApp\"", page, StringComparison.Ordinal);
        Assert.Contains("name=\"image\"", page, StringComparison.Ordinal);
        var staleVersion = VersionField().Match(page).Groups[1].Value;
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/sitecontent");

        using (var about = await PostAsync(admin, "/admin/sitecontent/about", token, new()
        {
            ["aboutTr"] = "# Hikayemiz\n\nElle örüyoruz.",
            ["aboutEn"] = "# Our story\n\nWe crochet by hand.",
            ["version"] = staleVersion,
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, about.StatusCode);
        }

        var afterAbout = await GetHtmlAsync(admin, "/admin/sitecontent");
        Assert.Contains("Hakkımızda metni kaydedildi.", afterAbout, StringComparison.Ordinal);
        Assert.Contains("Elle örüyoruz.", afterAbout, StringComparison.Ordinal);
        var freshVersion = VersionField().Match(afterAbout).Groups[1].Value;
        Assert.NotEqual(staleVersion, freshVersion);

        using (var contact = await PostAsync(admin, "/admin/sitecontent/contact", token, new()
        {
            ["whatsApp"] = "+90 532 123 45 67",
            ["email"] = "merhaba@example.com",
            ["instagram"] = "crochetsweett",
            ["version"] = freshVersion,
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, contact.StatusCode);
        }

        var afterContact = await GetHtmlAsync(admin, "/admin/sitecontent");
        Assert.Contains("value=\"merhaba@example.com\"", afterContact, StringComparison.Ordinal);
        Assert.Contains("value=\"crochetsweett\"", afterContact, StringComparison.Ordinal);

        // Eski sürümle gönderilen form reddedilir ve hiçbir şey değişmez.
        using var stale = await PostAsync(admin, "/admin/sitecontent/about", token, new()
        {
            ["aboutTr"] = "Eski sekme metni",
            ["aboutEn"] = "Old tab text",
            ["version"] = staleVersion,
        });
        var staleHtml = await ReadHtmlAsync(stale);
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        Assert.Contains("Bu sayfa başka bir sekmede değiştirildi, yenileyip tekrar deneyin.", staleHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("Eski sekme metni", staleHtml, StringComparison.Ordinal);
        Assert.Contains("Elle örüyoruz.", staleHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_adds_edits_and_deletes_a_faq_entry()
    {
        var admin = await LoggedInAsync();
        var question = "Kargo ne kadar sürer? " + Guid.NewGuid().ToString("N")[..6];

        var create = await GetHtmlAsync(admin, "/admin/faq/create");
        Assert.Contains("name=\"QuestionTr\"", create, StringComparison.Ordinal);
        Assert.Contains("name=\"AnswerEn\"", create, StringComparison.Ordinal);
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/faq/create");

        using (var added = await PostAsync(admin, "/admin/faq/save", token, new()
        {
            ["QuestionTr"] = question,
            ["QuestionEn"] = "How long does shipping take?",
            ["AnswerTr"] = "Yaklaşık bir hafta.",
            ["AnswerEn"] = "About a week.",
            ["SortOrder"] = "3",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);
        }

        var list = await GetHtmlAsync(admin, "/admin/faq");
        Assert.Contains("Soru eklendi.", list, StringComparison.Ordinal);
        Assert.Contains(question, list, StringComparison.Ordinal);
        var id = await FaqIdAsync(question);

        var edit = await GetHtmlAsync(admin, $"/admin/faq/edit/{id}");
        Assert.Contains("About a week.", edit, StringComparison.Ordinal);

        using (var saved = await PostAsync(admin, $"/admin/faq/save/{id}", token, new()
        {
            ["QuestionTr"] = question,
            ["QuestionEn"] = "How long does shipping take?",
            ["AnswerTr"] = "Yaklaşık iki hafta.",
            ["AnswerEn"] = "About two weeks.",
            ["SortOrder"] = "4",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

        Assert.Contains("About two weeks.", await GetHtmlAsync(admin, $"/admin/faq/edit/{id}"), StringComparison.Ordinal);

        // Soru boşsa kaydedilmez, form girdiyle birlikte geri gelir.
        using (var empty = await PostAsync(admin, $"/admin/faq/save/{id}", token, new()
        {
            ["QuestionTr"] = string.Empty,
            ["QuestionEn"] = "Only English",
            ["AnswerTr"] = "x",
            ["AnswerEn"] = "x",
            ["SortOrder"] = "0",
        }))
        {
            Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
            Assert.Contains("Only English", await ReadHtmlAsync(empty), StringComparison.Ordinal);
        }

        using (var deleted = await PostAsync(admin, $"/admin/faq/delete/{id}", token, []))
        {
            Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        }

        var after = await GetHtmlAsync(admin, "/admin/faq");
        Assert.Contains("Soru silindi.", after, StringComparison.Ordinal);
        Assert.DoesNotContain(question, after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Message_moves_between_new_and_handled_tabs()
    {
        var message = await AddMessageAsync();
        var admin = await LoggedInAsync();

        var newTab = await GetHtmlAsync(admin, "/admin/messages");
        Assert.Contains(message.Name, newTab, StringComparison.Ordinal);
        Assert.Contains("CS-2612-ABCDE", newTab, StringComparison.Ordinal);
        Assert.DoesNotContain(message.Name, await GetHtmlAsync(admin, "/admin/messages?handled=true"), StringComparison.Ordinal);

        var detailUrl = $"/admin/messages/detail/{message.Id}";
        var detail = await GetHtmlAsync(admin, detailUrl);
        Assert.Contains("mailto:ayse@example.com?subject=CrochetSweett%3A%20mesaj%C4%B1n%C4%B1z", detail, StringComparison.Ordinal);
        Assert.Contains("Merhaba,\nsiparişim nerede?", detail, StringComparison.Ordinal);
        Assert.Contains("Yanıtlandı olarak işaretle", detail, StringComparison.Ordinal);

        var token = await Forms.GetAntiforgeryTokenAsync(admin, detailUrl);
        using (var handled = await PostAsync(admin, $"/admin/messages/handled/{message.Id}", token, new() { ["handled"] = "true" }))
        {
            Assert.Equal(HttpStatusCode.Redirect, handled.StatusCode);
        }

        Assert.Contains("Yeni'ye geri al", await GetHtmlAsync(admin, detailUrl), StringComparison.Ordinal);
        Assert.Contains(message.Name, await GetHtmlAsync(admin, "/admin/messages?handled=true"), StringComparison.Ordinal);
        Assert.DoesNotContain(message.Name, await GetHtmlAsync(admin, "/admin/messages"), StringComparison.Ordinal);

        using (var undone = await PostAsync(admin, $"/admin/messages/handled/{message.Id}", token, new() { ["handled"] = "false" }))
        {
            Assert.Equal(HttpStatusCode.Redirect, undone.StatusCode);
        }

        Assert.Contains(message.Name, await GetHtmlAsync(admin, "/admin/messages"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_message_is_404()
    {
        var admin = await LoggedInAsync();

        using var response = await admin.GetAsync("/admin/messages/detail/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Seller_updates_the_status_and_note_of_a_custom_request()
    {
        var (id, number) = await AddRequestAsync();
        var admin = await LoggedInAsync();
        var detailUrl = $"/admin/customrequests/detail/{id}";

        var list = await GetHtmlAsync(admin, "/admin/customrequests");
        Assert.Contains(number, list, StringComparison.Ordinal);

        var detail = await GetHtmlAsync(admin, detailUrl);
        Assert.Contains("Mavi bir bebek battaniyesi", detail, StringComparison.Ordinal);
        Assert.Contains("href=\"mailto:can@example.com?subject=", detail, StringComparison.Ordinal);
        Assert.Contains("href=\"https://wa.me/4915112345678\"", detail, StringComparison.Ordinal);
        var version = VersionField().Match(detail).Groups[1].Value;
        var token = await Forms.GetAntiforgeryTokenAsync(admin, detailUrl);

        using (var saved = await PostAsync(admin, $"/admin/customrequests/update/{id}", token, new()
        {
            ["status"] = nameof(CustomRequestStatus.InDiscussion),
            ["sellerNote"] = "Fiyat 900 TL konuşuldu",
            ["version"] = version,
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

        var after = await GetHtmlAsync(admin, detailUrl);
        Assert.Contains("Talep kaydedildi.", after, StringComparison.Ordinal);
        Assert.Contains("Fiyat 900 TL konuşuldu", after, StringComparison.Ordinal);
        Assert.Equal(CustomRequestStatus.InDiscussion, await RequestStatusAsync(id));

        // Aynı eski sürümle ikinci kayıt çakışma olur ve durum değişmez.
        using var stale = await PostAsync(admin, $"/admin/customrequests/update/{id}", token, new()
        {
            ["status"] = nameof(CustomRequestStatus.Closed),
            ["sellerNote"] = "Eski sekme",
            ["version"] = version,
        });
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        Assert.Contains("Bu sayfa başka bir sekmede değiştirildi", await ReadHtmlAsync(stale), StringComparison.Ordinal);
        Assert.Equal(CustomRequestStatus.InDiscussion, await RequestStatusAsync(id));

        // Kapanan talep "Açık" listeden çıkar, "Kapalı" listede görünür.
        var freshVersion = VersionField().Match(after).Groups[1].Value;
        using (var closed = await PostAsync(admin, $"/admin/customrequests/update/{id}", token, new()
        {
            ["status"] = nameof(CustomRequestStatus.Closed),
            ["sellerNote"] = string.Empty,
            ["version"] = freshVersion,
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, closed.StatusCode);
        }

        Assert.DoesNotContain(number, await GetHtmlAsync(admin, "/admin/customrequests"), StringComparison.Ordinal);
        Assert.Contains(number, await GetHtmlAsync(admin, "/admin/customrequests?filter=Closed"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Seller_approves_replies_to_and_deletes_a_review()
    {
        var reviewId = await AddReviewAsync();
        var admin = await LoggedInAsync();

        var pending = await GetHtmlAsync(admin, "/admin/reviews");
        Assert.Contains("Harika çanta, çok sağlam.", pending, StringComparison.Ordinal);
        Assert.Contains("5 üzerinden 4", pending, StringComparison.Ordinal);
        Assert.Contains("★★★★☆", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("Harika çanta, çok sağlam.", await GetHtmlAsync(admin, "/admin/reviews?status=Approved"), StringComparison.Ordinal);

        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/reviews");
        using (var approved = await PostAsync(admin, $"/admin/reviews/approve/{reviewId}", token, new() { ["tab"] = nameof(ReviewStatus.Pending) }))
        {
            Assert.Equal(HttpStatusCode.Redirect, approved.StatusCode);
        }

        Assert.Equal(ReviewStatus.Approved, await ReviewStatusAsync(reviewId));
        Assert.Contains("Harika çanta, çok sağlam.", await GetHtmlAsync(admin, "/admin/reviews?status=Approved"), StringComparison.Ordinal);

        using (var replied = await PostAsync(admin, $"/admin/reviews/reply/{reviewId}", token, new()
        {
            ["tab"] = nameof(ReviewStatus.Approved),
            ["reply"] = "Teşekkürler, çok sevindik!",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, replied.StatusCode);
        }

        Assert.Contains("Teşekkürler, çok sevindik!", await GetHtmlAsync(admin, "/admin/reviews?status=Approved"), StringComparison.Ordinal);

        using (var removedReply = await PostAsync(admin, $"/admin/reviews/reply/{reviewId}", token, new()
        {
            ["tab"] = nameof(ReviewStatus.Approved),
            ["reply"] = " ",
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, removedReply.StatusCode);
        }

        Assert.DoesNotContain("Teşekkürler, çok sevindik!", await GetHtmlAsync(admin, "/admin/reviews?status=Approved"), StringComparison.Ordinal);

        using (var rejected = await PostAsync(admin, $"/admin/reviews/reject/{reviewId}", token, new() { ["tab"] = nameof(ReviewStatus.Approved) }))
        {
            Assert.Equal(HttpStatusCode.Redirect, rejected.StatusCode);
        }

        Assert.Equal(ReviewStatus.Rejected, await ReviewStatusAsync(reviewId));

        using (var deleted = await PostAsync(admin, $"/admin/reviews/delete/{reviewId}", token, new() { ["tab"] = nameof(ReviewStatus.Rejected) }))
        {
            Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.ProductReviews.AnyAsync(r => r.Id == reviewId));
    }

    [Fact]
    public async Task Product_edit_form_saves_size_and_material_text()
    {
        var seed = await StorefrontSeed.ProductAsync(factory, publish: false);
        var admin = await LoggedInAsync();
        var editUrl = $"/admin/products/edit/{seed.ProductId}";

        var edit = await GetHtmlAsync(admin, editUrl);
        // Ölçü/malzeme alanı satıcı formundan kalktı; Details adresi (ve vitrin) hâlâ çalışır.
        Assert.DoesNotContain("name=\"SizeInfoTr\"", edit, StringComparison.Ordinal);
        var version = VersionField().Match(edit).Groups[1].Value;
        var token = await Forms.GetAntiforgeryTokenAsync(admin, editUrl);

        using var saved = await PostAsync(admin, $"/admin/products/details/{seed.ProductId}", token, new()
        {
            ["Version"] = version,
            ["CategoryId"] = seed.CategoryId.ToString(CultureInfo.InvariantCulture),
            ["NameTr"] = seed.NameTr,
            ["NameEn"] = seed.NameEn,
            ["SlugTr"] = seed.SlugTr,
            ["SlugEn"] = seed.SlugEn,
            ["DescriptionTr"] = "Geniş.",
            ["DescriptionEn"] = "Roomy.",
            ["SizeInfoTr"] = "En 35 cm · %100 pamuk",
            ["SizeInfoEn"] = "Width 35 cm · 100% cotton",
            ["ProductionDaysMin"] = "5",
            ["ProductionDaysMax"] = "7",
            ["SortOrder"] = "0",
            ["IsFeatured"] = "false",
        });
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var saved2 = (await scope.ServiceProvider.GetRequiredService<CrochetSweett.Application.Catalog.IProductAdminService>().GetAsync(seed.ProductId))!;
        Assert.Equal("En 35 cm · %100 pamuk", saved2.Details.SizeInfoTr);
        Assert.Equal("Width 35 cm · 100% cotton", saved2.Details.SizeInfoEn);
    }

    // ---- Yardımcılar

    private async Task<int> FaqIdAsync(string questionTr)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var items = await scope.ServiceProvider.GetRequiredService<ISiteContentService>().ListFaqForAdminAsync();
        return items.Single(i => string.Equals(i.QuestionTr, questionTr, StringComparison.Ordinal)).Id;
    }

    private async Task<ContactMessage> AddMessageAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = ContactMessage.Create(
            "Ayşe " + Guid.NewGuid().ToString("N")[..6],
            "ayse@example.com",
            "cs-2612-abcde",
            "Merhaba,\nsiparişim nerede?",
            "tr",
            DateTimeOffset.UtcNow);
        db.ContactMessages.Add(message);
        await db.SaveChangesAsync();
        return message;
    }

    private async Task<(int Id, string Number)> AddRequestAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var request = CustomRequest.Create(
            new CustomRequestDraft("Can Yılmaz", "can@example.com", "+49 151 1234 5678", null, null, "Mavi bir bebek battaniyesi istiyorum.", "Mavi, beyaz", "80x100 cm", null, null, "DE", "tr"),
            [],
            DateTimeOffset.UtcNow);
        db.CustomRequests.Add(request);
        await db.SaveChangesAsync();
        return (request.Id, request.Number);
    }

    private async Task<int> AddReviewAsync()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        factory.Gateway.Reset();
        var (number, _) = await PaymentFlowClient.PaidOrderAsync(factory, seed);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.Include(o => o.Lines).SingleAsync(o => o.Number == number);
        var review = ProductReview.Create(seed.ProductId, order.Id, order.Lines[0].Id, 4, "Ada", "Harika çanta, çok sağlam.", "DE", "en", []);
        db.ProductReviews.Add(review);
        await db.SaveChangesAsync();
        return review.Id;
    }

    private async Task<CustomRequestStatus> RequestStatusAsync(int id)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.CustomRequests.AsNoTracking().Where(r => r.Id == id).Select(r => r.Status).SingleAsync();
    }

    private async Task<ReviewStatus> ReviewStatusAsync(int id)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ProductReviews.AsNoTracking().Where(r => r.Id == id).Select(r => r.Status).SingleAsync();
    }

    // Giriş denemesi hız sınırlıdır; sınıftaki testler (sırayla çalışır) tek oturumu paylaşır.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SiteFactory, Lazy<Task<HttpClient>>> Sessions = [];

    private Task<HttpClient> LoggedInAsync() =>
        Sessions.GetValue(factory, f => new Lazy<Task<HttpClient>>(() => SignInAsync(f))).Value;

    private static async Task<HttpClient> SignInAsync(SiteFactory site)
    {
        var client = site.CreateBrowser();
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
