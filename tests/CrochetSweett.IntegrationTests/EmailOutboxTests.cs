using System.Globalization;
using System.Net;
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
/// Giden kutusuna yazılan kayıtlar: hangi olay kime hangi dilde e-posta kuyruğa alır. Bu sitede e-posta ayarı yoktur,
/// bu yüzden kayıtlar Pending kalır ve durumları gönderimle karışmaz. Test sınıfı tek veritabanını paylaşır: kayıtlar
/// her testte kendi kimliğiyle aranır.
/// </summary>
public sealed class EmailOutboxTests : IClassFixture<PaymentSiteFactory>
{
    /// <summary>Hiçbir gerçek kayda denk gelmeyen kimlik: elle eklenen satırlar gerçek mesajların satırlarına karışmaz.</summary>
    private const int UnusedReference = 2_000_000_001;

    private readonly PaymentSiteFactory _factory;

    public EmailOutboxTests(PaymentSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    private static string Unique() => Guid.NewGuid().ToString("N")[..10];

    // ---- Satıcıya giden bildirimler

    [Fact]
    public async Task Contact_message_queues_one_seller_email_with_no_recipient()
    {
        var id = Unique();
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/contact");

        using var response = await PostAsync(client, "/en/contact", token, new()
        {
            ["Form.Name"] = "Ada " + id,
            ["Form.Email"] = id + "@example.com",
            ["Form.Message"] = "Where is my order?",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var messageId = await ScalarAsync(db => db.ContactMessages.Where(m => m.Email == id + "@example.com").Select(m => m.Id).SingleAsync());
        var email = Assert.Single(await OutboxAsync(_factory, EmailKind.SellerNewMessage, messageId));
        Assert.Null(email.Recipient);
        Assert.Equal("tr", email.Culture); // satıcı e-postaları Türkçe
        Assert.Equal(OutboxStatus.Pending, email.Status);
        Assert.Equal(0, email.Attempts);
    }

    [Fact]
    public async Task Rejected_or_bot_contact_messages_queue_nothing()
    {
        var id = Unique();
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/contact");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var before = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<OutboxEmail>().CountAsync();

            using var invalid = await PostAsync(client, "/en/contact", token, new()
            {
                ["Form.Name"] = "Ada " + id,
                ["Form.Email"] = "not-an-email",
                ["Form.Message"] = "Hello",
            });
            using var bot = await PostAsync(client, "/en/contact", token, new()
            {
                ["Form.Name"] = "Bot " + id,
                ["Form.Email"] = id + "@example.com",
                ["Form.Message"] = "Buy watches",
                ["website"] = "https://spam.example",
            });

            Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, bot.StatusCode);
            await using var after = _factory.Services.CreateAsyncScope();
            Assert.Equal(before, await after.ServiceProvider.GetRequiredService<AppDbContext>().Set<OutboxEmail>().CountAsync());
        }
    }

    [Fact]
    public async Task Custom_request_queues_one_seller_email()
    {
        var request = await SubmitCustomRequestAsync(_factory);

        var email = Assert.Single(await OutboxAsync(_factory, EmailKind.SellerNewCustomRequest, request.Id));

        Assert.Null(email.Recipient);
        Assert.Equal(OutboxStatus.Pending, email.Status);
    }

    [Fact]
    public async Task Submitted_review_queues_one_seller_email()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, key) = await PaymentFlowClient.PaidOrderAsync(_factory, seed);
        var lineId = await ShipAsync(number);
        var client = _factory.CreateBrowser();
        var url = $"/en/orders/{number}?key={key}";
        var token = await Forms.GetAntiforgeryTokenAsync(client, url);

