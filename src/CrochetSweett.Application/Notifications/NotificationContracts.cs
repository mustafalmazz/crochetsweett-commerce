using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;

namespace CrochetSweett.Application.Notifications;

/// <summary>Gönderilecek e-posta türleri. Müşteriye gidenler müşterinin dilinde, satıcıya gidenler Türkçe.</summary>
public enum EmailKind
{
    /// <summary>Müşteri: ödeme alındı, sipariş onaylandı.</summary>
    OrderConfirmed,

    /// <summary>Müşteri: ürününüz örülmeye başladı.</summary>
    OrderInProduction,

    /// <summary>Müşteri: kargoya verildi (firma + takip no).</summary>
    OrderShipped,

    /// <summary>Müşteri: özel sipariş teklifiniz hazır (ödeme bağlantısıyla).</summary>
    CustomQuoteReady,

    /// <summary>Satıcı: yeni ödenmiş sipariş.</summary>
    SellerNewOrder,

    /// <summary>Satıcı: iletişim formundan yeni mesaj (yanıt adresi müşteri).</summary>
    SellerNewMessage,

    /// <summary>Satıcı: yeni özel sipariş talebi.</summary>
    SellerNewCustomRequest,

    /// <summary>Satıcı: onay bekleyen yeni yorum.</summary>
    SellerNewReview,
}

/// <summary>Admin listesi için giden kutusu satırı. Status: Pending | Sent | Failed | Skipped.</summary>
public sealed record OutboxEmailView(long Id, EmailKind Kind, int ReferenceId, string? Recipient, string Status, int Attempts, string? LastError, DateTimeOffset CreatedAt, DateTimeOffset? SentAt);

/// <summary>Giden kutusunda bekleyen e-posta. Recipient null ise satıcıya gider.</summary>
public sealed record PendingEmail(long Id, EmailKind Kind, int ReferenceId, string Culture, string? Recipient, int Attempts);

/// <summary>
/// E-posta giden kutusu. İş kaydıyla aynı işlemde (transaction) kuyruğa yazılır; gönderim istek bittikten sonra ve
/// bakım cron'unda yapılır. Böylece SMTP yavaş ya da kapalıyken sipariş/ödeme etkilenmez, e-posta kaybolmaz.
/// </summary>
public interface IEmailOutbox
{
    /// <summary>Gönderim zamanı gelmiş e-postaları sırayla verir.</summary>
    Task<IReadOnlyList<PendingEmail>> ListDueAsync(int max, CancellationToken cancellationToken = default);

    Task<bool> AnyDueAsync(CancellationToken cancellationToken = default);

    /// <summary>Son e-postalar (admin ekranı).</summary>
    Task<IReadOnlyList<OutboxEmailView>> ListRecentAsync(int max, CancellationToken cancellationToken = default);

    /// <summary>Bırakılmış (Failed) e-postayı yeniden kuyruğa alır.</summary>
    Task<bool> RetryAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gönderim hakkını alır (gönderim zamanını birkaç dakika ileri atarak). Aynı e-postayı aynı anda iki istek
    /// göndermesin diye; false ise başkası aldı.
    /// </summary>
    Task<bool> TryClaimAsync(long id, CancellationToken cancellationToken = default);

    Task MarkSentAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Hata: artan beklemeyle tekrar denenir; çok denemeden sonra bırakılır.</summary>
    Task MarkFailedAsync(long id, string failure, CancellationToken cancellationToken = default);

    /// <summary>Gönderilmeyecek (ör. satıcı adresi yok): tekrar denenmez.</summary>
    Task MarkSkippedAsync(long id, string reason, CancellationToken cancellationToken = default);
}

/// <summary>Bir e-posta (gönderime hazır).</summary>
public sealed record EmailEnvelope(string To, string Subject, string HtmlBody, string TextBody, string? ReplyTo = null);

public interface IEmailSender
{
    /// <summary>SMTP ya da geliştirme klasörü ayarlı mı (değilse e-postalar kuyrukta bekler).</summary>
    bool IsConfigured { get; }

    /// <summary>Gerçek SMTP ayarlı (geliştirme klasörü değil).</summary>
    bool IsLive { get; }

    /// <summary>Satıcı bildirimlerinin gideceği adres (ayar yoksa site künyesindeki e-posta).</summary>
    Task<string?> SellerAddressAsync(CancellationToken cancellationToken = default);

    Task SendAsync(EmailEnvelope email, CancellationToken cancellationToken = default);
}

// ---- E-posta içerikleri için veri

public sealed record OrderEmailLine(string Name, string Options, string? ImageUrl, int Quantity, Money LineTotal);

/// <summary>AccessKey: sipariş sayfası bağlantısının anahtarı (çözülemezse null; bağlantısız gönderilir).</summary>
public sealed record OrderEmailData(
    int Id,
    string Number,
    OrderStatus Status,
    string Culture,
    string Email,
    string? AccessKey,
    Address ShippingAddress,
    IReadOnlyList<OrderEmailLine> Lines,
    Money Subtotal,
    Money Shipping,
    Money Total,
    int ProductionDaysMax,
    string? CustomerNote,
    string? Carrier,
    string? TrackingNumber,
    DateTimeOffset PlacedAt);

public sealed record MessageEmailData(int Id, string Name, string Email, string? OrderNumber, string Message, string Culture, DateTimeOffset CreatedAt);

public sealed record CustomRequestEmailData(
    int Id,
    string Number,
    string Name,
    string Email,
    string? Phone,
    string? CountryCode,
    string Culture,
    string? ProductName,
    string Description,
    string? Colors,
    string? Size,
    string? Budget,
    string? NeededBy,
    int PhotoCount,
    Money? QuotePrice,
    int? QuoteProductionDays,
    string? QuoteMessage,
    string? QuoteKey,
    DateTimeOffset CreatedAt);

public sealed record ReviewEmailData(int Id, string ProductName, string OrderNumber, int Rating, string AuthorName, string Body, int PhotoCount);

/// <summary>E-posta içeriği için okuma (kayıt silinmişse null: e-posta atlanır).</summary>
public interface INotificationData
{
    Task<OrderEmailData?> OrderAsync(int id, CancellationToken cancellationToken = default);

    Task<MessageEmailData?> MessageAsync(int id, CancellationToken cancellationToken = default);

    Task<CustomRequestEmailData?> CustomRequestAsync(int id, CancellationToken cancellationToken = default);

    Task<ReviewEmailData?> ReviewAsync(int id, CancellationToken cancellationToken = default);
}
