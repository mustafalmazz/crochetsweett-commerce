using System.Net;
using CrochetSweett.Application.Payments;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.PaymentFlowClient;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Ödeme akışı: iyzico'ya yönlendirme, dönüşte sunucu tarafı doğrulama, idempotent onay, sepetin boşalması.</summary>
public sealed class PaymentTests : IClassFixture<PaymentSiteFactory>
{
    private readonly PaymentSiteFactory _factory;

    public PaymentTests(PaymentSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    [Fact]
    public async Task Placing_an_order_sends_the_customer_to_the_payment_page_with_a_matching_basket()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();

        using var response = await CheckoutAsync(client, seed, quantity: 2);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://sandbox-cpp.iyzipay.com/?token=tok-", response.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);

        var request = _factory.Gateway.Initialized.Last();
        Assert.Equal(new Money(147m, Currency.EUR), request.Total); // Almanya: 2 × 59,50 + 28 kargo
        Assert.Equal(request.Total.Amount, request.Items.Sum(i => i.Price.Amount));
        Assert.Contains(request.Items, i => i.Id == "SHIPPING" && i.Price == new Money(28m, Currency.EUR));
        Assert.Equal("en", request.Culture);
        Assert.Equal("ada@example.com", request.Buyer.Email);
        Assert.Equal("DE", request.Buyer.Address.CountryCode);
        Assert.Equal(Uri.UriSchemeHttps, request.CallbackUrl.Scheme);
        Assert.Matches($"^/en/orders/{request.BasketId}/payment-result\\?key=[A-Za-z0-9_-]{{43}}$", request.CallbackUrl.PathAndQuery);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.Include(o => o.Payments).SingleAsync(o => o.Number == request.BasketId);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        var payment = Assert.Single(order.Payments);
        Assert.Equal(request.ConversationId, payment.ConversationId);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Equal("iyzico", payment.Provider);
    }

    [Fact]
    public async Task Verified_payment_marks_the_order_paid_once_and_empties_the_cart()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();
        var token = FakePaymentGateway.TokenOf(request);

