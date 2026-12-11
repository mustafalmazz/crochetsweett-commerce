using System.Security.Cryptography;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Engagement;

public enum CustomRequestStatus
{
    /// <summary>Yeni geldi, satıcı henüz bakmadı.</summary>
    New,

    /// <summary>Satıcı müşteriyle konuşuyor (fiyat, renk, süre).</summary>
    InDiscussion,

    /// <summary>Anlaşıldı; satıcı üretiyor ya da ödeme bekliyor.</summary>
    Accepted,

    /// <summary>Kapandı (tamamlandı ya da vazgeçildi).</summary>
    Closed,
}

/// <summary>
/// Özel sipariş talebi: müşteri istediği ürünü anlatır (renk, ölçü, ilham fotoğrafı), satıcı fiyat teklifi verir.
/// Teklif gizli bir bağlantıyla müşteriye gider; müşteri adresini girip ödeyince normal bir sipariş oluşur (tek satır).
/// </summary>
public sealed class CustomRequest : Entity, IAuditable
{
    public const int NameMaxLength = 100;
    public const int PhoneMaxLength = 30;
    public const int DescriptionMaxLength = 4000;
    public const int ShortTextMaxLength = 200;
    public const int SellerNoteMaxLength = 4000;
    public const int QuoteMessageMaxLength = 1000;
    public const int MaxProductionDays = 120;
    private const string NumberAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly List<CustomerPhoto> _photos = [];

    private CustomRequest()
    {
        Number = string.Empty;
        Name = string.Empty;
        Email = string.Empty;
        Description = string.Empty;
        Culture = string.Empty;
    }

    /// <summary>Müşteriye gösterilen referans: OS-2612-K7Q2M.</summary>
    public string Number { get; private set; }

    public string Name { get; private set; }

    public string Email { get; private set; }

    public string? Phone { get; private set; }

    /// <summary>İlham alınan ürün (varsa). Ürün silinse de ad kalır.</summary>
    public int? ProductId { get; private set; }

    public string? ProductName { get; private set; }

    public string Description { get; private set; }

    public string? Colors { get; private set; }

    public string? Size { get; private set; }

    public string? Budget { get; private set; }

    public string? NeededBy { get; private set; }

    /// <summary>Ülke (ISO 3166-1 alfa-2); kargo ve fiyat konuşması için.</summary>
    public string? CountryCode { get; private set; }

    public string Culture { get; private set; }

    public CustomRequestStatus Status { get; private set; }

    /// <summary>Satıcının kendi notu; müşteri görmez.</summary>
    public string? SellerNote { get; private set; }

    public IReadOnlyList<CustomerPhoto> Photos => _photos;

    /// <summary>Teklif fiyatı (kargo hariç). Teklif yoksa null.</summary>
    public decimal? QuoteAmount { get; private set; }

    public Currency? QuoteCurrency { get; private set; }

    /// <summary>Ödemeden sonra kaç günde kargoya verileceği.</summary>
    public int? QuoteProductionDays { get; private set; }

    /// <summary>Müşteriye görünen açıklama (ne yapılacak, renkler, ölçü).</summary>
    public string? QuoteMessage { get; private set; }

    /// <summary>Teklif bağlantısındaki anahtarın SHA-256 özeti.</summary>
    public string? QuoteTokenHash { get; private set; }

    /// <summary>Anahtarın sunucuda şifrelenmiş kopyası: satıcı bağlantıyı tekrar kopyalayabilsin ve e-postada gönderilebilsin.</summary>
    public string? ProtectedQuoteToken { get; private set; }

    public DateTimeOffset? QuotedAt { get; private set; }

    /// <summary>Tekliften oluşan son sipariş.</summary>
    public int? OrderId { get; private set; }

    public bool HasQuote => QuoteAmount is not null && QuoteCurrency is not null;

    public Money? QuotePrice => HasQuote ? new Money(QuoteAmount!.Value, QuoteCurrency!.Value) : null;

