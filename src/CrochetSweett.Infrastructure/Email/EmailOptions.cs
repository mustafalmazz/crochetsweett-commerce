namespace CrochetSweett.Infrastructure.Email;

/// <summary>
/// "Email" ayar bölümü. Şifre asla repoya yazılmaz (user-secrets / hosting ortam değişkeni).
/// Host boşsa ve PickupDirectory doluysa e-postalar o klasöre .eml olarak yazılır (geliştirme için).
/// İkisi de boşsa e-postalar giden kutusunda bekler; ayar yapılınca cron gönderir.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    /// <summary>STARTTLS / SSL. Canlıda açık kalmalı.</summary>
    public bool EnableSsl { get; set; } = true;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    /// <summary>Gönderen adresi (alan adınızdan, ör. siparis@crochetsweett.com).</summary>
    public string? FromAddress { get; set; }

    public string FromName { get; set; } = "CrochetSweett";

    /// <summary>Satıcı bildirimlerinin gideceği adres; boşsa site künyesindeki iletişim e-postası.</summary>
    public string? SellerAddress { get; set; }

    /// <summary>Geliştirme: SMTP yerine bu klasöre .eml yaz.</summary>
    public string? PickupDirectory { get; set; }

    public bool SmtpConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(FromAddress);

    public bool PickupConfigured => !string.IsNullOrWhiteSpace(PickupDirectory);
}
