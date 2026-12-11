using System.Net.Mail;

namespace CrochetSweett.Domain.Common;

/// <summary>Müşteri ve satıcı girdileri için ortak metin kuralları.</summary>
public static class Text
{
    /// <summary>Satır sonlarını \n yapar, baştaki/sondaki boşluğu atar; boşsa "".</summary>
    public static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

    /// <summary>Boş olmayan ve en fazla <paramref name="max"/> karakter metin; değilse alan mesajıyla DomainException.</summary>
    public static string Required(string? value, int max, string message)
    {
        var text = Normalize(value);
        if (text.Length == 0 || text.Length > max)
        {
            throw new DomainException(message);
        }

        return text;
    }

    /// <summary>İsteğe bağlı metin: boşsa null, uzunsa DomainException.</summary>
    public static string? Optional(string? value, int max, string message)
    {
        var text = Normalize(value);
        if (text.Length > max)
        {
            throw new DomainException(message);
        }

        return text.Length == 0 ? null : text;
    }

    public static bool IsEmail(string value) =>
        MailAddress.TryCreate(value, out var address)
        && string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase)
        && value.Contains('.', StringComparison.Ordinal);

    public static string RequiredEmail(string? value, string message)
    {
        var email = Normalize(value);
        if (email.Length is 0 or > 254 || !IsEmail(email))
        {
            throw new DomainException(message);
        }

        return email;
    }
}
