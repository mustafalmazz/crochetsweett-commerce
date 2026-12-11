using System.Security.Cryptography;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Ordering;

public enum OrderStatus
{
    PendingPayment,
    Paid,
    InProduction,
    Shipped,
    Delivered,
    Cancelled,
    Refunded,
}

/// <summary>
/// Sipariş. Ürün adı, seçenekler, fiyat ve görsel sipariş anında kopyalanır (snapshot); ürün sonradan değişse de
/// sipariş değişmez. Misafir müşteri siparişe sipariş numarası + gizli erişim anahtarıyla ulaşır; veritabanında
/// anahtarın sadece SHA-256 özeti tutulur.
/// </summary>
public sealed class Order : Entity, IAuditable
{
    public const int EmailMaxLength = 254;
    public const int NoteMaxLength = 500;

    /// <summary>Karışabilecek karakterler (0/O, 1/I/L) yok: telefonda okunabilir.</summary>
    private const string NumberAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    private static readonly Dictionary<OrderStatus, OrderStatus[]> AllowedTransitions = new()
    {
        [OrderStatus.PendingPayment] = [OrderStatus.Paid, OrderStatus.Cancelled],
        [OrderStatus.Paid] = [OrderStatus.InProduction, OrderStatus.Shipped, OrderStatus.Cancelled, OrderStatus.Refunded],
        [OrderStatus.InProduction] = [OrderStatus.Shipped, OrderStatus.Cancelled, OrderStatus.Refunded],
        [OrderStatus.Shipped] = [OrderStatus.Delivered, OrderStatus.Refunded],
        [OrderStatus.Delivered] = [OrderStatus.Refunded],
        [OrderStatus.Cancelled] = [],
        [OrderStatus.Refunded] = [],
    };

    private readonly List<OrderLine> _lines = [];
    private readonly List<OrderStatusChange> _statusChanges = [];
    private readonly List<Payment> _payments = [];

    private Order()
    {
        Number = string.Empty;
        AccessTokenHash = string.Empty;
        Culture = string.Empty;
        Email = string.Empty;
        ShippingAddress = Address.Empty;
    }

    /// <summary>Müşteriye gösterilen numara: "CS-2612-7KQ4M" (yıl+ay, sonra rastgele). Sıralı değil: sipariş hacmini ele vermez.</summary>
    public string Number { get; private set; }

    public string AccessTokenHash { get; private set; }

    /// <summary>
    /// Erişim anahtarının sunucu tarafında şifrelenmiş hâli (Data Protection). Sadece sonradan gönderilen e-postalardaki
    /// sipariş bağlantısı için; eski siparişlerde boş olabilir.
    /// </summary>
    public string? ProtectedAccessToken { get; private set; }

    public OrderStatus Status { get; private set; }

    public Currency Currency { get; private set; }

    /// <summary>Siparişin verildiği dil ("en" | "tr"); e-postalar bu dilde gider.</summary>
    public string Culture { get; private set; }

    public string Email { get; private set; }

    public Address ShippingAddress { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal ShippingTotal { get; private set; }

    public decimal Total { get; private set; }

    public string? CustomerNote { get; private set; }

    public string? Carrier { get; private set; }

    public string? TrackingNumber { get; private set; }

    /// <summary>Mesafeli satış sözleşmesi ve ön bilgilendirme formunun onaylandığı an (yasal kayıt).</summary>
    public DateTimeOffset TermsAcceptedAt { get; private set; }

    /// <summary>Üyelik eklenince dolacak; şimdilik her sipariş misafir.</summary>
    public int? CustomerId { get; private set; }

    public IReadOnlyList<OrderLine> Lines => _lines;

    public IReadOnlyList<OrderStatusChange> StatusChanges => _statusChanges;

    public IReadOnlyList<Payment> Payments => _payments;

    public Money SubtotalMoney => new(Subtotal, Currency);

    public Money ShippingMoney => new(ShippingTotal, Currency);

    public Money TotalMoney => new(Total, Currency);

    /// <summary>En uzun üretim süresi (kargoya veriliş tahmini için).</summary>
    public int ProductionDaysMax => _lines.Count == 0 ? 0 : _lines.Max(l => l.ProductionDaysMax);

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Siparişin oluşturulduğu sepet: ödeme onaylanınca bu sepet boşaltılır (yabancı anahtar yok, sepet silinmiş olabilir).</summary>
    public Guid? CartId { get; private set; }

    /// <summary>
    /// "Ödeme bekleniyor" durumunda sipariş açar. Dönen erişim anahtarı sadece bu an bilinir (müşteriye bağlantıyla verilir);
    /// siparişte yalnızca özeti saklanır.
    /// </summary>
    public static (Order Order, string AccessToken) Place(
        string culture,
        string email,
        Address shippingAddress,
        IReadOnlyCollection<OrderLine> lines,
        Money shipping,
        string? customerNote,
        DateTimeOffset now,
        Guid? cartId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentNullException.ThrowIfNull(shippingAddress);
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            throw new DomainException("Sipariş en az bir ürün içermeli.");
        }

        var currency = shipping.Currency;
        var subtotal = Money.Zero(currency);
        foreach (var line in lines)
        {
            subtotal += line.LineTotalIn(currency);
        }

        var note = string.IsNullOrWhiteSpace(customerNote) ? null : customerNote.Trim();
        if (note?.Length > NoteMaxLength)
        {
            throw new DomainException($"Sipariş notu en fazla {NoteMaxLength} karakter olabilir.");
        }

        var token = CreateToken();
        var order = new Order
        {
            Number = CreateNumber(now),
            AccessTokenHash = HashToken(token),
            Status = OrderStatus.PendingPayment,
            Currency = currency,
            Culture = culture,
            Email = email.Trim(),
            ShippingAddress = shippingAddress,
            Subtotal = subtotal.Amount,
            ShippingTotal = shipping.Amount,
            Total = (subtotal + shipping).Amount,
            CustomerNote = note,
            TermsAcceptedAt = now,
            CartId = cartId,
        };
        order._lines.AddRange(lines);
        return (order, token);
    }