        using var response = await MultipartForms.PostAsync(client, $"/en/orders/{number}/review?key={key}", token, new()
        {
            ["lineId"] = lineId.ToString(CultureInfo.InvariantCulture),
            ["Review.Rating"] = "5",
            ["Review.Body"] = "Lovely " + Unique(),
            ["Review.AuthorName"] = "Ada L.",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var orderId = await OrderIdAsync(_factory, number);
        var reviewId = await ScalarAsync(db => db.ProductReviews.Where(r => r.OrderId == orderId).Select(r => r.Id).SingleAsync());
        var email = Assert.Single(await OutboxAsync(_factory, EmailKind.SellerNewReview, reviewId));
        Assert.Null(email.Recipient);
    }

    // ---- Müşteriye giden sipariş e-postaları

    [Fact]
    public async Task Verified_payment_queues_the_confirmation_for_the_customer_and_a_notice_for_the_seller_exactly_once()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await PaymentFlowClient.CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();
        var orderId = await OrderIdAsync(_factory, request.BasketId);
        Assert.Empty(await OutboxOfAsync(_factory, orderId, EmailKind.OrderConfirmed, EmailKind.SellerNewOrder)); // ödeme öncesi hiçbiri

        using var back = await PaymentFlowClient.ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));
        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);

        var confirmed = Assert.Single(await OutboxAsync(_factory, EmailKind.OrderConfirmed, orderId));
        Assert.Equal("ada@example.com", confirmed.Recipient);
        Assert.Equal("en", confirmed.Culture);
        var seller = Assert.Single(await OutboxAsync(_factory, EmailKind.SellerNewOrder, orderId));
        Assert.Null(seller.Recipient);
        Assert.Equal("tr", seller.Culture);

        // iyzico'nun dönüşü tekrarlanırsa (sayfa yenilenir) ikinci e-posta kuyruğa girmez.
        using var again = await PaymentFlowClient.ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.Single(await OutboxAsync(_factory, EmailKind.OrderConfirmed, orderId));
        Assert.Single(await OutboxAsync(_factory, EmailKind.SellerNewOrder, orderId));
    }

    [Fact]
    public async Task Failed_or_unconfirmed_payment_queues_no_order_email()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await PaymentFlowClient.CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();
        var orderId = await OrderIdAsync(_factory, request.BasketId);

        _factory.Gateway.Outcome = r => new Application.Payments.GatewayResult(Application.Payments.GatewayPaymentStatus.Failed, r.ConversationId, r.BasketId, null, null, "Kart reddedildi");
        using var failed = await PaymentFlowClient.ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));
        _factory.Gateway.Outcome = r => FakePaymentGateway.Success(r) with { Status = Application.Payments.GatewayPaymentStatus.InReview };
        using var review = await PaymentFlowClient.ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));

        Assert.Equal(HttpStatusCode.Redirect, failed.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, review.StatusCode);
        Assert.Empty(await OutboxOfAsync(_factory, orderId, EmailKind.OrderConfirmed, EmailKind.SellerNewOrder));
    }

    [Fact]
    public async Task Amount_mismatch_does_not_queue_a_confirmation()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await PaymentFlowClient.CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();
        var orderId = await OrderIdAsync(_factory, request.BasketId);
        _factory.Gateway.Outcome = r => FakePaymentGateway.Success(r) with { Paid = new Domain.Common.Money(1m, Domain.Common.Currency.USD) };

        using var back = await PaymentFlowClient.ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));

        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        Assert.Empty(await OutboxOfAsync(_factory, orderId, EmailKind.OrderConfirmed, EmailKind.SellerNewOrder));
    }

    [Fact]
    public async Task Customer_is_emailed_when_the_seller_starts_production_and_when_the_order_ships()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, _) = await PaymentFlowClient.PaidOrderAsync(_factory, seed);
        var id = await OrderIdAsync(_factory, number);
        var admin = await AdminAsync(_factory);
        var detailUrl = $"/admin/orders/detail/{id}";

        Assert.Empty(await OutboxOfAsync(_factory, id, EmailKind.OrderInProduction, EmailKind.OrderShipped));

        using (var started = await PostAsync(admin, $"/admin/orders/status/{id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), new()
        {
            ["to"] = nameof(OrderStatus.InProduction),
            ["version"] = VersionOf(await GetHtmlAsync(admin, detailUrl)),
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, started.StatusCode);
        }

        var production = Assert.Single(await OutboxAsync(_factory, EmailKind.OrderInProduction, id));
        Assert.Equal("ada@example.com", production.Recipient);
        Assert.Equal("en", production.Culture);
        Assert.Empty(await OutboxAsync(_factory, EmailKind.OrderShipped, id));

        using (var shipped = await PostAsync(admin, $"/admin/orders/ship/{id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), new()
        {
            ["carrier"] = "PTT Kargo",
            ["trackingNumber"] = "RR123456789TR",
            ["version"] = VersionOf(await GetHtmlAsync(admin, detailUrl)),
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, shipped.StatusCode);
        }

        var ship = Assert.Single(await OutboxAsync(_factory, EmailKind.OrderShipped, id));
        Assert.Equal("ada@example.com", ship.Recipient);
        Assert.Equal("en", ship.Culture);
        Assert.Single(await OutboxAsync(_factory, EmailKind.OrderInProduction, id));
    }

    [Fact]
    public async Task Shipping_without_tracking_details_queues_no_email()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var (number, _) = await PaymentFlowClient.PaidOrderAsync(_factory, seed);
        var id = await OrderIdAsync(_factory, number);
        var admin = await AdminAsync(_factory);
        var detailUrl = $"/admin/orders/detail/{id}";

        using var response = await PostAsync(admin, $"/admin/orders/ship/{id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), new()
        {
            ["carrier"] = "PTT Kargo",
            ["version"] = VersionOf(await GetHtmlAsync(admin, detailUrl)),
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await OutboxOfAsync(_factory, id, EmailKind.OrderShipped, EmailKind.OrderInProduction));
    }

    // ---- Admin ekranı

    [Fact]
    public async Task Emails_page_requires_login()
    {
        using var response = await _factory.CreateBrowser().GetAsync("/admin/Emails");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/admin/account/login", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Anonymous_visitor_cannot_retry_an_email()
    {
        var id = await AddFailedEmailAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/admin/Emails/Retry/{id}")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>()),
        };

        using var response = await _factory.CreateBrowser().SendAsync(request);

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OutboxStatus.Failed, await StatusOfAsync(id));
    }

    [Fact]
    public async Task Emails_page_lists_queued_mail_with_labels_and_states_that_sending_is_off()
    {
        var failedId = await AddFailedEmailAsync("SMTP kapalı " + Unique());
        var admin = await AdminAsync(_factory);

        var html = await GetHtmlAsync(admin, "/admin/Emails");

        Assert.Contains("E-postalar", html, StringComparison.Ordinal);
        Assert.Contains("Kapalı", html, StringComparison.Ordinal); // ayar yok
        Assert.Contains("Size · Yeni mesaj", html, StringComparison.Ordinal);
        Assert.Contains("Gönderilemedi", html, StringComparison.Ordinal);
        Assert.Contains($"/admin/Emails/Retry/{failedId}", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Retry_puts_a_failed_or_skipped_email_back_into_the_queue(bool failed)
    {
        var id = failed ? await AddFailedEmailAsync() : await AddSkippedEmailAsync();
        var admin = await AdminAsync(_factory);
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/Emails");

        using var response = await PostAsync(admin, $"/admin/Emails/Retry/{id}", token, new());

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        await using var scope = _factory.Services.CreateAsyncScope();
        var email = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<OutboxEmail>().AsNoTracking().SingleAsync(e => e.Id == id);
        Assert.Equal(OutboxStatus.Pending, email.Status);
        Assert.Equal(0, email.Attempts);
        Assert.True(email.DueAt <= DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Contains("yeniden kuyruğa alındı", await GetHtmlAsync(admin, "/admin/Emails"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Retry_leaves_pending_and_sent_emails_alone_and_unknown_ids_do_not_fail()
    {
        var pendingId = await AddEmailAsync(markSent: false);
        var sentId = await AddEmailAsync(markSent: true);
        var admin = await AdminAsync(_factory);
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/Emails");

        using var pending = await PostAsync(admin, $"/admin/Emails/Retry/{pendingId}", token, new());
        using var sent = await PostAsync(admin, $"/admin/Emails/Retry/{sentId}", token, new());
        using var unknown = await PostAsync(admin, "/admin/Emails/Retry/2000000000", token, new());

        Assert.Equal(HttpStatusCode.Redirect, pending.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, sent.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, unknown.StatusCode);
        Assert.Equal(OutboxStatus.Pending, await StatusOfAsync(pendingId));
        Assert.Equal(OutboxStatus.Sent, await StatusOfAsync(sentId));
        Assert.Contains("denenemez", await GetHtmlAsync(admin, "/admin/Emails"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Retry_without_the_antiforgery_token_is_rejected()
    {
        var id = await AddFailedEmailAsync();
        var admin = await AdminAsync(_factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/admin/Emails/Retry/{id}")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>()),
        };

        using var response = await admin.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(OutboxStatus.Failed, await StatusOfAsync(id));
    }

    // ---- Yardımcılar

    private async Task<T> ScalarAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>Siparişi doğrudan alan koduyla kargoya verir; ilk satırın kimliğini döner.</summary>
    private async Task<int> ShipAsync(string number)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.Include(o => o.Lines).SingleAsync(o => o.Number == number);
        order.MarkShipped("PTT", "RR123456789TR", DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        return order.Lines[0].Id;
    }

    private async Task<long> AddFailedEmailAsync(string error = "SMTP kapalı")
    {
        var email = OutboxEmail.Create(EmailKind.SellerNewMessage, UnusedReference, "tr", null, DateTimeOffset.UtcNow);
        for (var i = 0; i < OutboxEmail.MaxAttempts; i++)
        {
            email.MarkFailed(error, DateTimeOffset.UtcNow);
        }

        return await SaveAsync(email);
    }

    private async Task<long> AddSkippedEmailAsync()
    {
        var email = OutboxEmail.Create(EmailKind.SellerNewMessage, UnusedReference, "tr", null, DateTimeOffset.UtcNow);
        email.MarkSkipped("Satıcı e-posta adresi yok", DateTimeOffset.UtcNow);
        return await SaveAsync(email);
    }

    private async Task<long> AddEmailAsync(bool markSent)
    {
        var email = OutboxEmail.Create(EmailKind.SellerNewMessage, UnusedReference, "tr", null, DateTimeOffset.UtcNow);
        if (markSent)
        {
            email.MarkSent(DateTimeOffset.UtcNow);
        }

        return await SaveAsync(email);
    }

    private async Task<long> SaveAsync(OutboxEmail email)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Set<OutboxEmail>().Add(email);
        await db.SaveChangesAsync();
        return email.Id;
    }

    private Task<OutboxStatus> StatusOfAsync(long id) =>
        ScalarAsync(db => db.Set<OutboxEmail>().Where(e => e.Id == id).Select(e => e.Status).SingleAsync());
}
