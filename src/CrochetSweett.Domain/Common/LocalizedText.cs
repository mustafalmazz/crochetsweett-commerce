namespace CrochetSweett.Domain.Common;

/// <summary>
/// İki dilli metin (EN/TR). Veritabanında iki kolon olarak saklanır (ör. Name_En, Name_Tr).
/// Boş değer kabul edilir (taslak ürünler); zorunluluk yayınlama kurallarında denetlenir.
/// </summary>
public sealed record LocalizedText
{
    public LocalizedText(string en, string tr)
    {
        En = (en ?? string.Empty).Trim();
        Tr = (tr ?? string.Empty).Trim();
    }

    public static LocalizedText Empty { get; } = new(string.Empty, string.Empty);

    public string En { get; }

    public string Tr { get; }

    public bool IsComplete => En.Length > 0 && Tr.Length > 0;

    public bool IsEmpty => En.Length == 0 && Tr.Length == 0;

    /// <summary>İstenen dili döndürür; o dil boşsa diğerine düşer.</summary>
    public string Get(string culture)
    {
        var preferTurkish = culture.StartsWith("tr", StringComparison.OrdinalIgnoreCase);
        var value = preferTurkish ? Tr : En;
        return value.Length > 0 ? value : (preferTurkish ? En : Tr);
    }
}
