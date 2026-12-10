using System.Globalization;
using Microsoft.Extensions.Primitives;

namespace CrochetSweett.Web.Shopping;

/// <summary>
/// Ürün sayfasındaki seçenek formunu okur. Radyo düğmeleri grup başına ayrı ad taşır (g{grupId}); aksi halde tarayıcı
/// farklı gruplardaki radyoları tek grup sayar. Doğrudan "v=..&amp;v=.." biçimi de kabul edilir.
/// Boş değer ("Yok" seçeneği) atlanır; sayı olmayan değer seçimi geçersiz kılar (null).
/// </summary>
public static class OptionSelection
{
    public static List<int>? Parse(IEnumerable<KeyValuePair<string, StringValues>> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var ids = new List<int>();
        foreach (var (key, raw) in values)
        {
            if (!IsSelectionKey(key))
            {
                continue;
            }

            foreach (var value in raw)
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                {
                    return null;
                }

                ids.Add(id);
            }
        }

        return ids;
    }

    private static bool IsSelectionKey(string key) =>
        key == "v" || (key.Length > 1 && key[0] == 'g' && key.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0);
}
