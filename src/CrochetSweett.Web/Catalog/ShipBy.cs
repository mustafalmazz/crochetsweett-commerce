using System.Globalization;

namespace CrochetSweett.Web.Catalog;

/// <summary>
/// Müşteriye verilen "en geç şu gün kargoda" sözü. Vitrin, sepet, sipariş sayfası ve admin aynı hesabı kullanır.
/// Gün Türkiye saatine göredir; pazar günü kargo çıkmadığı için pazara denk gelen söz pazartesiye kayar.
/// </summary>
public static class ShipBy
{
    private static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);

    public static DateOnly On(DateTimeOffset from, int days)
    {
        var date = DateOnly.FromDateTime(from.ToOffset(TurkeyOffset).DateTime).AddDays(Math.Max(days, 1));
        return date.DayOfWeek == DayOfWeek.Sunday ? date.AddDays(1) : date;
    }

    /// <summary>TR: "18 Aralık Cuma" · EN: "Friday, December 18".</summary>
    public static string Text(DateOnly date, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return date.ToString(culture.TwoLetterISOLanguageName == "tr" ? "d MMMM dddd" : "dddd, MMMM d", culture);
    }

    public static string Text(DateTimeOffset from, int days, CultureInfo culture) => Text(On(from, days), culture);
}
