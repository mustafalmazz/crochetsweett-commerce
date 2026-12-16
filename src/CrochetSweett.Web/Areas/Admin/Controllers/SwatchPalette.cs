namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>Seçenek değeri için hazır iplik rengi. Hex büyük harfli #RRGGBB'dir (SwatchHex olarak aynen kaydedilir).</summary>
public sealed record SwatchColor(string Name, string Hex)
{
    /// <summary>CSS sınıfı için "#" işaretsiz hex (admin.css içindeki <c>.swc-RRGGBB</c>).</summary>
    public string CssKey => Hex[1..];
}

public static class SwatchPalette
{
    /// <summary>Başka renk seçicinin başlangıç değeri (marka rengi).</summary>
    public const string CustomDefault = "#B8336A";

    public static readonly IReadOnlyList<SwatchColor> All =
    [
        new("Beyaz", "#FFFFFF"),
        new("Krem", "#F5EBDC"),
        new("Bej", "#D9C3A5"),
        new("Kahve", "#6F4E37"),
        new("Siyah", "#1F1F1F"),
        new("Gri", "#9A9A9A"),
        new("Kırmızı", "#D32F2F"),
        new("Bordo", "#7B1E3A"),
        new("Pembe", "#F06292"),
        new("Pudra", "#F3CFC6"),
        new("Mor", "#7B3FA0"),
        new("Lila", "#C8A2C8"),
        new("Lacivert", "#1F2A5A"),
        new("Mavi", "#1E6FD9"),
        new("Bebek mavisi", "#A7D3F5"),
        new("Turkuaz", "#20B2AA"),
        new("Yeşil", "#3E8E41"),
        new("Mint", "#A8E6CF"),
        new("Hardal", "#D9A21B"),
        new("Turuncu", "#F28C28"),
    ];

    /// <summary>Hex hazır paletteyse rengi döner (büyük/küçük harf fark etmez).</summary>
    public static SwatchColor? Find(string? hex) =>
        hex is null ? null : All.FirstOrDefault(c => string.Equals(c.Hex, hex, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Renk seçici (Shared/_SwatchPicker). IdPrefix sayfada benzersiz olmalı (etiketler için).</summary>
public sealed record SwatchPickerModel(string IdPrefix, string? Selected);