    /// <summary>Ödendi: teklif artık değiştirilemez.</summary>
    public bool IsQuotePaid { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static CustomRequest Create(CustomRequestDraft draft, IReadOnlyCollection<CustomerPhoto> photos, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(photos);

        var request = new CustomRequest
        {
            Number = CreateNumber(now),
            Name = Text.Required(draft.Name, NameMaxLength, EngagementErrors.Name),
            Email = Text.RequiredEmail(draft.Email, EngagementErrors.Email),
            Phone = Text.Optional(draft.Phone, PhoneMaxLength, EngagementErrors.Phone),
            ProductId = draft.ProductId,
            ProductName = draft.ProductId is null ? null : Text.Optional(draft.ProductName, ShortTextMaxLength, EngagementErrors.ShortText),
            Description = Text.Required(draft.Description, DescriptionMaxLength, EngagementErrors.Description),
            Colors = Text.Optional(draft.Colors, ShortTextMaxLength, EngagementErrors.ShortText),
            Size = Text.Optional(draft.Size, ShortTextMaxLength, EngagementErrors.ShortText),
            Budget = Text.Optional(draft.Budget, ShortTextMaxLength, EngagementErrors.ShortText),
            NeededBy = Text.Optional(draft.NeededBy, ShortTextMaxLength, EngagementErrors.ShortText),
            CountryCode = string.IsNullOrWhiteSpace(draft.CountryCode) ? null : draft.CountryCode.Trim().ToUpperInvariant(),
            Culture = EngagementErrors.Culture(draft.Culture),
            Status = CustomRequestStatus.New,
        };

        if (request.Phone is not null && request.Phone.Count(char.IsAsciiDigit) < 7)
        {
            throw new DomainException(EngagementErrors.Phone);
        }

        CustomerPhoto.AddAll(request._photos, photos);
        return request;
    }

    public void UpdateBySeller(CustomRequestStatus status, string? sellerNote)
    {
        if (!Enum.IsDefined(status))
        {
            throw new DomainException("Bilinmeyen durum.");
        }

        Status = status;
        SellerNote = Text.Optional(sellerNote, SellerNoteMaxLength, $"Not en fazla {SellerNoteMaxLength:N0} karakter olabilir.");
    }

    /// <summary>
    /// Teklifi kaydeder ya da günceller. Bağlantı anahtarı ilk teklifte üretilir ve döner (sonraki güncellemelerde null:
    /// müşterideki bağlantı geçerli kalır). Ödenmiş teklif değiştirilemez.
    /// </summary>
    public string? SetQuote(Money price, int productionDays, string? message, DateTimeOffset now)
    {
        if (IsQuotePaid)
        {
            throw new DomainException("Bu teklif ödendi; artık değiştirilemez.");
        }

        if (price.Amount <= 0 || decimal.Round(price.Amount, Money.Decimals) != price.Amount)
        {
            throw new DomainException("Teklif fiyatı sıfırdan büyük olmalı ve en fazla 2 ondalık içermeli.");
        }

        if (productionDays is < 1 or > MaxProductionDays)
        {
            throw new DomainException($"Hazırlama süresi 1 ile {MaxProductionDays} gün arasında olmalı.");
        }

        QuoteAmount = price.Amount;
        QuoteCurrency = price.Currency;
        QuoteProductionDays = productionDays;
        QuoteMessage = Text.Optional(message, QuoteMessageMaxLength, $"Açıklama en fazla {QuoteMessageMaxLength:N0} karakter olabilir.");
        QuotedAt = now;
        if (Status is CustomRequestStatus.New or CustomRequestStatus.Closed)
        {
            Status = CustomRequestStatus.InDiscussion;
        }

        if (QuoteTokenHash is not null)
        {
            return null;
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        QuoteTokenHash = HashToken(token);
        return token;
    }

    public void KeepProtectedQuoteToken(string protectedToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedToken);
        ProtectedQuoteToken = protectedToken;
    }

    /// <summary>Teklif bağlantısının anahtarını sabit zamanlı karşılaştırır.</summary>
    public bool HasQuoteToken(string? token) =>
        !string.IsNullOrEmpty(token)
        && QuoteTokenHash is not null
        && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(HashToken(token)),
            System.Text.Encoding.ASCII.GetBytes(QuoteTokenHash));

    /// <summary>Müşteri teklifi kabul edip sipariş açtı (henüz ödenmedi).</summary>
    public void LinkOrder(int orderId) => OrderId = orderId;

    /// <summary>Tekliften açılan sipariş ödendi.</summary>
    public void MarkQuotePaid()
    {
        IsQuotePaid = true;
        Status = CustomRequestStatus.Accepted;
    }

    /// <summary>Numara çakışırsa (çok düşük olasılık) servis yeniden üretir.</summary>
    public void RegenerateNumber(DateTimeOffset now) => Number = CreateNumber(now);

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    private static string CreateNumber(DateTimeOffset now) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"OS-{now.UtcDateTime:yyMM}-{RandomNumberGenerator.GetString(NumberAlphabet, 5)}");
}

/// <summary>Formdan gelen talep (doğrulanmamış).</summary>
public sealed record CustomRequestDraft(
    string? Name,
    string? Email,
    string? Phone,
    int? ProductId,
    string? ProductName,
    string? Description,
    string? Colors,
    string? Size,
    string? Budget,
    string? NeededBy,
    string? CountryCode,
    string Culture);