        using var back = await ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, token);

        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        var orderUrl = back.Headers.Location!.OriginalString;
        Assert.DoesNotContain("payment=", orderUrl, StringComparison.Ordinal);
        var html = await GetHtmlAsync(client, orderUrl);
        Assert.Contains("Thank you for your order!", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Pay now", html, StringComparison.Ordinal);
        Assert.DoesNotContain(seed.NameEn, await GetHtmlAsync(client, "/en/cart"), StringComparison.Ordinal);

        // Dönüş sayfası yenilenirse (aynı POST tekrar gelir) ikinci kez işlenmez.
        using var again = await ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, token);
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.DoesNotContain("payment=", again.Headers.Location!.OriginalString, StringComparison.Ordinal);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.Include(o => o.Payments).Include(o => o.StatusChanges).SingleAsync(o => o.Number == request.BasketId);
        Assert.Equal(OrderStatus.Paid, order.Status);
        var payment = Assert.Single(order.Payments);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal("pay-" + request.ConversationId[..8], payment.ProviderPaymentId);
        var change = Assert.Single(order.StatusChanges);
        Assert.Equal(OrderStatus.Paid, change.To);
    }

    [Fact]
    public async Task Failed_payment_keeps_the_order_and_offers_to_pay_again()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await CheckoutAsync(client, seed);
        var first = _factory.Gateway.Initialized.Last();
        _factory.Gateway.Outcome = r => new GatewayResult(GatewayPaymentStatus.Failed, r.ConversationId, r.BasketId, null, null, "Kart reddedildi");

        using var back = await ReturnFromProviderAsync(client, first.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(first));

        var orderUrl = back.Headers.Location!.OriginalString;
        Assert.EndsWith("&payment=failed", orderUrl, StringComparison.Ordinal);
        var html = await GetHtmlAsync(client, orderUrl);
        Assert.Contains("no money was taken", html, StringComparison.Ordinal);
        Assert.Contains("Pay now", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameEn, await GetHtmlAsync(client, "/en/cart"), StringComparison.Ordinal);

        // "Şimdi öde": yeni deneme açılır, bu kez başarılı.
        _factory.Gateway.Outcome = FakePaymentGateway.Success;
        var antiforgery = await Forms.GetAntiforgeryTokenAsync(client, orderUrl);
        var payUrl = orderUrl.Replace("?key=", "/pay?key=", StringComparison.Ordinal).Replace("&payment=failed", string.Empty, StringComparison.Ordinal);
        using var pay = await PostAsync(client, payUrl, antiforgery, new());
        Assert.Equal(HttpStatusCode.Redirect, pay.StatusCode);
        Assert.StartsWith("https://sandbox-cpp.iyzipay.com/", pay.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
        var second = _factory.Gateway.For(first.BasketId);
        Assert.NotEqual(first.ConversationId, second.ConversationId);

        using var paid = await ReturnFromProviderAsync(client, second.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(second));
        Assert.DoesNotContain("payment=", paid.Headers.Location!.OriginalString, StringComparison.Ordinal);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var order = await db.Orders.Include(o => o.Payments).SingleAsync(o => o.Number == first.BasketId);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal([PaymentStatus.Failed, PaymentStatus.Succeeded], order.Payments.OrderBy(p => p.Id).Select(p => p.Status));
    }

    [Fact]
    public async Task Amount_mismatch_is_not_accepted_as_payment()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();
        _factory.Gateway.Outcome = r => FakePaymentGateway.Success(r) with { Paid = new Money(1m, Currency.USD) };

        using var back = await ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));

        Assert.EndsWith("&payment=pending", back.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal(OrderStatus.PendingPayment, await StatusAsync(request.BasketId));
    }

    [Theory]
    [InlineData(GatewayPaymentStatus.InReview)]
    [InlineData(GatewayPaymentStatus.Unknown)]
    public async Task Unconfirmed_result_leaves_the_order_waiting_and_asks_the_customer_to_wait(GatewayPaymentStatus status)
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();
        _factory.Gateway.Outcome = r => FakePaymentGateway.Success(r) with { Status = status };

        using var back = await ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));

        var html = await GetHtmlAsync(client, back.Headers.Location!.OriginalString);
        Assert.Contains("still confirming your payment", html, StringComparison.Ordinal);
        Assert.Equal(OrderStatus.PendingPayment, await StatusAsync(request.BasketId));
    }

    [Fact]
    public async Task Result_of_another_orders_payment_is_ignored()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var firstPlaced = await CheckoutAsync(client, seed);
        var first = _factory.Gateway.Initialized.Last();
        using var secondPlaced = await CheckoutAsync(_factory.CreateBrowser(), seed);
        var second = _factory.Gateway.Initialized.Last();

        // İkinci siparişin (ödenmiş) token'ı birinci siparişin dönüş adresine gönderiliyor.
        using var back = await ReturnFromProviderAsync(client, first.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(second));

        Assert.EndsWith("&payment=failed", back.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.Equal(OrderStatus.PendingPayment, await StatusAsync(first.BasketId));
        Assert.Equal(OrderStatus.PendingPayment, await StatusAsync(second.BasketId));
    }

    [Fact]
    public async Task Return_with_a_wrong_key_is_not_found()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        using var placed = await CheckoutAsync(client, seed);
        var request = _factory.Gateway.Initialized.Last();
        var wrongKey = $"/en/orders/{request.BasketId}/payment-result?key={new string('A', 43)}";

        using var back = await ReturnFromProviderAsync(client, wrongKey, FakePaymentGateway.TokenOf(request));

        Assert.Equal(HttpStatusCode.NotFound, back.StatusCode);
        Assert.Equal(OrderStatus.PendingPayment, await StatusAsync(request.BasketId));
    }

    [Fact]
    public async Task Without_a_configured_provider_the_order_is_saved_and_the_customer_is_told()
    {
        _factory.Gateway.IsConfigured = false;
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();

        using var placed = await CheckoutAsync(client, seed);

        var orderUrl = placed.Headers.Location!.OriginalString;
        Assert.StartsWith("/en/orders/CS-", orderUrl, StringComparison.Ordinal);
        Assert.EndsWith("&payment=unavailable", orderUrl, StringComparison.Ordinal);
        var html = await GetHtmlAsync(client, orderUrl);
        Assert.Contains("Online payment is temporarily unavailable", html, StringComparison.Ordinal);
        Assert.Contains("Pay now", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Content_security_policy_allows_forms_to_reach_only_iyzico()
    {
        using var response = await _factory.CreateBrowser().GetAsync("/en");

        var csp = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("form-action 'self' https://*.iyzipay.com;", csp, StringComparison.Ordinal);
    }

    private async Task<OrderStatus> StatusAsync(string number)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Orders.Where(o => o.Number == number).Select(o => o.Status).SingleAsync();
    }
}
