using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Content;

/// <summary>
/// Sitenin tek kayıtlık "künyesi": Hakkımızda metni ve fotoğrafı, müşterinin ulaşacağı iletişim bilgileri.
/// Hakkımızda metni yasal metinlerle aynı düz metin biçimindedir (bkz. <see cref="LegalDocument"/>).
/// </summary>
public sealed class SiteProfile : Entity, IAuditable
{
    public const int AboutMaxLength = 20_000;
    public const int EmailMaxLength = 254;
    public const int InstagramMaxLength = 30;

    private SiteProfile()
    {
        AboutTr = string.Empty;
        AboutEn = string.Empty;
    }

    public string AboutTr { get; private set; }

    public string AboutEn { get; private set; }

    /// <summary>Hakkımızda fotoğrafı (IImageService public id).</summary>
    public string? AboutImagePublicId { get; private set; }

    public int? AboutImageWidth { get; private set; }

    public int? AboutImageHeight { get; private set; }

    /// <summary>Uluslararası biçimde, sadece rakam (ör. 905321234567). wa.me bağlantısı bundan üretilir.</summary>
    public string? WhatsAppNumber { get; private set; }

    public string? ContactEmail { get; private set; }

    /// <summary>Instagram kullanıcı adı, @ olmadan.</summary>
    public string? InstagramHandle { get; private set; }

    /// <summary>İletişim sayfasında ve yasal metinlerde geçen işletme bilgileri.</summary>
    public BusinessInfo Business { get; private set; } = BusinessInfo.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public bool HasAbout => AboutTr.Length > 0 && AboutEn.Length > 0;

    public static SiteProfile Create() => new();

    public void UpdateAbout(string? aboutTr, string? aboutEn)
    {
        var tr = Text.Normalize(aboutTr);
        var en = Text.Normalize(aboutEn);
        if (tr.Length > AboutMaxLength || en.Length > AboutMaxLength)
        {
            throw new DomainException($"Metin en fazla {AboutMaxLength:N0} karakter olabilir.");
        }

        AboutTr = tr;
        AboutEn = en;
    }

    /// <summary>Fotoğrafı değiştirir; eski fotoğrafın public id'sini döndürür (depodan silinmesi için).</summary>
    public string? SetAboutImage(string? publicId, int width, int height)
    {
        var previous = AboutImagePublicId;
        AboutImagePublicId = string.IsNullOrWhiteSpace(publicId) ? null : publicId;
        AboutImageWidth = AboutImagePublicId is null ? null : width;
        AboutImageHeight = AboutImagePublicId is null ? null : height;
        AboutFocusX = 50;
        AboutFocusY = 50;
        return previous;
    }

    /// <summary>Hakkımızda fotoğrafının odak noktası (yüzde). Fotoğraf her yerde farklı şekle kırpılır; bu nokta görünür kalır.</summary>
    public int AboutFocusX { get; private set; } = 50;

    public int AboutFocusY { get; private set; } = 50;

    public void SetAboutFocus(int x, int y)
    {
        AboutFocusX = Math.Clamp(x, 0, 100);
        AboutFocusY = Math.Clamp(y, 0, 100);
    }

    public void UpdateContact(string? whatsApp, string? email, string? instagram)
    {
        WhatsAppNumber = NormalizeWhatsApp(whatsApp);
        ContactEmail = NormalizeEmail(email);
        InstagramHandle = NormalizeInstagram(instagram);
    }

    public void UpdateBusiness(BusinessInfo business)
    {
        ArgumentNullException.ThrowIfNull(business);
        Business = business.Normalize();
    }

    /// <summary>"+90 532 123 45 67", "0090...", "0532..." gibi yazımları 905321234567 biçimine çevirir.</summary>
    public static string? NormalizeWhatsApp(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var digits = new string([.. value.Where(char.IsAsciiDigit)]);
        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }
        else if (digits.StartsWith('0') && digits.Length == 11)
        {
            // Türkiye'de alışılmış yazım: 0532 123 45 67.
            digits = "90" + digits[1..];
        }

        if (digits.Length is < 10 or > 15 || value.Any(c => char.IsLetter(c)))
        {
            throw new DomainException("WhatsApp numarasını ülke koduyla yazın (ör. +90 532 123 45 67).");
        }

        return digits;
    }

    private static string? NormalizeEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var email = value.Trim();
        if (email.Length > EmailMaxLength || !Text.IsEmail(email))
        {
            throw new DomainException("Geçerli bir e-posta adresi yazın.");
        }

        return email;
    }

    private static string? NormalizeInstagram(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var handle = value.Trim();
        const string prefix = "instagram.com/";
        var at = handle.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            handle = handle[(at + prefix.Length)..];
        }

        handle = handle.TrimStart('@').TrimEnd('/');
        if (handle.Length is 0 or > InstagramMaxLength || !handle.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_'))
        {
            throw new DomainException("Instagram kullanıcı adını yazın (ör. crochetsweett).");
        }

        return handle;
    }
}
