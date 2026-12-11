using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Engagement;

/// <summary>İletişim formundan gelen mesaj. Satıcı admin'den okur, e-posta ya da WhatsApp ile döner, "yanıtlandı" işaretler.</summary>
public sealed class ContactMessage : Entity
{
    public const int NameMaxLength = 100;
    public const int MessageMaxLength = 4000;
    public const int OrderNumberMaxLength = 32;

    private ContactMessage()
    {
        Name = string.Empty;
        Email = string.Empty;
        Message = string.Empty;
        Culture = string.Empty;
    }

    public string Name { get; private set; }

    public string Email { get; private set; }

    public string? OrderNumber { get; private set; }

    public string Message { get; private set; }

    /// <summary>Müşterinin yazdığı dil (en|tr): satıcı aynı dilde döner.</summary>
    public string Culture { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? HandledAt { get; private set; }

    public bool IsHandled => HandledAt is not null;

    /// <summary>Hata mesajları kod (Validation.*) olarak döner: vitrin müşterinin dilinde gösterir.</summary>
    public static ContactMessage Create(string? name, string? email, string? orderNumber, string? message, string culture, DateTimeOffset now) =>
        new()
        {
            Name = Text.Required(name, NameMaxLength, EngagementErrors.Name),
            Email = Text.RequiredEmail(email, EngagementErrors.Email),
            OrderNumber = Text.Optional(orderNumber, OrderNumberMaxLength, EngagementErrors.OrderNumber)?.ToUpperInvariant(),
            Message = Text.Required(message, MessageMaxLength, EngagementErrors.Message),
            Culture = EngagementErrors.Culture(culture),
            CreatedAt = now,
        };

    public void MarkHandled(bool handled, DateTimeOffset now) => HandledAt = handled ? HandledAt ?? now : null;
}

/// <summary>
/// Müşteri formlarının hata kodları. Domain dil bilmez; Web katmanı bu kodları resx anahtarı olarak çevirir
/// (her kod için SharedResource'ta karşılık vardır).
/// </summary>
public static class EngagementErrors
{
    public const string Name = "Validation.Name";
    public const string Email = "Validation.Email";
    public const string OrderNumber = "Validation.OrderNumber";
    public const string Message = "Validation.Message";
    public const string Description = "Validation.Description";
    public const string ShortText = "Validation.ShortText";
    public const string Phone = "Validation.Phone";
    public const string Rating = "Validation.Rating";
    public const string ReviewBody = "Validation.ReviewBody";
    public const string Photos = "Validation.Photos";

    internal static string Culture(string culture) =>
        culture is "tr" or "en" ? culture : throw new DomainException("Bilinmeyen dil.");
}
