using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Notifications;
using CrochetSweett.Application.Payments;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Engagement;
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
/// Özel sipariş teklifi: admin teklif kaydeder, müşteri gizli bağlantıdan açar, adresini girip öder; ödeme onayıyla talep "ödendi" olur.
/// Test sınıfı tek veritabanını paylaşır; her test kendi talebini açar. E-posta ayarı yok: kuyruk kayıtları Pending kalır.
/// </summary>
public sealed partial class CustomQuoteTests : IClassFixture<PaymentSiteFactory>
{
    private readonly PaymentSiteFactory _factory;

    public CustomQuoteTests(PaymentSiteFactory factory)
    {
        _factory = factory;
        _factory.Gateway.Reset();
    }

    // ---- Admin: teklif kaydetme

    [Fact]
    public async Task Anonymous_visitor_cannot_save_a_quote()
    {
        var request = await SubmitCustomRequestAsync(_factory);
        using var message = new HttpRequestMessage(HttpMethod.Post, $"/admin/CustomRequests/Quote/{request.Id}")
        {
            Content = new FormUrlEncodedContent(QuoteFields(100m)),
        };

        using var response = await _factory.CreateBrowser().SendAsync(message);

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await RequestAsync(request.Id)).QuoteAmount);
    }

    [Fact]
    public async Task Saving_a_quote_without_the_antiforgery_token_is_rejected()
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var admin = await AdminAsync(_factory);
        var fields = QuoteFields(100m);
        fields["version"] = VersionOf(await GetHtmlAsync(admin, $"/admin/CustomRequests/Detail/{request.Id}"));
        using var message = new HttpRequestMessage(HttpMethod.Post, $"/admin/CustomRequests/Quote/{request.Id}")
        {
            Content = new FormUrlEncodedContent(fields),
        };

        using var response = await admin.SendAsync(message);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await RequestAsync(request.Id)).QuoteAmount);
    }

    [Fact]
    public async Task Quote_with_notify_is_saved_and_queues_the_customer_email()
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var admin = await AdminAsync(_factory);

        var link = await SaveQuoteAsync(_factory, admin, request, QuoteFields(100m, days: 14, message: "Sage green, 30 cm.", notify: true));

        var saved = await RequestAsync(request.Id);
        Assert.Equal(new Money(100m, Currency.USD), saved.QuotePrice);
        Assert.Equal(14, saved.QuoteProductionDays);
        Assert.Equal("Sage green, 30 cm.", saved.QuoteMessage);
        Assert.Equal(CustomRequestStatus.InDiscussion, saved.Status);
        Assert.NotNull(saved.QuoteTokenHash);
        Assert.NotNull(saved.ProtectedQuoteToken);
        Assert.DoesNotContain(saved.ProtectedQuoteToken!, link, StringComparison.Ordinal); // veritabanında şifreli, düz anahtar yok
        var email = Assert.Single(await OutboxAsync(_factory, EmailKind.CustomQuoteReady, request.Id));
        Assert.Equal(request.Email, email.Recipient);
        Assert.Equal("en", email.Culture);
        Assert.Equal(OutboxStatus.Pending, email.Status);
    }

    [Theory]
    [InlineData(true, "e-postayla gönderiliyor")]
    [InlineData(false, "Bağlantıyı kopyalayıp")]
    public async Task Saving_a_quote_tells_the_seller_whether_the_customer_is_being_emailed(bool notify, string expectedFlash)
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var admin = await AdminAsync(_factory);
        var detailUrl = $"/admin/CustomRequests/Detail/{request.Id}";
        var fields = QuoteFields(100m, notify: notify);
        fields["version"] = VersionOf(await GetHtmlAsync(admin, detailUrl));

        using var response = await PostAsync(admin, $"/admin/CustomRequests/Quote/{request.Id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), fields);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.EndsWith(detailUrl, response.Headers.Location!.OriginalString, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedFlash, await GetHtmlAsync(admin, detailUrl), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quote_without_notify_is_saved_and_the_link_is_shown_but_no_email_is_queued()
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var admin = await AdminAsync(_factory);

        var link = await SaveQuoteAsync(_factory, admin, request, QuoteFields(80m, notify: false));

        Assert.Equal(new Money(80m, Currency.USD), (await RequestAsync(request.Id)).QuotePrice);
        Assert.Empty(await OutboxAsync(_factory, EmailKind.CustomQuoteReady, request.Id));
        Assert.Contains("/quote/" + request.Number + "?key=", link, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Updating_a_quote_keeps_the_same_link_and_queues_another_email_only_when_asked()
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var admin = await AdminAsync(_factory);
        var first = await SaveQuoteAsync(_factory, admin, request, QuoteFields(100m, notify: false));

        var second = await SaveQuoteAsync(_factory, admin, request, QuoteFields(150m, days: 20, notify: true));

        Assert.Equal(first, second); // müşterideki bağlantı geçerli kalır
        var saved = await RequestAsync(request.Id);
        Assert.Equal(new Money(150m, Currency.USD), saved.QuotePrice);
        Assert.Equal(20, saved.QuoteProductionDays);
        Assert.Single(await OutboxAsync(_factory, EmailKind.CustomQuoteReady, request.Id));
        Assert.Contains("$150", await GetHtmlAsync(_factory.CreateBrowser(), second), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "10", "Fiyatı yazın.")]
    [InlineData("0", "10", "Fiyat sıfırdan büyük olmalı")]
    [InlineData("-5", "10", "Fiyat sıfırdan büyük olmalı")]
    [InlineData("10.555", "10", "en fazla 2 ondalık")]
    [InlineData("2000000", "10", "Fiyat sıfırdan büyük olmalı")]
    [InlineData("50", "", "Hazırlama süresini (gün) yazın.")]
    [InlineData("50", "0", "Hazırlama süresi 1 ile 120 gün arasında olmalı.")]
    [InlineData("50", "121", "Hazırlama süresi 1 ile 120 gün arasında olmalı.")]
    public async Task Invalid_quote_shows_the_form_again_with_the_error_and_saves_nothing(string amount, string days, string expectedError)
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var admin = await AdminAsync(_factory);
        var detailUrl = $"/admin/CustomRequests/Detail/{request.Id}";
        var fields = QuoteFields(1m);
        fields["Amount"] = amount;
        fields["ProductionDays"] = days;
        fields["Message"] = "Kayıtsız not " + request.Number;
        fields["version"] = VersionOf(await GetHtmlAsync(admin, detailUrl));

        using var response = await PostAsync(admin, $"/admin/CustomRequests/Quote/{request.Id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), fields);
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(expectedError, html, StringComparison.Ordinal);
        Assert.Contains("Kayıtsız not " + request.Number, html, StringComparison.Ordinal); // girilen metin korunur
        var saved = await RequestAsync(request.Id);
        Assert.Null(saved.QuoteAmount);
        Assert.Null(saved.QuoteTokenHash);
        Assert.Empty(await OutboxAsync(_factory, EmailKind.CustomQuoteReady, request.Id));
    }

    [Fact]
    public async Task Quote_for_an_unknown_request_is_not_found()
    {
        var admin = await AdminAsync(_factory);
        var anyRequest = await SubmitCustomRequestAsync(_factory);
        var fields = QuoteFields(100m);
        fields["version"] = VersionOf(await GetHtmlAsync(admin, $"/admin/CustomRequests/Detail/{anyRequest.Id}"));

        using var response = await PostAsync(admin, "/admin/CustomRequests/Quote/2000000000", await Forms.GetAntiforgeryTokenAsync(admin, $"/admin/CustomRequests/Detail/{anyRequest.Id}"), fields);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Stale_quote_form_is_rejected_as_a_conflict()
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var admin = await AdminAsync(_factory);
        var detailUrl = $"/admin/CustomRequests/Detail/{request.Id}";
        var staleVersion = VersionOf(await GetHtmlAsync(admin, detailUrl));
        await SaveQuoteAsync(_factory, admin, request, QuoteFields(100m, notify: false));
        var fields = QuoteFields(999m);
        fields["version"] = staleVersion;

        using var response = await PostAsync(admin, $"/admin/CustomRequests/Quote/{request.Id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), fields);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("başka bir sekmede değiştirildi", await ReadHtmlAsync(response), StringComparison.Ordinal);
        Assert.Equal(100m, (await RequestAsync(request.Id)).QuoteAmount);
    }

    // ---- Teklif sayfası (müşteri)

    [Fact]
    public async Task Quote_page_opens_with_the_right_key_and_shows_the_offer_without_caching()
    {
        var (request, link) = await QuotedRequestAsync(amount: 100m, days: 14, message: "Sage green & cream");
        var client = _factory.CreateBrowser();

        using var response = await client.GetAsync(link);
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "Teklif sayfası önbelleğe alınmamalı.");
        Assert.Contains(request.Number, html, StringComparison.Ordinal);
        Assert.Contains("$100", html, StringComparison.Ordinal);
        Assert.Contains("14 days", html, StringComparison.Ordinal);
        Assert.Contains("Sage green & cream", html, StringComparison.Ordinal);
        Assert.Contains("A sage green bunny, 30 cm.", html, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex", html, StringComparison.Ordinal);
        Assert.Contains("name=\"__RequestVerificationToken\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quote_page_prefills_the_customer_details_and_uses_the_shared_order_fields()
    {
        var (request, link) = await QuotedRequestAsync();

        var html = await GetHtmlAsync(_factory.CreateBrowser(), link);

        foreach (var field in new[] { "Form.Email", "Form.Phone", "Form.CountryCode", "Form.FullName", "Form.Line1", "Form.Line2", "Form.City", "Form.Region", "Form.PostalCode", "Form.Note", "Form.AcceptTerms" })
        {
            Assert.Contains($"name=\"{field}\"", html, StringComparison.Ordinal);
        }

        Assert.Contains($"value=\"{request.Email}\"", html, StringComparison.Ordinal);
        Assert.Contains("<option value=\"DE\" selected", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Turkish_quote_page_opens_and_is_noindex()
    {
        var (request, link) = await QuotedRequestAsync();
        var turkishLink = link.Replace("/en/custom-order/quote/", "/tr/ozel-siparis/teklif/", StringComparison.Ordinal);
        Assert.NotEqual(link, turkishLink);

        var html = await GetHtmlAsync(_factory.CreateBrowser(), turkishLink);

        Assert.Contains(request.Number, html, StringComparison.Ordinal);
        Assert.Contains("noindex", html, StringComparison.Ordinal);
        Assert.Contains("Ödemeye geç", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Request_number_is_matched_case_insensitively()
    {
        var (request, link) = await QuotedRequestAsync();

        using var response = await _factory.CreateBrowser().GetAsync(link.Replace(request.Number, request.Number.ToLowerInvariant(), StringComparison.Ordinal));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Quote_page_is_not_found_for_a_wrong_missing_or_foreign_key()
    {
        var (request, link) = await QuotedRequestAsync();
        var (_, otherLink) = await QuotedRequestAsync();
        var otherKey = KeyOf(otherLink);
        var path = link[..link.IndexOf('?', StringComparison.Ordinal)];
        var client = _factory.CreateBrowser();

        foreach (var url in new[]
        {
            path + "?key=" + new string('A', 43),
            path + "?key=",
            path,
            path + "?key=" + KeyOf(link)[..42],
            path + "?key=" + KeyOf(link) + "x",
            path + "?key=" + otherKey, // başka talebin anahtarı
        })
        {
            using var response = await client.GetAsync(url);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{url} → {(int)response.StatusCode}");
        }

        using var correct = await client.GetAsync(link); // doğru anahtar hâlâ çalışır
        Assert.Equal(HttpStatusCode.OK, correct.StatusCode);
        Assert.Contains(request.Number, link, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quote_page_is_not_found_for_a_request_without_a_quote_or_an_unknown_number()
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var client = _factory.CreateBrowser();

        using var withoutQuote = await client.GetAsync($"/en/custom-order/quote/{request.Number}?key={new string('A', 43)}");
        using var unknown = await client.GetAsync($"/en/custom-order/quote/OS-2612-AAAAA?key={new string('A', 43)}");

        Assert.Equal(HttpStatusCode.NotFound, withoutQuote.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Totals_endpoint_returns_country_shipping_and_the_total()
    {
        var (_, link) = await QuotedRequestAsync(amount: 100m);
        var path = link[..link.IndexOf('?', StringComparison.Ordinal)];
        var client = _factory.CreateBrowser();

        var germany = await GetHtmlAsync(client, $"{path}/totals?key={KeyOf(link)}&Form.CountryCode=DE");
        var none = await GetHtmlAsync(client, $"{path}/totals?key={KeyOf(link)}");

        Assert.Contains("$100", germany, StringComparison.Ordinal);
        Assert.Matches(@"Shipping</dt>\s*<dd>\$30</dd>", germany);
        Assert.Matches(@"Total</dt>\s*<dd>\$130</dd>", germany);
        Assert.Contains("id=\"quote-totals\"", germany, StringComparison.Ordinal);
        Assert.Matches(@"Total</dt>\s*<dd>—</dd>", none);
        Assert.DoesNotContain("$130", none, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Totals_endpoint_needs_the_key()
    {
        var (_, link) = await QuotedRequestAsync();
        var path = link[..link.IndexOf('?', StringComparison.Ordinal)];
        var client = _factory.CreateBrowser();

        using var wrong = await client.GetAsync($"{path}/totals?key={new string('A', 43)}&Form.CountryCode=DE");
        using var missing = await client.GetAsync($"{path}/totals?Form.CountryCode=DE");

        Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    // ---- Teklif sayfasından sipariş + ödeme

    [Fact]
    public async Task Valid_form_opens_a_single_line_pending_order_at_the_quoted_price_and_sends_the_customer_to_the_payment_page()
    {
        var (request, link) = await QuotedRequestAsync(amount: 100m, days: 14, message: "Sage green, 30 cm.");
        var client = _factory.CreateBrowser();

        using var response = await PayQuoteAsync(client, link);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://sandbox-cpp.iyzipay.com/?token=tok-", response.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
        var checkout = _factory.Gateway.Initialized.Last();
        Assert.Equal(new Money(130m, Currency.USD), checkout.Total); // 100 teklif + 30 kargo
        Assert.Equal(checkout.Total.Amount, checkout.Items.Sum(i => i.Price.Amount));
        Assert.Contains(checkout.Items, i => i.Id == "SHIPPING" && i.Price == new Money(30m, Currency.USD));

        var order = await OrderByNumberAsync(checkout.BasketId);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Equal("en", order.Culture);
        Assert.Equal("ada@example.com", order.Email);
        Assert.Equal("DE", order.ShippingAddress.CountryCode);
        Assert.Equal(new Money(100m, Currency.USD), order.SubtotalMoney);
        Assert.Equal(new Money(30m, Currency.USD), order.ShippingMoney);
        Assert.Equal(new Money(130m, Currency.USD), order.TotalMoney);
        var line = Assert.Single(order.Lines);
        Assert.Null(line.ProductId);
        Assert.Equal(1, line.Quantity);
        Assert.Equal(100m, line.UnitPrice);
        Assert.Contains(request.Number, line.ProductName, StringComparison.Ordinal);
        Assert.Equal("Sage green, 30 cm.", line.OptionsText);
        Assert.Equal(14, order.ProductionDaysMax);

        var linked = await RequestAsync(request.Id);
        Assert.Equal(order.Id, linked.OrderId);
        Assert.False(linked.IsQuotePaid);
        Assert.Equal(CustomRequestStatus.InDiscussion, linked.Status);
        Assert.Empty(await OutboxOfAsync(_factory, order.Id, EmailKind.OrderConfirmed, EmailKind.SellerNewOrder)); // ödeme yok, e-posta yok
    }

    [Fact]
    public async Task Price_comes_from_the_quote_even_if_the_form_carries_amount_fields()
    {
        var (_, link) = await QuotedRequestAsync(amount: 100m);
        var client = _factory.CreateBrowser();

        using var response = await PayQuoteAsync(client, link, new()
        {
            ["Amount"] = "1",
            ["Price"] = "1",
            ["Total"] = "1",
            ["Form.Amount"] = "1",
            ["Form.Price"] = "1",
            ["Form.Total"] = "1",
            ["Form.Subtotal"] = "1",
            ["Form.Shipping"] = "0",
            ["Form.UnitPrice"] = "1",
            ["Form.Quantity"] = "50",
            ["quantity"] = "50",
            ["Currency"] = "TRY",
            ["Form.Currency"] = "TRY",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var checkout = _factory.Gateway.Initialized.Last();
        Assert.Equal(new Money(130m, Currency.USD), checkout.Total);
        var order = await OrderByNumberAsync(checkout.BasketId);
        Assert.Equal(new Money(100m, Currency.USD), order.SubtotalMoney);
        Assert.Equal(1, Assert.Single(order.Lines).Quantity);
    }

    [Fact]
    public async Task Quote_in_another_currency_is_charged_in_that_currency()
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var admin = await AdminAsync(_factory);
        var link = await SaveQuoteAsync(_factory, admin, request, QuoteFields(90m, currency: "EUR", notify: false));
        var client = _factory.CreateBrowser();

        using var response = await PayQuoteAsync(client, link);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var checkout = _factory.Gateway.Initialized.Last();
        Assert.Equal(Currency.EUR, checkout.Total.Currency);
        var order = await OrderByNumberAsync(checkout.BasketId);
        Assert.Equal(new Money(90m, Currency.EUR), order.SubtotalMoney);
        Assert.Equal(Currency.EUR, order.ShippingMoney.Currency);
    }

    [Fact]
    public async Task Invalid_address_shows_the_errors_and_opens_no_order()
    {
        var (request, link) = await QuotedRequestAsync();
        var client = _factory.CreateBrowser();

        using var response = await PayQuoteAsync(client, link, new()
        {
            ["Form.Email"] = "not-an-email",
            ["Form.Line1"] = string.Empty,
        });
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Please enter a valid email address.", html, StringComparison.Ordinal);
        Assert.Contains("$100", html, StringComparison.Ordinal);
        Assert.Null((await RequestAsync(request.Id)).OrderId);
    }

    [Fact]
    public async Task Terms_must_be_accepted_before_an_order_is_opened()
    {
        var (request, link) = await QuotedRequestAsync();
        var client = _factory.CreateBrowser();

        using var response = await PayQuoteAsync(client, link, new() { ["Form.AcceptTerms"] = "false" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await RequestAsync(request.Id)).OrderId);
    }

    [Fact]
    public async Task Unknown_country_is_rejected_without_opening_an_order()
    {
        var (request, link) = await QuotedRequestAsync();
        var client = _factory.CreateBrowser();

        using var response = await PayQuoteAsync(client, link, new() { ["Form.CountryCode"] = "XX" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await RequestAsync(request.Id)).OrderId);
    }

    [Fact]
    public async Task Posting_the_quote_form_without_the_antiforgery_token_is_rejected()
    {
        var (request, link) = await QuotedRequestAsync();
        using var message = new HttpRequestMessage(HttpMethod.Post, link)
        {
            Content = new FormUrlEncodedContent(PaymentFlowClient.GermanAddress),
        };

        using var response = await _factory.CreateBrowser().SendAsync(message);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await RequestAsync(request.Id)).OrderId);
    }

    [Fact]
    public async Task Posting_with_a_wrong_key_is_not_found_and_opens_no_order()
    {
        var (request, link) = await QuotedRequestAsync();
        var client = _factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, link);
        var path = link[..link.IndexOf('?', StringComparison.Ordinal)];

        using var wrong = await PostAsync(client, path + "?key=" + new string('A', 43), token, new(PaymentFlowClient.GermanAddress));
        using var missing = await PostAsync(client, path, token, new(PaymentFlowClient.GermanAddress));

        Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Null((await RequestAsync(request.Id)).OrderId);
    }

    [Fact]
    public async Task Submitting_again_while_a_payment_attempt_is_open_reuses_the_same_order_so_nobody_pays_twice()
    {
        var (request, link) = await QuotedRequestAsync();
        var client = _factory.CreateBrowser();
        using var first = await PayQuoteAsync(client, link);
        var firstNumber = _factory.Gateway.Initialized.Last().BasketId;

        using var second = await PayQuoteAsync(client, link);

        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
        Assert.StartsWith("https://sandbox-cpp.iyzipay.com/", second.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(firstNumber, _factory.Gateway.Initialized.Last().BasketId);
        var order = await OrderByNumberAsync(firstNumber);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Equal(order.Id, (await RequestAsync(request.Id)).OrderId);
        Assert.Equal(1, await OrdersOfRequestAsync(request.Email));
    }

    [Fact]
    public async Task Submitting_again_after_an_unpaid_attempt_cancels_the_old_order_and_opens_a_new_one_with_the_new_address()
    {
        var (request, link) = await QuotedRequestAsync();
        var client = _factory.CreateBrowser();
        _factory.Gateway.IsConfigured = false; // ödeme sayfası açılamadı: sipariş açık, ödeme denemesi yok
        using var first = await PayQuoteAsync(client, link);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.EndsWith("&payment=unavailable", first.Headers.Location!.OriginalString, StringComparison.Ordinal);
        var firstOrderId = (await RequestAsync(request.Id)).OrderId!.Value;
        _factory.Gateway.IsConfigured = true;

        using var second = await PayQuoteAsync(client, link, new() { ["Form.City"] = "Hamburg", ["Form.PostalCode"] = "20095" });

        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
        Assert.StartsWith("https://sandbox-cpp.iyzipay.com/", second.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
        var newOrder = await OrderByNumberAsync(_factory.Gateway.Initialized.Last().BasketId);
        Assert.NotEqual(firstOrderId, newOrder.Id);
        Assert.Equal(OrderStatus.PendingPayment, newOrder.Status);
        Assert.Equal("Hamburg", newOrder.ShippingAddress.City);
        Assert.Equal(newOrder.Id, (await RequestAsync(request.Id)).OrderId);
        var old = await OrderByIdAsync(firstOrderId);
        Assert.Equal(OrderStatus.Cancelled, old.Status);
        Assert.Equal("Berlin", old.ShippingAddress.City);
        Assert.Equal(2, await OrdersOfRequestAsync(request.Email));
    }

    [Fact]
    public async Task After_a_failed_payment_the_customer_can_submit_again_and_the_quote_is_still_open()
    {
        var (request, link) = await QuotedRequestAsync();
        var client = _factory.CreateBrowser();
        using var first = await PayQuoteAsync(client, link);
        var checkout = _factory.Gateway.Initialized.Last();
        _factory.Gateway.Outcome = r => new GatewayResult(GatewayPaymentStatus.Failed, r.ConversationId, r.BasketId, null, null, "Kart reddedildi");
        using var back = await PaymentFlowClient.ReturnFromProviderAsync(client, checkout.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(checkout));
        Assert.EndsWith("&payment=failed", back.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.False((await RequestAsync(request.Id)).IsQuotePaid);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(link)).StatusCode);

        _factory.Gateway.Outcome = FakePaymentGateway.Success;
        using var again = await PayQuoteAsync(client, link);

        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.StartsWith("https://sandbox-cpp.iyzipay.com/", again.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
        Assert.False((await RequestAsync(request.Id)).IsQuotePaid);
    }

    [Fact]
    public async Task Verified_payment_marks_the_quote_paid_and_the_quote_page_links_to_the_order()
    {
        var (request, link) = await QuotedRequestAsync(amount: 100m);
        var client = _factory.CreateBrowser();
        using var placed = await PayQuoteAsync(client, link);
        var checkout = _factory.Gateway.Initialized.Last();

        using var back = await PaymentFlowClient.ReturnFromProviderAsync(client, checkout.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(checkout));

        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        var paid = await RequestAsync(request.Id);
        Assert.True(paid.IsQuotePaid);
        Assert.Equal(CustomRequestStatus.Accepted, paid.Status);
        var order = await OrderByNumberAsync(checkout.BasketId);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(order.Id, paid.OrderId);

        var orderKey = OrderKeyRegex().Match(checkout.CallbackUrl.Query).Groups["key"].Value;
        var html = await GetHtmlAsync(_factory.CreateBrowser(), link);
        Assert.Contains("This quote has been paid", html, StringComparison.Ordinal);
        Assert.Contains("Thank you, your order is with us!", html, StringComparison.Ordinal);
        Assert.Contains(checkout.BasketId, html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/en/orders/{checkout.BasketId}?key={orderKey}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"Form.Line1\"", html, StringComparison.Ordinal); // ödenmiş teklifte form yok
        Assert.Contains(checkout.BasketId, await GetHtmlAsync(client, $"/en/orders/{checkout.BasketId}?key={orderKey}"), StringComparison.Ordinal);

        // Ödeme onayı e-postaları da kuyruğa girdi (bir kez).
        Assert.Single(await OutboxAsync(_factory, EmailKind.OrderConfirmed, order.Id));
        Assert.Single(await OutboxAsync(_factory, EmailKind.SellerNewOrder, order.Id));

        // Dönüş yenilenirse durum bozulmaz.
        using var again = await PaymentFlowClient.ReturnFromProviderAsync(client, checkout.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(checkout));
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.True((await RequestAsync(request.Id)).IsQuotePaid);
        Assert.Single(await OutboxAsync(_factory, EmailKind.OrderConfirmed, order.Id));
    }

    [Fact]
    public async Task Submitting_a_paid_quote_does_not_open_a_new_order()
    {
        var (request, link) = await QuotedRequestAsync();
        var client = _factory.CreateBrowser();
        using var placed = await PayQuoteAsync(client, link);
        var checkout = _factory.Gateway.Initialized.Last();
        using var back = await PaymentFlowClient.ReturnFromProviderAsync(client, checkout.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(checkout));
        var initializedBefore = _factory.Gateway.Initialized.Count;

        using var response = await PayQuoteAsync(client, link, new() { ["Form.City"] = "Munich" });
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("This quote has been paid", html, StringComparison.Ordinal);
        Assert.Equal(initializedBefore, _factory.Gateway.Initialized.Count);
        Assert.Equal(1, await OrdersOfRequestAsync(request.Email));
        Assert.Equal(OrderStatus.Paid, (await OrderByNumberAsync(checkout.BasketId)).Status);
    }

    [Fact]
    public async Task Paid_quote_can_no_longer_be_changed_by_the_seller()
    {
        var (request, link) = await QuotedRequestAsync(amount: 100m);
        var client = _factory.CreateBrowser();
        using var placed = await PayQuoteAsync(client, link);
        var checkout = _factory.Gateway.Initialized.Last();
        using var back = await PaymentFlowClient.ReturnFromProviderAsync(client, checkout.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(checkout));
        var admin = await AdminAsync(_factory);
        var detailUrl = $"/admin/CustomRequests/Detail/{request.Id}";
        var fields = QuoteFields(1m, notify: false);
        fields["version"] = VersionOf(await GetHtmlAsync(admin, detailUrl));

        using var response = await PostAsync(admin, $"/admin/CustomRequests/Quote/{request.Id}", await Forms.GetAntiforgeryTokenAsync(admin, detailUrl), fields);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("ödendi; artık değiştirilemez", await ReadHtmlAsync(response), StringComparison.Ordinal);
        Assert.Equal(100m, (await RequestAsync(request.Id)).QuoteAmount);
        Assert.Contains("teklifi kabul edip ödedi", await GetHtmlAsync(admin, detailUrl), StringComparison.Ordinal);
    }

    // ---- Normal ödeme sayfası (ortak alanlar bölümüne taşındı)

    [Fact]
    public async Task Checkout_page_still_renders_the_shared_order_fields_and_an_order_can_be_placed()
    {
        var seed = await StorefrontSeed.ProductAsync(_factory);
        var client = _factory.CreateBrowser();
        await AddToCartAsync(client, seed);

        var html = await GetHtmlAsync(client, "/en/checkout");

        foreach (var field in new[] { "Form.Email", "Form.Phone", "Form.CountryCode", "Form.FullName", "Form.Line1", "Form.Line2", "Form.City", "Form.Region", "Form.PostalCode", "Form.Note", "Form.AcceptTerms" })
        {
            Assert.Contains($"name=\"{field}\"", html, StringComparison.Ordinal);
        }

        Assert.Contains("name=\"__RequestVerificationToken\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/checkout");
        using var placed = await PostAsync(client, "/en/checkout", token, new(PaymentFlowClient.GermanAddress));
        Assert.Equal(HttpStatusCode.Redirect, placed.StatusCode);
        Assert.StartsWith("https://sandbox-cpp.iyzipay.com/", placed.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
    }

    // ---- Yardımcılar

    private async Task<(QuoteRequest Request, string Link)> QuotedRequestAsync(decimal amount = 100m, int days = 10, string? message = "Sage green, 30 cm.")
    {
        var request = await SubmitCustomRequestAsync(_factory);
        var admin = await AdminAsync(_factory);
        var link = await SaveQuoteAsync(_factory, admin, request, QuoteFields(amount, days: days, message: message, notify: false));
        return (request, link);
    }

    private static string KeyOf(string link) => link[(link.IndexOf("key=", StringComparison.Ordinal) + 4)..];

    private async Task<CustomRequest> RequestAsync(int id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().CustomRequests.AsNoTracking().SingleAsync(r => r.Id == id);
    }

    private async Task<Order> OrderByNumberAsync(string number)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Number == number);
    }

    private async Task<Order> OrderByIdAsync(int id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id);
    }

    /// <summary>Müşterinin (talep e-postasıyla değil, adres formundaki e-postayla) teklif siparişi sayısı: Form.Email = ada@example.com sabit olduğundan talebin siparişleri talep kaydındaki bağlantıdan sayılır.</summary>
    private async Task<int> OrdersOfRequestAsync(string requestEmail)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var request = await db.CustomRequests.AsNoTracking().SingleAsync(r => r.Email == requestEmail);
        var prefix = "%" + request.Number + "%";
        return await db.Orders.CountAsync(o => o.Lines.Any(l => EF.Functions.Like(l.ProductName, prefix)));
    }

    [GeneratedRegex("key=(?<key>[A-Za-z0-9_-]{43})")]
    private static partial Regex OrderKeyRegex();
}
