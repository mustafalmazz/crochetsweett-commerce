using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Payments;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Ödeme sağlayıcısı sahtesiyle değiştirilmiş site (iyzico'ya hiç gidilmez).</summary>
public sealed class PaymentSiteFactory : SiteFactory
{
    public FakePaymentGateway Gateway { get; } = new();

    protected override void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<IPaymentGateway>(Gateway);
}

/// <summary>
/// iyzico sahtesi: ödeme sayfası adresi "https://sandbox-cpp.iyzipay.com/?token=tok-{conversationId}";
/// sonuç sorulduğunda <see cref="Outcome"/> ile belirlenen yanıtı verir.
/// </summary>
public sealed class FakePaymentGateway : IPaymentGateway
{
    private readonly ConcurrentQueue<GatewayCheckout> _initialized = new();

    public string Provider => "iyzico";

    public bool IsConfigured { get; set; } = true;

    public IReadOnlyCollection<GatewayCheckout> Initialized => _initialized;

    public Func<GatewayCheckout, GatewayResult> Outcome { get; set; } = Success;

    public static GatewayResult Success(GatewayCheckout request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new GatewayResult(GatewayPaymentStatus.Succeeded, request.ConversationId, request.BasketId, "pay-" + request.ConversationId[..8], request.Total, null);
    }

    public static string TokenOf(GatewayCheckout request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return "tok-" + request.ConversationId;
    }

    public void Reset()
    {
        IsConfigured = true;
        Outcome = Success;
    }

    public GatewayCheckout For(string orderNumber) => _initialized.Last(r => r.BasketId == orderNumber);

    public Task<GatewayStart> InitializeAsync(GatewayCheckout request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _initialized.Enqueue(request);
        return Task.FromResult(new GatewayStart(true, new Uri("https://sandbox-cpp.iyzipay.com/?token=" + TokenOf(request)), TokenOf(request), null));
    }

    public Task<GatewayResult> RetrieveAsync(string token, string culture, CancellationToken cancellationToken = default)
    {
        var request = _initialized.LastOrDefault(r => TokenOf(r) == token);
        return Task.FromResult(request is null
            ? new GatewayResult(GatewayPaymentStatus.Failed, null, null, null, null, "Geçersiz token.")
            : Outcome(request));
    }
}

/// <summary>Sahte sağlayıcıyla uçtan uca sipariş + ödeme adımları.</summary>
internal static partial class PaymentFlowClient
{
    public static readonly Dictionary<string, string> GermanAddress = new()
    {
        ["Form.Email"] = "ada@example.com",
        ["Form.FullName"] = "Ada Lovelace",
        ["Form.Phone"] = "+49 30 1234567",
        ["Form.CountryCode"] = "DE",
        ["Form.Line1"] = "Unter den Linden 1",
        ["Form.City"] = "Berlin",
        ["Form.PostalCode"] = "10117",
        ["Form.AcceptTerms"] = "true",
    };

    /// <summary>Sepete ekler, ödeme formunu gönderir; yanıt iyzico'ya yönlendirme ya da sipariş sayfasıdır.</summary>
    public static async Task<HttpResponseMessage> CheckoutAsync(HttpClient client, StorefrontSeed.Seed seed, int quantity = 1)
    {
        await ShopClient.AddToCartAsync(client, seed, quantity);
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/checkout");
        return await ShopClient.PostAsync(client, "/en/checkout", token, new Dictionary<string, string>(GermanAddress));
    }

    /// <summary>iyzico'nun müşteriyi geri gönderdiği POST (başka siteden: antiforgery yok).</summary>
    public static async Task<HttpResponseMessage> ReturnFromProviderAsync(HttpClient client, string callbackUrl, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, callbackUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token }),
        };
        return await client.SendAsync(request);
    }

    /// <summary>Ödenmiş bir sipariş oluşturur; (numara, anahtar) döner.</summary>
    public static async Task<(string Number, string Key)> PaidOrderAsync(PaymentSiteFactory factory, StorefrontSeed.Seed seed)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = factory.CreateBrowser();
        using var placed = await CheckoutAsync(client, seed);
        Assert.Equal(HttpStatusCode.Redirect, placed.StatusCode);

        var request = factory.Gateway.Initialized.Last();
        using var back = await ReturnFromProviderAsync(client, request.CallbackUrl.PathAndQuery, FakePaymentGateway.TokenOf(request));
        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        var key = KeyRegex().Match(request.CallbackUrl.Query).Groups["key"].Value;
        return (request.BasketId, key);
    }

    [GeneratedRegex("key=(?<key>[A-Za-z0-9_-]{43})")]
    private static partial Regex KeyRegex();
}
