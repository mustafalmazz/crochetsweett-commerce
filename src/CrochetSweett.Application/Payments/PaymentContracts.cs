using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;

namespace CrochetSweett.Application.Payments;

/// <summary>
/// Sipariş ödemesi. Kart bilgisi uygulamaya hiç gelmez: müşteri sağlayıcının (iyzico) sayfasına yönlendirilir,
/// dönüşte sonuç sunucudan sağlayıcıya tekrar sorularak doğrulanır.
/// </summary>
public interface IPaymentService
{
    /// <summary>Yeni ödeme denemesi açar ve müşterinin gideceği ödeme sayfası adresini döndürür.</summary>
    Task<PaymentStart> StartAsync(string orderNumber, string? accessToken, PaymentContext context, CancellationToken cancellationToken = default);

    /// <summary>Sağlayıcıdan dönüşte (callback) ödemeyi sağlayıcıya sorarak doğrular. Aynı dönüş tekrar gelirse güvenle tekrar çalışır.</summary>
    Task<PaymentOutcome> CompleteAsync(string orderNumber, string? accessToken, string? providerToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Zamanlanmış iş: müşterinin dönüşü hiç gelmemiş ya da sonucu kesinleşmemiş eski ödeme denemelerini sağlayıcıya sorar
    /// (tarayıcı kapandı, iyzico incelemesi bitti, o an iyzico'ya ulaşılamadı...).
    /// </summary>
    Task<PaymentReconciliation> ReconcilePendingAsync(CancellationToken cancellationToken = default);
}

public sealed record PaymentReconciliation(int Confirmed, int Failed, int Unresolved);

/// <summary>CallbackUrl: sağlayıcının ödeme sonrası müşteriyi POST ile döndüreceği mutlak https adresi. Culture: ödeme sayfasının dili (tr|en).</summary>
public sealed record PaymentContext(Uri CallbackUrl, string? BuyerIp, string Culture);

public enum PaymentStartProblem
{
    None,
    NotFound,

    /// <summary>Sipariş ödeme beklemiyor (zaten ödenmiş ya da iptal).</summary>
    NotPayable,

    /// <summary>Sağlayıcı ayarlı değil ya da şu an yanıt vermiyor.</summary>
    Unavailable,
}

public sealed record PaymentStart(PaymentStartProblem Problem, Uri? RedirectUrl)
{
    public static PaymentStart Fail(PaymentStartProblem problem) => new(problem, null);
}

public enum PaymentOutcome
{
    Paid,

    /// <summary>Sipariş daha önce ödenmiş (dönüş sayfası yenilendi vb.).</summary>
    AlreadyPaid,
    Failed,

    /// <summary>
    /// Sonuç henüz kesin değil (sağlayıcı incelemesi ya da sağlayıcıya ulaşılamadı); sipariş ödeme beklemeye devam eder,
    /// müşteriye tekrar ödemeden önce beklemesi söylenir.
    /// </summary>
    Unconfirmed,
    NotFound,
}

/// <summary>Ödeme sağlayıcısının ham API'si. Tek uygulaması iyzico; testlerde sahtesiyle değiştirilir.</summary>
public interface IPaymentGateway
{
    string Provider { get; }

    bool IsConfigured { get; }

    Task<GatewayStart> InitializeAsync(GatewayCheckout request, CancellationToken cancellationToken = default);

    Task<GatewayResult> RetrieveAsync(string token, string culture, CancellationToken cancellationToken = default);
}

/// <summary>ConversationId: bizim ödeme denemesi kimliğimiz (sağlayıcı sonuçta geri döndürür). BasketId: sipariş numarası.</summary>
public sealed record GatewayCheckout(
    string ConversationId,
    string BasketId,
    Money Total,
    string Culture,
    Uri CallbackUrl,
    GatewayBuyer Buyer,
    IReadOnlyList<GatewayItem> Items);

public sealed record GatewayBuyer(string Id, string Email, string? Ip, Address Address);

public sealed record GatewayItem(string Id, string Name, string Category, Money Price);

/// <summary>Token: sağlayıcının ödeme oturumu; sonuç sonradan bununla tekrar sorulabilir.</summary>
public sealed record GatewayStart(bool Success, Uri? PaymentPageUrl, string? Token, string? Error);

public enum GatewayPaymentStatus
{
    Succeeded,
    Failed,

    /// <summary>Ödeme alındı ama dolandırıcılık incelemesinde.</summary>
    InReview,

    /// <summary>Sonuç öğrenilemedi (sağlayıcıya ulaşılamadı, imza tutmadı): hiçbir şey değiştirilmez.</summary>
    Unknown,
}

/// <summary>Sağlayıcının bildirdiği sonuç; Paid tahsil edilen tutardır.</summary>
public sealed record GatewayResult(
    GatewayPaymentStatus Status,
    string? ConversationId,
    string? BasketId,
    string? PaymentId,
    Money? Paid,
    string? Error);
