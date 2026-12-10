using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrochetSweett.Application.Payments;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CrochetSweett.UnitTests.Infrastructure;

/// <summary>iyzico istemcisi: IYZWSv2 imzası, istek gövdesi, yönlendirme adresi denetimi ve sonuç doğrulaması (ağsız, sahte handler ile).</summary>
public sealed class IyzicoGatewayTests
{
    private const string ApiKey = "test-api-key";
    private const string SecretKey = "test-secret-key";

    private static readonly Address Address = new("Ada Byron Lovelace", "+44 (20) 7946-0958", "Baker St 221b", "Flat 2", "London", null, "NW1", "GB");

    [Fact]
    public async Task Initialize_signs_the_exact_body_and_sends_a_balanced_basket()
    {
        var handler = new StubHandler("""{"status":"success","token":"t1","paymentPageUrl":"https://sandbox-cpp.iyzipay.com?token=t1&lang=en"}""");

        var result = await Gateway(handler).InitializeAsync(Checkout());

        Assert.True(result.Success);
        Assert.Equal(new Uri("https://sandbox-cpp.iyzipay.com?token=t1&lang=en"), result.PaymentPageUrl);

        var request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://sandbox-api.iyzipay.com" + IyzicoGateway.InitializePath, request.Uri);

        // Authorization = "IYZWSv2 " + base64("apiKey:..&randomKey:..&signature:" + hex(HMAC(randomKey + path + body))).
        Assert.StartsWith("IYZWSv2 ", request.Authorization, StringComparison.Ordinal);
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(request.Authorization["IYZWSv2 ".Length..]));
        var expectedSignature = Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(SecretKey),
            Encoding.UTF8.GetBytes(request.RandomKey + IyzicoGateway.InitializePath + request.Body)));
        Assert.Equal($"apiKey:{ApiKey}&randomKey:{request.RandomKey}&signature:{expectedSignature}", decoded);

        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        Assert.Equal("en", root.GetProperty("locale").GetString());
        Assert.Equal("conv-1", root.GetProperty("conversationId").GetString());
        Assert.Equal("CS-2612-ABCDE", root.GetProperty("basketId").GetString());
        Assert.Equal("160.5", root.GetProperty("price").GetString());
        Assert.Equal("160.5", root.GetProperty("paidPrice").GetString());
        Assert.Equal("USD", root.GetProperty("currency").GetString());
        Assert.Equal(1, Assert.Single(root.GetProperty("enabledInstallments").EnumerateArray()).GetInt32());
        Assert.Equal("https://shop.test/en/orders/CS-2612-ABCDE/payment-result?key=k", root.GetProperty("callbackUrl").GetString());

        var buyer = root.GetProperty("buyer");
        Assert.Equal("Ada Byron", buyer.GetProperty("name").GetString());
        Assert.Equal("Lovelace", buyer.GetProperty("surname").GetString());
        Assert.Equal("+442079460958", buyer.GetProperty("gsmNumber").GetString());
        Assert.Equal("United Kingdom", buyer.GetProperty("country").GetString());
        Assert.Equal("Baker St 221b, Flat 2", buyer.GetProperty("registrationAddress").GetString());
        Assert.Equal(11, buyer.GetProperty("identityNumber").GetString()!.Length);
        Assert.False(buyer.TryGetProperty("ip", out _)); // boş alanlar gönderilmez

        var items = root.GetProperty("basketItems").EnumerateArray().ToList();
        Assert.Equal(["130", "30.5"], items.Select(i => i.GetProperty("price").GetString()));
        Assert.All(items, i => Assert.Equal("PHYSICAL", i.GetProperty("itemType").GetString()));
        Assert.Equal(root.GetProperty("shippingAddress").GetRawText(), root.GetProperty("billingAddress").GetRawText());
    }

    [Theory]
    [InlineData("https://evil.example.com/pay?token=t1")]
    [InlineData("http://sandbox-cpp.iyzipay.com?token=t1")]
    [InlineData("https://iyzipay.com.evil.example/pay")]
    public async Task Initialize_refuses_a_payment_page_outside_iyzico(string url)
    {
        var handler = new StubHandler($$"""{"status":"success","token":"t1","paymentPageUrl":"{{url}}"}""");

        var result = await Gateway(handler).InitializeAsync(Checkout());

        Assert.False(result.Success);
        Assert.Null(result.PaymentPageUrl);
    }

    [Fact]
    public async Task Initialize_failure_carries_the_error()
    {
        var handler = new StubHandler("""{"status":"failure","errorCode":"1000","errorMessage":"Geçersiz imza"}""", HttpStatusCode.BadRequest);

        var result = await Gateway(handler).InitializeAsync(Checkout());

        Assert.False(result.Success);
        Assert.Equal("1000: Geçersiz imza", result.Error);
    }

    [Fact]
    public async Task Unreachable_provider_is_reported_as_unknown_not_failed()
    {
        var handler = new StubHandler(new HttpRequestException("bağlantı yok"));

        var start = await Gateway(handler).InitializeAsync(Checkout());
        var result = await Gateway(handler).RetrieveAsync("t1", "en");

        Assert.False(start.Success);
        Assert.Equal(GatewayPaymentStatus.Unknown, result.Status);
    }

    [Fact]
    public async Task Retrieve_accepts_a_correctly_signed_successful_payment()
    {
        var handler = new StubHandler(SignedResult(paidPrice: "160.50", fraudStatus: 1));

        var result = await Gateway(handler).RetrieveAsync("t1", "tr");

        Assert.Equal(GatewayPaymentStatus.Succeeded, result.Status);
        Assert.Equal("conv-1", result.ConversationId);
        Assert.Equal("CS-2612-ABCDE", result.BasketId);
        Assert.Equal("pay-99", result.PaymentId);
        Assert.Equal(new Money(160.5m, Currency.USD), result.Paid);
        Assert.Equal("https://sandbox-api.iyzipay.com" + IyzicoGateway.RetrievePath, handler.Requests.Single().Uri);
        Assert.Equal("""{"locale":"tr","token":"t1"}""", handler.Requests.Single().Body);
    }

    [Fact]
    public async Task Retrieve_does_not_trust_a_result_with_a_wrong_signature()
    {
        var json = SignedResult(paidPrice: "160.5", fraudStatus: 1).Replace("\"paidPrice\":160.5", "\"paidPrice\":1.5", StringComparison.Ordinal);
        var handler = new StubHandler(json);

        var result = await Gateway(handler).RetrieveAsync("t1", "en");

        Assert.Equal(GatewayPaymentStatus.Unknown, result.Status);
        Assert.Null(result.Paid);
    }

    [Theory]
    [InlineData(0, GatewayPaymentStatus.InReview)]
    [InlineData(-1, GatewayPaymentStatus.Failed)]
    public async Task Retrieve_respects_the_fraud_check(int fraudStatus, GatewayPaymentStatus expected)
    {
        var handler = new StubHandler(SignedResult(paidPrice: "160.5", fraudStatus: fraudStatus));

        var result = await Gateway(handler).RetrieveAsync("t1", "en");

        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public async Task Retrieve_reports_a_declined_card_as_failed()
    {
        var handler = new StubHandler(SignedResult(paidPrice: "160.5", fraudStatus: 1, paymentStatus: "FAILURE"));

        var result = await Gateway(handler).RetrieveAsync("t1", "en");

        Assert.Equal(GatewayPaymentStatus.Failed, result.Status);
        Assert.Equal("conv-1", result.ConversationId);
    }

    [Theory]
    [InlineData("10.50", "10.5")]
    [InlineData("10.0", "10")]
    [InlineData("10.51050", "10.5105")]
    [InlineData("1350", "1350")]
    public void Amounts_are_signed_without_trailing_zeros(string raw, string expected) =>
        Assert.Equal(expected, IyzicoGateway.NormalizeAmount(raw));

    [Theory]
    [InlineData("Ada Lovelace", "Ada", "Lovelace")]
    [InlineData("  Cher ", "Cher", "Cher")]
    [InlineData("Ayşe Nur Yılmaz", "Ayşe Nur", "Yılmaz")]
    public void Full_name_is_split_into_name_and_surname(string fullName, string name, string surname) =>
        Assert.Equal((name, surname), IyzicoGateway.SplitName(fullName));

    private static IyzicoGateway Gateway(StubHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri(IyzicoOptions.SandboxBaseUrl) },
            Options.Create(new IyzicoOptions { ApiKey = ApiKey, SecretKey = SecretKey }),
            TimeProvider.System,
            NullLogger<IyzicoGateway>.Instance);

    private static GatewayCheckout Checkout() =>
        new(
            "conv-1",
            "CS-2612-ABCDE",
            new Money(160.5m, Currency.USD),
            "en",
            new Uri("https://shop.test/en/orders/CS-2612-ABCDE/payment-result?key=k"),
            new GatewayBuyer("CS-2612-ABCDE", "ada@example.com", null, Address),
            [
                new GatewayItem("L1", "Sunburst Bag (Colour: Berry)", "Handmade crochet", new Money(130m, Currency.USD)),
                new GatewayItem("SHIPPING", "Shipping", "Shipping", new Money(30.5m, Currency.USD)),
            ]);

    /// <summary>iyzico'nun imzaladığı biçimde bir sonuç: imza tutarlar sondaki sıfırlar atılmış haliyle hesaplanır.</summary>
    private static string SignedResult(string paidPrice, int fraudStatus, string paymentStatus = "SUCCESS")
    {
        var normalizedPaid = IyzicoGateway.NormalizeAmount(paidPrice);
        var data = string.Join(':', paymentStatus, "pay-99", "USD", "CS-2612-ABCDE", "conv-1", normalizedPaid, "160.5", "t1");
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(SecretKey), Encoding.UTF8.GetBytes(data)));
        return $$"""
            {"status":"success","paymentStatus":"{{paymentStatus}}","fraudStatus":{{fraudStatus}},"paymentId":"pay-99",
             "price":160.5,"paidPrice":{{normalizedPaid}},"currency":"USD","basketId":"CS-2612-ABCDE","conversationId":"conv-1",
             "token":"t1","signature":"{{signature}}"}
            """;
    }

    private sealed record CapturedRequest(HttpMethod Method, string Uri, string Authorization, string RandomKey, string Body);

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly string? _response;
        private readonly HttpStatusCode _status;
        private readonly Exception? _error;

        public StubHandler(string response, HttpStatusCode status = HttpStatusCode.OK)
        {
            _response = response;
            _status = status;
        }

        public StubHandler(Exception error) => _error = error;

        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_error is not null)
            {
                throw _error;
            }

            Requests.Add(new CapturedRequest(
                request.Method,
                request.RequestUri!.AbsoluteUri,
                string.Join(',', request.Headers.GetValues("Authorization")),
                string.Join(',', request.Headers.GetValues("x-iyzi-rnd")),
                await request.Content!.ReadAsStringAsync(cancellationToken)));

            return new HttpResponseMessage(_status) { Content = new StringContent(_response!, Encoding.UTF8, "application/json") };
        }
    }
}
