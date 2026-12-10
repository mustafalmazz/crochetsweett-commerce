using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrochetSweett.Application.Payments;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrochetSweett.Infrastructure.Payments;

/// <summary>
/// iyzico "Ortak Ödeme Sayfası" (Checkout Form) istemcisi; resmi SDK yerine iki çağrı:
/// initialize (ödeme sayfası adresi alınır) ve detail (dönüşte sonuç sorulur).
/// Kimlik doğrulama IYZWSv2: HMAC-SHA256(randomKey + yol + gövde, secretKey) → küçük harf hex;
/// "apiKey:..&amp;randomKey:..&amp;signature:.." base64 olarak Authorization başlığına yazılır.
/// Sonuç yanıtındaki imza da doğrulanır (paymentStatus:paymentId:currency:basketId:conversationId:paidPrice:price:token).
/// </summary>
internal sealed partial class IyzicoGateway(
    HttpClient http,
    IOptions<IyzicoOptions> options,
    TimeProvider time,
    ILogger<IyzicoGateway> logger) : IPaymentGateway
{
    internal const string InitializePath = "/payment/iyzipos/checkoutform/initialize/auth/ecom";
    internal const string RetrievePath = "/payment/iyzipos/checkoutform/auth/ecom/detail";

    /// <summary>TC kimlik no zorunlu alan; müşteriden istemiyoruz (yurt dışı müşteriler de var). iyzico'nun kabul ettiği yer tutucu.</summary>
    private const string PlaceholderIdentityNumber = "11111111111";

    private static readonly JsonSerializerOptions JsonOptions = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public string Provider => "iyzico";

    public bool IsConfigured => options.Value.Configured;

    public async Task<GatewayStart> InitializeAsync(GatewayCheckout request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var address = request.Buyer.Address;
        var (name, surname) = SplitName(address.FullName);
        var country = Countries.Find(address.CountryCode)?.En ?? address.CountryCode;
        var street = address.Line2 is null ? address.Line1 : address.Line1 + ", " + address.Line2;
        var zipCode = string.IsNullOrWhiteSpace(address.PostalCode) ? null : address.PostalCode;
        var iyziAddress = new { contactName = address.FullName, city = address.City, country, address = street, zipCode };

        var payload = new
        {
            locale = Locale(request.Culture),
            conversationId = request.ConversationId,
            price = FormatAmount(request.Total.Amount),
            paidPrice = FormatAmount(request.Total.Amount),
            currency = request.Total.Currency.ToString(),
            basketId = request.BasketId,
            paymentGroup = "PRODUCT",
            callbackUrl = request.CallbackUrl.AbsoluteUri,
            // Tek çekim: tahsil edilen tutar sipariş toplamına birebir eşit kalır (taksit farkı yok).
            enabledInstallments = new[] { 1 },
            buyer = new
            {
                id = request.Buyer.Id,
                name,
                surname,
                identityNumber = PlaceholderIdentityNumber,
                email = request.Buyer.Email,
                gsmNumber = NormalizePhone(address.Phone),
                registrationAddress = street,
                city = address.City,
                country,
                zipCode,
                ip = request.Buyer.Ip,
            },
            shippingAddress = iyziAddress,
            billingAddress = iyziAddress,
            basketItems = request.Items.Select(i => new
            {
                id = i.Id,
                name = i.Name,
                category1 = i.Category,
                itemType = "PHYSICAL",
                price = FormatAmount(i.Price.Amount),
            }).ToArray(),
        };

        using var document = await SendAsync(InitializePath, payload, cancellationToken);
        if (document is null)
        {
            return new GatewayStart(false, null, null, "iyzico'ya ulaşılamadı.");
        }

        var root = document.RootElement;
        if (!IsSuccess(root))
        {
            var error = Error(root);
            LogRequestFailed(logger, "initialize", error);
            return new GatewayStart(false, null, null, error);
        }

        // Yönlendirme adresi sadece iyzico alan adındaysa kullanılır (CSP form-action da yalnızca bunlara izin verir).
        if (!Uri.TryCreate(Text(root, "paymentPageUrl"), UriKind.Absolute, out var page) || !IsIyzicoHost(page))
        {
            LogUnexpectedPaymentPage(logger);
            return new GatewayStart(false, null, null, "iyzico geçerli bir ödeme sayfası adresi döndürmedi.");
        }

        return new GatewayStart(true, page, Text(root, "token"), null);
    }

    public async Task<GatewayResult> RetrieveAsync(string token, string culture, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        using var document = await SendAsync(RetrievePath, new { locale = Locale(culture), token }, cancellationToken);
        if (document is null)
        {
            return new GatewayResult(GatewayPaymentStatus.Unknown, null, null, null, null, "iyzico'ya ulaşılamadı.");
        }

        var root = document.RootElement;
        var conversationId = Text(root, "conversationId");
        var basketId = Text(root, "basketId");
        if (!IsSuccess(root))
        {
            var error = Error(root);
            LogRequestFailed(logger, "detail", error);
            return new GatewayResult(GatewayPaymentStatus.Failed, conversationId, basketId, null, null, error);
        }

        if (!SignatureMatches(root, options.Value.SecretKey!))
        {
            LogSignatureMismatch(logger, basketId);
            return new GatewayResult(GatewayPaymentStatus.Unknown, conversationId, basketId, null, null, "Yanıt imzası doğrulanamadı.");
        }

        var paymentStatus = Text(root, "paymentStatus");
        if (!string.Equals(paymentStatus, "SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            return new GatewayResult(GatewayPaymentStatus.Failed, conversationId, basketId, null, null, Text(root, "errorMessage") ?? paymentStatus);
        }

        var paymentId = Text(root, "paymentId");
        var paid = ParseMoney(Text(root, "paidPrice"), Text(root, "currency"));
        if (paymentId is null || paid is null)
        {
            LogIncompleteResult(logger, basketId);
            return new GatewayResult(GatewayPaymentStatus.Unknown, conversationId, basketId, paymentId, paid, "Ödeme yanıtı eksik.");
        }

        // fraudStatus: 1 onaylı, 0 incelemede (kargolamadan önce sonucu beklenmeli), -1 reddedildi.
        var fraudStatus = root.TryGetProperty("fraudStatus", out var fraud) && fraud.ValueKind == JsonValueKind.Number ? fraud.GetInt32() : (int?)null;
        var status = fraudStatus switch
        {
            1 => GatewayPaymentStatus.Succeeded,
            -1 => GatewayPaymentStatus.Failed,
            _ => GatewayPaymentStatus.InReview,
        };
        return new GatewayResult(status, conversationId, basketId, paymentId, paid, null);
    }

    internal static string Authorization(string apiKey, string secretKey, string randomKey, string path, string body)
    {
        var signature = Hmac(secretKey, randomKey + path + body);
        var value = $"apiKey:{apiKey}&randomKey:{randomKey}&signature:{signature}";
        return "IYZWSv2 " + Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
    }

    /// <summary>Yanıt imzası; yanıtta imza yoksa (eski sürüm) kabul edilir, bu durum loglanmaz çünkü sonuç zaten bizim isteğimize gelen TLS yanıtıdır.</summary>
    internal static bool SignatureMatches(JsonElement root, string secretKey)
    {
        var received = Text(root, "signature");
        if (received is null)
        {
            return true;
        }

        string[] fields =
        [
            Text(root, "paymentStatus") ?? string.Empty,
            Text(root, "paymentId") ?? string.Empty,
            Text(root, "currency") ?? string.Empty,
            Text(root, "basketId") ?? string.Empty,
            Text(root, "conversationId") ?? string.Empty,
            NormalizeAmount(Text(root, "paidPrice")),
            NormalizeAmount(Text(root, "price")),
            Text(root, "token") ?? string.Empty,
        ];
        var expected = Hmac(secretKey, string.Join(':', fields));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(received.ToLowerInvariant()));
    }

    /// <summary>iyzico imzada tutarları sondaki sıfırlar atılmış haliyle kullanır: "10.50" → "10.5", "10.0" → "10".</summary>
    internal static string NormalizeAmount(string? raw) =>
        decimal.TryParse(raw, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            ? FormatAmount(value)
            : raw ?? string.Empty;

    internal static string FormatAmount(decimal amount) => amount.ToString("0.############", CultureInfo.InvariantCulture);

    internal static (string Name, string Surname) SplitName(string fullName)
    {
        var trimmed = fullName.Trim();
        var lastSpace = trimmed.LastIndexOf(' ');
        return lastSpace <= 0 ? (trimmed, trimmed) : (trimmed[..lastSpace].Trim(), trimmed[(lastSpace + 1)..]);
    }

    private async Task<JsonDocument?> SendAsync(string path, object payload, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Configured)
        {
            return null;
        }

        // Gövde bir kez serileştirilir: imzalanan metin ile gönderilen metin birebir aynı olmalı.
        var body = JsonSerializer.Serialize(payload, JsonOptions);
        var randomKey = string.Create(CultureInfo.InvariantCulture, $"{time.GetUtcNow().ToUnixTimeMilliseconds()}{RandomNumberGenerator.GetInt32(100_000_000, int.MaxValue)}");

        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        message.Headers.TryAddWithoutValidation("Authorization", Authorization(settings.ApiKey!, settings.SecretKey!, randomKey, path, body));
        message.Headers.TryAddWithoutValidation("x-iyzi-rnd", randomKey);
        message.Headers.Accept.ParseAdd("application/json");

        try
        {
            using var response = await http.SendAsync(message, cancellationToken);
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            try
            {
                return JsonDocument.Parse(content);
            }
            catch (JsonException)
            {
                LogUnreadableResponse(logger, path, (int)response.StatusCode);
                return null;
            }
        }
        catch (HttpRequestException ex)
        {
            LogUnreachable(logger, ex, path);
            return null;
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(logger, ex, path);
            return null;
        }
    }

    private static bool IsSuccess(JsonElement root) =>
        string.Equals(Text(root, "status"), "success", StringComparison.OrdinalIgnoreCase);

    private static string Error(JsonElement root) =>
        $"{Text(root, "errorCode") ?? "?"}: {Text(root, "errorMessage") ?? "bilinmeyen hata"}";

    private static bool IsIyzicoHost(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps
        && (string.Equals(uri.Host, "iyzipay.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith(".iyzipay.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>Alanın metni; sayı ise JSON'daki ham yazımı (imza ve tutar için).</summary>
    private static string? Text(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            }
            : null;

    private static Money? ParseMoney(string? amount, string? currency) =>
        decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
        && Enum.TryParse<Currency>(currency, ignoreCase: true, out var parsed)
        && Enum.IsDefined(parsed)
            ? new Money(value, parsed)
            : null;

    private static string Locale(string culture) =>
        string.Equals(culture, "tr", StringComparison.OrdinalIgnoreCase) ? "tr" : "en";

    private static string NormalizePhone(string phone)
    {
        var builder = new StringBuilder(phone.Length);
        foreach (var c in phone.Trim())
        {
            if (char.IsAsciiDigit(c) || (c == '+' && builder.Length == 0))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static string Hmac(string secretKey, string data) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secretKey), Encoding.UTF8.GetBytes(data)));

    [LoggerMessage(Level = LogLevel.Warning, Message = "iyzico {Operation} isteği başarısız: {Error}")]
    private static partial void LogRequestFailed(ILogger logger, string operation, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "iyzico iyzipay.com dışında ya da https olmayan bir ödeme sayfası adresi döndürdü; yönlendirilmedi.")]
    private static partial void LogUnexpectedPaymentPage(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "iyzico ödeme sonucu imzası doğrulanamadı (sipariş {BasketId}); ödeme onaylanmadı.")]
    private static partial void LogSignatureMismatch(ILogger logger, string? basketId);

    [LoggerMessage(Level = LogLevel.Error, Message = "iyzico başarılı ödeme yanıtında ödeme kimliği ya da tutar eksik (sipariş {BasketId}).")]
    private static partial void LogIncompleteResult(ILogger logger, string? basketId);

    [LoggerMessage(Level = LogLevel.Error, Message = "iyzico yanıtı okunamadı ({Path}, HTTP {StatusCode}).")]
    private static partial void LogUnreadableResponse(ILogger logger, string path, int statusCode);

    [LoggerMessage(Level = LogLevel.Error, Message = "iyzico'ya ulaşılamadı ({Path}).")]
    private static partial void LogUnreachable(ILogger logger, Exception exception, string path);
}
