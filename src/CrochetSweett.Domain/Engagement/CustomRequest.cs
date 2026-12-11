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
/// Özel sipariş talebi: müşteri istediği ürünü anlatır (renk, ölçü, ilham fotoğrafı), satıcı iletişime geçip teklif verir.
/// Ödeme bu ilk sürümde site dışında konuşulur; talep numarası iki tarafın ortak referansıdır.
/// </summary>
public sealed class CustomRequest : Entity, IAuditable
{
    public const int NameMaxLength = 100;
    public const int PhoneMaxLength = 30;
    public const int DescriptionMaxLength = 4000;
    public const int ShortTextMaxLength = 200;
    public const int SellerNoteMaxLength = 4000;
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

    /// <summary>Numara çakışırsa (çok düşük olasılık) servis yeniden üretir.</summary>
    public void RegenerateNumber(DateTimeOffset now) => Number = CreateNumber(now);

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
