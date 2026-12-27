using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Content;

/// <summary>
/// Satıcının yasal künyesi. İletişim sayfasında görünür ve yasal metinlerdeki işaretlerin yerine geçer; satıcı tek yerden yazar.
/// Hepsi isteğe bağlı saklanır, hangilerinin eksik olduğu yayına hazırlık listesinde gösterilir.
/// </summary>
public sealed record BusinessInfo
{
    public const int NameMaxLength = 200;
    public const int AddressMaxLength = 500;
    public const int ShortMaxLength = 100;
    public const int KepMaxLength = 254;

    public static BusinessInfo Empty { get; } = new();

    /// <summary>Şahıs şirketinde ad soyad, şirkette unvan.</summary>
    public string? LegalName { get; init; }

    public string? TaxOffice { get; init; }

    /// <summary>10 haneli vergi numarası ya da 11 haneli TC kimlik numarası; sadece rakam.</summary>
    public string? TaxNumber { get; init; }

    /// <summary>16 hane; şahıs şirketlerinde çoğunlukla yoktur.</summary>
    public string? MersisNumber { get; init; }

    public string? Address { get; init; }

    public string? Phone { get; init; }

    /// <summary>Kayıtlı elektronik posta.</summary>
    public string? KepAddress { get; init; }

    /// <summary>Türkiye içi iadelerin gönderileceği anlaşmalı kargo firması (ücreti satıcı öder).</summary>
    public string? ReturnCarrier { get; init; }

    /// <summary>Sitenin barındırıldığı firma ve ülke (KVKK metninde geçer).</summary>
    public string? HostingCompany { get; init; }

    /// <summary>Boşlukları temizler, biçimi denetler. Boş alan null olur.</summary>
    public BusinessInfo Normalize() => new()
    {
        LegalName = Clean(LegalName, NameMaxLength, "Ad ya da unvan"),
        TaxOffice = Clean(TaxOffice, ShortMaxLength, "Vergi dairesi"),
        TaxNumber = Digits(TaxNumber, "Vergi numarası 10 haneli olmalı (TC kimlik numarası kullanılıyorsa 11).", 10, 11),
        MersisNumber = Digits(MersisNumber, "MERSİS numarası 16 haneli olmalı; yoksa boş bırakın.", 16),
        Address = Clean(Address, AddressMaxLength, "Adres"),
        Phone = PhoneOf(Phone),
        KepAddress = Kep(KepAddress),
        ReturnCarrier = Clean(ReturnCarrier, ShortMaxLength, "İade kargo firması"),
        HostingCompany = Clean(HostingCompany, ShortMaxLength, "Hosting firması"),
    };

    private static string? Clean(string? value, int maxLength, string label)
    {
        // Yasal metinde tek satırda durur: satır sonları boşluğa çevrilir.
        var text = string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > maxLength)
        {
            throw new DomainException($"{label} en fazla {maxLength} karakter olabilir.");
        }

        return text.Length == 0 ? null : text;
    }

    private static string? Digits(string? value, string message, params int[] lengths)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        return text.All(char.IsAsciiDigit) && lengths.Contains(text.Length) ? text : throw new DomainException(message);
    }

    private static string? PhoneOf(string? value)
    {
        var text = Clean(value, 30, "Telefon");
        return text is null || (text.Count(char.IsAsciiDigit) >= 7 && text.All(c => char.IsAsciiDigit(c) || c is ' ' or '+' or '(' or ')' or '-'))
            ? text
            : throw new DomainException("Telefon numarasını rakamla yazın (ör. 0532 123 45 67).");
    }

    private static string? Kep(string? value)
    {
        var text = Clean(value, KepMaxLength, "KEP adresi");
        return text is null || Text.IsEmail(text) ? text : throw new DomainException("KEP adresi e-posta biçiminde olmalı (ör. adiniz@hs01.kep.tr).");
    }
}