    /// <summary>Erişim anahtarının şifreli kopyasını saklar (e-posta bağlantıları için).</summary>
    public void KeepProtectedAccessToken(string protectedToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedToken);
        ProtectedAccessToken = protectedToken;
    }

    /// <summary>Sipariş numarası çakışırsa (çok düşük olasılık) yeni numara üretir.</summary>
    public void RegenerateNumber(DateTimeOffset now) => Number = CreateNumber(now);

    /// <summary>Erişim anahtarını sabit zamanlı karşılaştırır.</summary>
    public bool HasAccessToken(string? token) =>
        !string.IsNullOrEmpty(token)
        && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(HashToken(token)),
            System.Text.Encoding.ASCII.GetBytes(AccessTokenHash));

    public bool CanChangeTo(OrderStatus to) => AllowedTransitions[Status].Contains(to);

    public IReadOnlyList<OrderStatus> NextStatuses => AllowedTransitions[Status];

    /// <summary>Durum geçişi; izin verilmeyen geçiş reddedilir ve her geçiş geçmişe yazılır.</summary>
    public void ChangeStatus(OrderStatus to, DateTimeOffset at, string? note = null)
    {
        if (!CanChangeTo(to))
        {
            throw new DomainException($"Sipariş \"{Status}\" durumundan \"{to}\" durumuna geçemez.");
        }

        _statusChanges.Add(new OrderStatusChange(Status, to, at, string.IsNullOrWhiteSpace(note) ? null : note.Trim()));
        Status = to;
    }

    public void MarkShipped(string carrier, string trackingNumber, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carrier);
        ArgumentException.ThrowIfNullOrWhiteSpace(trackingNumber);
        ChangeStatus(OrderStatus.Shipped, at);
        Carrier = carrier.Trim();
        TrackingNumber = trackingNumber.Trim();
    }

    /// <summary>Ödeme denemesi açar (her deneme ayrı satır). Sadece ödeme bekleyen siparişte.</summary>
    public Payment StartPayment(string provider, string conversationId)
    {
        if (Status != OrderStatus.PendingPayment)
        {
            throw new DomainException("Bu sipariş ödeme beklemiyor.");
        }

        var payment = new Payment(provider, conversationId, TotalMoney);
        _payments.Add(payment);
        return payment;
    }

    /// <summary>
    /// Sağlayıcıdan sunucu tarafında doğrulanmış başarılı ödeme. Tutar ve para birimi siparişle birebir eşleşmeli.
    /// Aynı bildirim ikinci kez gelirse (sipariş zaten ödenmiş) hiçbir şey yapmaz ve false döner (idempotent).
    /// </summary>
    public bool ConfirmPayment(string conversationId, string providerPaymentId, Money paid, DateTimeOffset at)
    {
        var payment = _payments.FirstOrDefault(p => string.Equals(p.ConversationId, conversationId, StringComparison.Ordinal))
            ?? throw new DomainException("Ödeme denemesi bulunamadı.");

        if (payment.Status == PaymentStatus.Succeeded)
        {
            return false;
        }

        if (paid != TotalMoney)
        {
            payment.Fail();
            throw new DomainException($"Ödenen tutar ({paid.Amount} {paid.Currency}) sipariş toplamıyla ({Total} {Currency}) eşleşmiyor.");
        }

        payment.Succeed(providerPaymentId);
        if (Status == OrderStatus.PendingPayment)
        {
            ChangeStatus(OrderStatus.Paid, at);
        }

        return true;
    }

    /// <summary>Sağlayıcı ödeme sayfasını açtı; dönen oturum anahtarı denemeye yazılır.</summary>
    public void AttachPaymentToken(string conversationId, string token) =>
        (_payments.FirstOrDefault(p => string.Equals(p.ConversationId, conversationId, StringComparison.Ordinal))
            ?? throw new DomainException("Ödeme denemesi bulunamadı.")).AttachToken(token);

    public void FailPayment(string conversationId) =>
        _payments.FirstOrDefault(p => string.Equals(p.ConversationId, conversationId, StringComparison.Ordinal) && p.Status == PaymentStatus.Pending)?.Fail();

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    private static string CreateToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string CreateNumber(DateTimeOffset now) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"CS-{now.UtcDateTime:yyMM}-{RandomNumberGenerator.GetString(NumberAlphabet, 5)}");
}
