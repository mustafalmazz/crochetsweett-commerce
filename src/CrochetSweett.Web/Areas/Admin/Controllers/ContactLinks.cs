using System.Globalization;
using System.Text;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>Sipariş ekranında müşteriye tek dokunuşla ulaşmak için arama ve WhatsApp bağlantıları.</summary>
public static class ContactLinks
{
    /// <summary>"tel:" bağlantısı için: başta + kalır, rakam dışındakiler atılır.</summary>
    public static string Tel(string phone)
    {
        ArgumentNullException.ThrowIfNull(phone);
        var digits = Digits(phone);
        return phone.TrimStart().StartsWith('+') ? "+" + digits : digits;
    }

    /// <summary>
    /// wa.me numarası (ülke koduyla, sadece rakam). Türkiye'de yaygın "0532…" yazımı 90 ile başlatılır; "00" uluslararası öneki atılır.
    /// Numara çok kısaysa null (bağlantı gösterilmez).
    /// </summary>
    public static string? WhatsAppNumber(string phone, string countryCode)
    {
        ArgumentNullException.ThrowIfNull(phone);
        var digits = Digits(phone);
        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }
        else if (!phone.TrimStart().StartsWith('+') && string.Equals(countryCode, "TR", StringComparison.OrdinalIgnoreCase))
        {
            digits = digits.StartsWith('0') ? "90" + digits[1..] : digits.StartsWith("90", StringComparison.Ordinal) ? digits : "90" + digits;
        }

        return digits.Length >= 8 ? digits : null;
    }

    /// <summary>Müşterinin dilinde hazır ilk cümle.</summary>
    public static string WhatsAppGreeting(string orderNumber, string culture) =>
        string.Equals(culture, "tr", StringComparison.OrdinalIgnoreCase)
            ? string.Create(CultureInfo.InvariantCulture, $"Merhaba, CrochetSweett'ten {orderNumber} numaralı siparişiniz hakkında yazıyorum.")
            : string.Create(CultureInfo.InvariantCulture, $"Hello, this is CrochetSweett about your order {orderNumber}.");

    private static string Digits(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (c is >= '0' and <= '9')
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}
