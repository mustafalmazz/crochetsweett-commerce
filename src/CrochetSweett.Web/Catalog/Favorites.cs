using System.Globalization;

namespace CrochetSweett.Web.Catalog;

/// <summary>
/// Üyeliksiz favoriler: ürün kimlikleri çerezde ("12.5.3", en son eklenen önde). Çerezi tarayıcıdaki site.js yazar
/// (kalp düğmesi anında tepki versin, sayfalar önbelleklenebilir kalsın); sunucu sadece favoriler sayfası için okur.
/// Kişisel veri içermez, sadece ürün kimliği.
/// </summary>
public static class Favorites
{
    public const string CookieName = "cs_fav";

    /// <summary>Çerezde tutulan en fazla ürün (site.js ile aynı sınır).</summary>
    public const int Max = 60;

    /// <summary>Çerez değerini okur: bozuk parçalar atlanır, tekrarlar ve fazlası düşer. Sıra korunur.</summary>
    public static IReadOnlyList<int> Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        var ids = new List<int>();
        foreach (var part in value.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 && !ids.Contains(id))
            {
                ids.Add(id);
                if (ids.Count == Max)
                {
                    break;
                }
            }
        }

        return ids;
    }
}
