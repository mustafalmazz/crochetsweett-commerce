using System.Text;

namespace CrochetSweett.Application.Shopping;

/// <summary>Yer adı karşılaştırması: büyük/küçük harf, aksan ve Türkçe İ/I/ı farkına bakmaz.</summary>
internal static class PlaceNames
{
    public static bool Same(string left, string right) =>
        string.Equals(Fold(left), Fold(right), StringComparison.Ordinal);

    private static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
            {
                folded.Append(c == 'ı' ? 'I' : char.ToUpperInvariant(c));
            }
        }

        return folded.ToString();
    }
}
