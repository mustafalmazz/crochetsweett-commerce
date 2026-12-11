using System.Net;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Infrastructure.Email;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.NotificationProbe;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Satıcı adresi hiç tanımlı değilken: satıcıya giden e-postalar atlanır, müşteri e-postaları gider.</summary>
public sealed class EmailWithoutSellerAddressTests : IClassFixture<EmailNoSellerSiteFactory>
{
    private readonly EmailNoSellerSiteFactory _factory;

    public EmailWithoutSellerAddressTests(EmailNoSellerSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    [Fact]
    public async Task Seller_email_is_skipped_with_a_reason_and_nothing_is_written()
    {
        var id = Guid.NewGuid().ToString("N")[..10];
        var (messageId, _) = await EmailDeliveryTests.SendContactAsync(_factory, id, "Hello " + id);

        var row = await WaitForStatusAsync(_factory, EmailKind.SellerNewMessage, messageId, OutboxStatus.Skipped);

        Assert.Contains("Satıcı e-posta adresi yok", row.LastError, StringComparison.Ordinal);
        Assert.Equal(0, row.Attempts);
        Assert.DoesNotContain(MailPickup.Read(_factory.PickupDirectory), m => m.Subject.Contains(id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Customer_still_gets_the_order_confirmation_but_without_a_reply_address_and_the_seller_notice_is_skipped()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await PaymentFlowClient.CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();
        using var back = await PaymentFlowClient.ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));
        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        var orderId = await OrderIdAsync(_factory, request.BasketId);

        await WaitForStatusAsync(_factory, EmailKind.OrderConfirmed, orderId, OutboxStatus.Sent);
        var seller = await WaitForStatusAsync(_factory, EmailKind.SellerNewOrder, orderId, OutboxStatus.Skipped);

        Assert.NotNull(seller.LastError);
        var mail = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.To == "ada@example.com" && m.Subject.Contains(request.BasketId, StringComparison.Ordinal)));
        Assert.Null(mail.ReplyTo);
    }

}

/// <summary>Satıcı adresini site künyesinden alan senaryo; künyeyi değiştirdiği için kendi veritabanında çalışır.</summary>
public sealed class EmailSellerAddressFromProfileTests : IClassFixture<EmailNoSellerSiteFactory>
{
    private readonly EmailNoSellerSiteFactory _factory;

    public EmailSellerAddressFromProfileTests(EmailNoSellerSiteFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Emails_page_asks_for_a_contact_address_and_retrying_after_setting_one_sends_the_skipped_email()
    {
        var id = Guid.NewGuid().ToString("N")[..10];
        var (messageId, _) = await EmailDeliveryTests.SendContactAsync(_factory, id, "Late " + id);
        await WaitForStatusAsync(_factory, EmailKind.SellerNewMessage, messageId, OutboxStatus.Skipped);
        var admin = await AdminAsync(_factory);

        var page = await GetHtmlAsync(admin, "/admin/Emails");
        Assert.Contains("Geliştirme: dosyaya yazılıyor", page, StringComparison.Ordinal);
        Assert.Contains("Site içeriğinde e-posta girin", page, StringComparison.Ordinal);
        Assert.Contains("Atlandı", page, StringComparison.Ordinal);

        // Satıcı site künyesine iletişim e-postasını girer (admin POST'u).
        var content = await GetHtmlAsync(admin, "/admin/sitecontent");
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/sitecontent");
        using (var saved = await PostAsync(admin, "/admin/sitecontent/contact", token, new()
        {
            ["whatsApp"] = "+90 532 123 45 67",
            ["email"] = "owner@shop.test",
            ["instagram"] = "crochetsweett",
            ["version"] = VersionOf(content),
        }))
        {
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

        long rowId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            rowId = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<OutboxEmail>()
                .Where(e => e.Kind == EmailKind.SellerNewMessage && e.ReferenceId == messageId).Select(e => e.Id).SingleAsync();
        }

        using (var retry = await PostAsync(admin, $"/admin/Emails/Retry/{rowId}", await Forms.GetAntiforgeryTokenAsync(admin, "/admin/Emails"), new()))
        {
            Assert.Equal(HttpStatusCode.Redirect, retry.StatusCode);
        }

        await WaitForStatusAsync(_factory, EmailKind.SellerNewMessage, messageId, OutboxStatus.Sent);
        var mail = Assert.Single(await MailPickup.WaitForAsync(_factory.PickupDirectory, m => m.Subject.Contains(id, StringComparison.Ordinal)));
        Assert.Equal("owner@shop.test", mail.To);
    }
}

/// <summary>E-posta gönderimi bozukken (klasör yazılamaz): hata sadece giden kutusuna yazılır; müşteri akışı etkilenmez.</summary>
public sealed class EmailFailureTests : IClassFixture<EmailBrokenSiteFactory>
{
    private readonly EmailBrokenSiteFactory _factory;

    public EmailFailureTests(EmailBrokenSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    [Fact]
    public async Task Failed_send_is_recorded_for_a_later_retry_and_the_customer_still_gets_a_normal_response()
    {
        var id = Guid.NewGuid().ToString("N")[..10];

        var (messageId, _) = await EmailDeliveryTests.SendContactAsync(_factory, id, "Hello " + id);

        var row = await WaitForAttemptAsync(EmailKind.SellerNewMessage, messageId);
        Assert.Equal(OutboxStatus.Pending, row.Status);
        Assert.Equal(1, row.Attempts);
        Assert.False(string.IsNullOrWhiteSpace(row.LastError));
        Assert.True(row.DueAt > DateTimeOffset.UtcNow, "Hata sonrası bekleme süresi konmalı.");
        Assert.Null(row.SentAt);
    }

    [Fact]
    public async Task Payment_completes_and_the_order_page_opens_even_though_every_email_fails()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await PaymentFlowClient.CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();

        using var back = await PaymentFlowClient.ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));

        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        Assert.DoesNotContain("payment=", back.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Contains("Thank you for your order!", await GetHtmlAsync(client, back.Headers.Location.OriginalString), StringComparison.Ordinal);
        var orderId = await OrderIdAsync(_factory, request.BasketId);
        var confirmation = await WaitForAttemptAsync(EmailKind.OrderConfirmed, orderId);
        Assert.Equal(1, confirmation.Attempts);
        await using var scope = _factory.Services.CreateAsyncScope();
        var status = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync();
        Assert.Equal(Domain.Ordering.OrderStatus.Paid, status);
    }

    [Fact]
    public async Task Emails_page_shows_the_failed_attempt()
    {
        var id = Guid.NewGuid().ToString("N")[..10];
        var (messageId, _) = await EmailDeliveryTests.SendContactAsync(_factory, id, "Hi " + id);
        await WaitForAttemptAsync(EmailKind.SellerNewMessage, messageId);
        var admin = await AdminAsync(_factory);

        var html = await GetHtmlAsync(admin, "/admin/Emails");

        Assert.Contains("1. deneme başarısız", html, StringComparison.Ordinal);
        Assert.Contains("Sırada", html, StringComparison.Ordinal);
    }

    private async Task<OutboxEmail> WaitForAttemptAsync(EmailKind kind, int referenceId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (true)
        {
            var rows = await OutboxAsync(_factory, kind, referenceId);
            if (rows.Count == 1 && rows[0].Attempts >= 1)
            {
                return rows[0];
            }

            if (DateTime.UtcNow > deadline)
            {
                return Assert.Single(rows);
            }

            await Task.Delay(100);
        }
    }
}
