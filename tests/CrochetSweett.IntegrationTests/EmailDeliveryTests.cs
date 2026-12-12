using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.NotificationProbe;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// E-posta gönderimi: ayar var (geliştirme klasörü), istek sonrası gönderim ve bakım işi, içerik, yanıt adresi.
/// Gönderilen iletiler .eml olarak geçici klasöre yazılır ve oradan okunur; gerçek SMTP'ye gidilmez.
/// </summary>
public sealed partial class EmailDeliveryTests : IClassFixture<EmailSiteFactory>
{
    private readonly EmailSiteFactory _factory;

    public EmailDeliveryTests(EmailSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..10];

    // ---- Satıcı bildirimleri

    [Fact]
    public async Task Contact_message_is_emailed_to_the_seller_after_the_post_and_replies_go_to_the_customer()
    {
        var id = Unique();
        var (messageId, _) = await SendContactAsync(_factory, id, "Where is my order " + id + "?");

        var row = await WaitForStatusAsync(_factory, EmailKind.SellerNewMessage, messageId, OutboxStatus.Sent);

        Assert.NotNull(row.SentAt);
        Assert.Equal(0, row.Attempts);
        var mail = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.Subject.Contains(id, StringComparison.Ordinal)));
        Assert.Equal(EmailSiteFactory.SellerAddress, mail.To);
        Assert.Contains(id + "@example.com", mail.ReplyTo, StringComparison.Ordinal);
        Assert.Contains("Yeni mesaj", mail.Subject, StringComparison.Ordinal);
        Assert.Contains("Where is my order " + id, mail.Text, StringComparison.Ordinal);
        Assert.Contains("Where is my order " + id, mail.Html, StringComparison.Ordinal);
        Assert.Contains("shop@shop.test", mail.From, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Customer_text_in_a_seller_email_is_html_encoded()
    {
        var id = Unique();
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/contact");

        using var response = await PostAsync(client, "/en/contact", token, new()
        {
            ["Form.Name"] = "<b>Mallory</b> " + id,
            ["Form.Email"] = id + "@example.com",
            ["Form.Message"] = "<script>alert('" + id + "')</script> & <img src=x onerror=alert(1)>",
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var mail = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.Html.Contains(id, StringComparison.Ordinal)));
        Assert.DoesNotContain("<script>alert", mail.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img src=x", mail.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>Mallory", mail.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(", mail.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;b&gt;Mallory&lt;/b&gt;", mail.Html, StringComparison.Ordinal);
        Assert.Contains("<script>alert('" + id + "')</script>", mail.Text, StringComparison.Ordinal); // düz metinde olduğu gibi
    }

    [Fact]
    public async Task Custom_request_is_emailed_to_the_seller_with_a_link_to_the_admin_page()
    {
        var request = await SubmitCustomRequestAsync(_factory);

        await WaitForStatusAsync(_factory, EmailKind.SellerNewCustomRequest, request.Id, OutboxStatus.Sent);

        var mail = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.Subject.Contains(request.Number, StringComparison.Ordinal)));
        Assert.Equal(EmailSiteFactory.SellerAddress, mail.To);
        Assert.Contains(request.Email, mail.ReplyTo, StringComparison.Ordinal);
        Assert.Contains($"/admin/CustomRequests/Detail/{request.Id}", mail.Html, StringComparison.Ordinal);
        Assert.Contains("A sage green bunny", mail.Text, StringComparison.Ordinal);
    }

    // ---- Müşteri e-postaları

    [Fact]
    public async Task Paid_order_sends_the_customer_a_confirmation_with_the_order_number_and_a_working_order_link()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, key) = await PaidOrderAsync(seed);
        var orderId = await OrderIdAsync(_factory, number);

        await WaitForStatusAsync(_factory, EmailKind.OrderConfirmed, orderId, OutboxStatus.Sent);
        await WaitForStatusAsync(_factory, EmailKind.SellerNewOrder, orderId, OutboxStatus.Sent);

        var customer = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.To == "ada@example.com" && m.Subject.Contains(number, StringComparison.Ordinal)));
        Assert.Contains("Thank you for your order", customer.Subject, StringComparison.Ordinal);
        Assert.Contains(number, customer.Text, StringComparison.Ordinal);
        Assert.Contains(seed.NameEn, customer.Text, StringComparison.Ordinal);
        Assert.Contains("Ada", customer.Text, StringComparison.Ordinal);
        Assert.Equal(EmailSiteFactory.SellerAddress, customer.ReplyTo); // müşteri yanıtlarsa satıcıya gider

        var link = OrderLinkRegex().Match(customer.Text);
        Assert.True(link.Success, "E-postada sipariş bağlantısı yok.");
        Assert.Equal(number, link.Groups["no"].Value);
        Assert.Equal(key, link.Groups["key"].Value);
        Assert.Contains($"/en/orders/{number}?key={key}", customer.Html, StringComparison.Ordinal);

        // Mesafeli satış teyidi: ön bilgilendirme, sözleşme ve iade metinlerinin bağlantıları (sipariş dilinde).
        Assert.Contains("Your order is subject to:", customer.Text, StringComparison.Ordinal);
        foreach (var slug in new[] { "pre-information-form", "distance-sales-agreement", "returns" })
        {
            Assert.Contains($"/en/legal/{slug}", customer.Text, StringComparison.Ordinal);
            Assert.Contains($"/en/legal/{slug}\"", customer.Html, StringComparison.Ordinal);
        }

        // Bağlantı gerçekten siparişi açar (anahtar korunup çözülebiliyor).
        var page = await GetHtmlAsync(_factory.CreateBrowser(), $"/en/orders/{link.Groups["no"].Value}?key={link.Groups["key"].Value}");
        Assert.Contains(number, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Paid_order_sends_the_seller_a_notice_that_replies_to_the_customer()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, _) = await PaidOrderAsync(seed);

        var seller = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.To == EmailSiteFactory.SellerAddress && m.Subject.Contains(number, StringComparison.Ordinal)));

        Assert.Contains("Yeni sipariş", seller.Subject, StringComparison.Ordinal);
        Assert.Contains("ada@example.com", seller.ReplyTo, StringComparison.Ordinal);
        Assert.Contains(number, seller.Text, StringComparison.Ordinal);
        Assert.Contains("Unter den Linden 1", seller.Text, StringComparison.Ordinal);
        Assert.Contains("Almanya", seller.Text, StringComparison.Ordinal); // satıcıya Türkçe ülke adı
        Assert.Contains("/admin/Orders/Detail/", seller.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Turkish_order_gets_turkish_customer_emails_and_a_turkish_order_link()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, key) = await PaidOrderAsync(seed, culture: "tr");

        var customer = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.To == "ada@example.com" && m.Subject.Contains(number, StringComparison.Ordinal)));

        Assert.Contains("Siparişiniz alındı", customer.Subject, StringComparison.Ordinal);
        Assert.Contains("Teşekkürler", customer.Text, StringComparison.Ordinal);
        Assert.Contains($"/tr/orders/{number}?key={key}", customer.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Thank you", customer.Text, StringComparison.Ordinal);
        Assert.Contains("/tr/legal/mesafeli-satis-sozlesmesi", customer.Text, StringComparison.Ordinal);
        Assert.Contains("/tr/legal/on-bilgilendirme-formu", customer.Text, StringComparison.Ordinal);
        Assert.StartsWith("<!DOCTYPE html><html lang=\"tr\">", customer.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Production_and_shipping_emails_go_to_the_customer_with_carrier_and_tracking()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, key) = await PaidOrderAsync(seed);
        var id = await OrderIdAsync(_factory, number);
        var admin = await AdminAsync(_factory);
        var detailUrl = $"/admin/orders/detail/{id}";

        using (var started = await PostAsync(admin, $"/admin/orders/status/{id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), new()
        {
            ["to"] = nameof(OrderStatus.InProduction),
            ["version"] = VersionOf(await GetHtmlAsync(admin, detailUrl)),
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, started.StatusCode);
        }

        using (var shipped = await PostAsync(admin, $"/admin/orders/ship/{id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), new()
        {
            ["carrier"] = "PTT Kargo",
            ["trackingNumber"] = "RR123456789TR",
            ["version"] = VersionOf(await GetHtmlAsync(admin, detailUrl)),
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, shipped.StatusCode);
        }

        var production = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.To == "ada@example.com" && m.Subject.Contains("started making", StringComparison.Ordinal) && m.Subject.Contains(number, StringComparison.Ordinal)));
        var shipping = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.To == "ada@example.com" && m.Subject.Contains("on its way", StringComparison.Ordinal) && m.Subject.Contains(number, StringComparison.Ordinal)));
        Assert.Contains($"/en/orders/{number}?key={key}", production.Text, StringComparison.Ordinal);
        Assert.Contains("PTT Kargo", shipping.Text, StringComparison.Ordinal);
        Assert.Contains("RR123456789TR", shipping.Text, StringComparison.Ordinal);
        Assert.Contains($"/en/orders/{number}?key={key}", shipping.Text, StringComparison.Ordinal);
        Assert.Equal(EmailSiteFactory.SellerAddress, shipping.ReplyTo);
    }

    // ---- Bakım işi (cron)

    [Fact]
    public async Task Maintenance_job_sends_what_is_waiting_and_reports_it()
    {
        var id = Unique();
        var (messageId, _) = await SendContactAsync(_factory, id, "First " + id);
        await WaitForStatusAsync(_factory, EmailKind.SellerNewMessage, messageId, OutboxStatus.Sent);

        // Bekleyen ikinci bir kayıt (istek sonrası gönderim kaçırmış gibi).
        var queued = await QueueAsync(EmailKind.SellerNewMessage, messageId, "tr", null);

        var report = await RunJobAsync(_factory);

        var emails = report.GetProperty("emails");
        Assert.True(emails.GetProperty("configured").GetBoolean());
        Assert.True(emails.GetProperty("sent").GetInt32() >= 1);
        Assert.Equal(OutboxStatus.Sent, await StatusOfAsync(queued));
        Assert.Equal(2, (await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.Subject.Contains(id, StringComparison.Ordinal), count: 2)).Count);
    }

    [Fact]
    public async Task Email_of_a_deleted_record_is_skipped_not_retried_forever()
    {
        var queued = await QueueAsync(EmailKind.SellerNewMessage, 2_000_000_002, "tr", null);

        await RunJobAsync(_factory);

        Assert.Equal(OutboxStatus.Skipped, await StatusOfAsync(queued));
        var row = await RowAsync(queued);
        Assert.Contains("Kayıt bulunamadı", row.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Customer_email_for_a_deleted_order_is_skipped()
    {
        var queued = await QueueAsync(EmailKind.OrderShipped, 2_000_000_003, "en", "ghost@example.com");

        await RunJobAsync(_factory);

        Assert.Equal(OutboxStatus.Skipped, await StatusOfAsync(queued));
        Assert.DoesNotContain(MailPickup.Read(_factory.PickupDirectory), m => m.To == "ghost@example.com");
    }

    [Fact]
    public async Task Quote_email_for_a_request_without_a_quote_is_skipped()
    {
        var request = await SubmitCustomRequestAsync(_factory);
        await WaitForStatusAsync(_factory, EmailKind.SellerNewCustomRequest, request.Id, OutboxStatus.Sent);
        var queued = await QueueAsync(EmailKind.CustomQuoteReady, request.Id, "en", request.Email);

        await RunJobAsync(_factory);

        Assert.Equal(OutboxStatus.Skipped, await StatusOfAsync(queued));
        Assert.DoesNotContain(MailPickup.Read(_factory.PickupDirectory), m => m.To == request.Email);
    }

    [Fact]
    public async Task Maintenance_job_does_not_send_for_a_wrong_key()
    {
        var queued = await QueueAsync(EmailKind.SellerNewMessage, 2_000_000_004, "tr", null);

        using var response = await _factory.CreateBrowser().GetAsync("/jobs/maintenance?key=wrong");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(OutboxStatus.Pending, await StatusOfAsync(queued));
    }

    [Fact]
    public async Task Email_that_is_not_due_yet_is_left_alone()
    {
        var future = await QueueAsync(EmailKind.SellerNewMessage, 2_000_000_005, "tr", null, dueIn: TimeSpan.FromHours(1));

        await RunJobAsync(_factory);

        var row = await RowAsync(future);
        Assert.Equal(OutboxStatus.Pending, row.Status);
        Assert.Equal(0, row.Attempts);
    }

    // ---- Teklif e-postası

    [Theory]
    [InlineData("en", "/en/custom-order/quote/", "Your custom order quote")]
    [InlineData("tr", "/tr/ozel-siparis/teklif/", "teklifimiz")]
    public async Task Saved_quote_is_emailed_with_a_link_that_opens_the_quote_page(string culture, string linkStart, string subjectPart)
    {
        var request = await SubmitCustomRequestAsync(_factory, culture);
        var admin = await AdminAsync(_factory);

        var link = await SaveQuoteAsync(_factory, admin, request, QuoteFields(100m, message: "Sage green & cream <b>30 cm</b>"));

        Assert.StartsWith(linkStart + request.Number, link, StringComparison.Ordinal);
        await WaitForStatusAsync(_factory, EmailKind.CustomQuoteReady, request.Id, OutboxStatus.Sent);
        var mail = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.To == request.Email));
        Assert.Contains(subjectPart, mail.Subject, StringComparison.Ordinal);
        Assert.Contains(request.Number, mail.Subject, StringComparison.Ordinal);
        Assert.Contains("https://localhost" + link, mail.Text, StringComparison.Ordinal);
        Assert.Contains("100", mail.Text, StringComparison.Ordinal);
        Assert.Contains("Sage green & cream <b>30 cm</b>", mail.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>30 cm</b>", mail.Html, StringComparison.Ordinal); // satıcı metni de kodlanır
        Assert.Equal(EmailSiteFactory.SellerAddress, mail.ReplyTo);
        Assert.StartsWith($"<!DOCTYPE html><html lang=\"{culture}\">", mail.Html, StringComparison.Ordinal);

        // E-postadaki bağlantı müşteriyi teklif sayfasına götürür.
        var page = await GetHtmlAsync(_factory.CreateBrowser(), link);
        Assert.Contains(request.Number, page, StringComparison.Ordinal);
    }

    // ---- Yardımcılar

    private async Task<(string Number, string Key)> PaidOrderAsync(StorefrontSeed.Seed seed, string culture = "en")
    {
        var client = _factory.CreateBrowser();
        await AddToCartAsync(client, seed, culture);
        var token = await Forms.GetAntiforgeryTokenAsync(client, $"/{culture}/checkout");
        using var placed = await PostAsync(client, $"/{culture}/checkout", token, new(PaymentFlowClient.GermanAddress));
        Assert.Equal(HttpStatusCode.Redirect, placed.StatusCode);

        var request = _factory.Gateway.Initialized.Last();
        using var back = await PaymentFlowClient.ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));
        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        return (request.BasketId, KeyRegex().Match(request.CallbackUrl.Query).Groups["key"].Value);
    }

    private static async Task AddToCartAsync(HttpClient client, StorefrontSeed.Seed seed, string culture)
    {
        var token = await Forms.GetAntiforgeryTokenAsync(client, culture == "tr" ? "/tr/iletisim" : "/en/contact");
        using var response = await PostAsync(client, $"/{culture}/cart/add", token, new()
        {
            ["productId"] = seed.ProductId.ToString(CultureInfo.InvariantCulture),
            ["quantity"] = "1",
            [$"g{seed.ColorGroupId}"] = seed.BerryId.ToString(CultureInfo.InvariantCulture),
            [$"g{seed.SizeGroupId}"] = seed.LargeId.ToString(CultureInfo.InvariantCulture),
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    internal static async Task<(int MessageId, string Email)> SendContactAsync(SiteFactory factory, string id, string message)
    {
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/contact");
        using var response = await PostAsync(client, "/en/contact", token, new()
        {
            ["Form.Name"] = "Ada " + id,
            ["Form.Email"] = id + "@example.com",
            ["Form.Message"] = message,
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var messageId = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ContactMessages.Where(m => m.Email == id + "@example.com").Select(m => m.Id).SingleAsync();
        return (messageId, id + "@example.com");
    }

    internal static async Task<JsonElement> RunJobAsync(SiteFactory factory)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/jobs/maintenance");
        request.Headers.Add("X-Job-Key", SiteFactory.JobKey);
        using var response = await factory.CreateBrowser().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private async Task<long> QueueAsync(EmailKind kind, int referenceId, string culture, string? recipient, TimeSpan? dueIn = null)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var email = OutboxEmail.Create(kind, referenceId, culture, recipient, DateTimeOffset.UtcNow + (dueIn ?? TimeSpan.Zero));
        db.Set<OutboxEmail>().Add(email);
        await db.SaveChangesAsync();
        return email.Id;
    }

    private async Task<OutboxEmail> RowAsync(long id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<OutboxEmail>().AsNoTracking().SingleAsync(e => e.Id == id);
    }

    private async Task<OutboxStatus> StatusOfAsync(long id) => (await RowAsync(id)).Status;

    [GeneratedRegex(@"/en/orders/(?<no>CS-\d{4}-[2-9A-Z]{5})\?key=(?<key>[A-Za-z0-9_-]{43})")]
    private static partial Regex OrderLinkRegex();

    [GeneratedRegex("key=(?<key>[A-Za-z0-9_-]{43})")]
    private static partial Regex KeyRegex();
}
