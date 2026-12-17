using System.Globalization;

namespace CrochetSweett.Web.Content;

/// <summary>
/// Satıcının seçtiği odak noktasını CSS sınıflarına çevirir ("has-focus fx-35 fy-60"; %5 adımlı). CSP inline stile izin
/// vermediği için object-position site.css'teki hazır sınıflarla verilir; fotoğraf ilk boyamada doğru yerde durur (kayma yok).
/// </summary>
public static class FocusClass
{
    public static string Of(int x, int y) =>
        string.Create(CultureInfo.InvariantCulture, $"has-focus fx-{Step(x)} fy-{Step(y)}");

    public static int Step(int value) => (int)(Math.Round(Math.Clamp(value, 0, 100) / 5.0, MidpointRounding.AwayFromZero) * 5);
}

/// <summary>Panelde odak noktası seçici (_FocusPicker). ImageUrl null ise fotoğraf seçilince (data-focus-file) görünür.</summary>
public sealed record FocusPickerModel(string? ImageUrl, int X, int Y, string XName = "FocusX", string YName = "FocusY");
