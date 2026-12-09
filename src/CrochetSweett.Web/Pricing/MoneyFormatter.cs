using System.Globalization;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Web.Pricing;

/// <summary>
/// Fiyatları sayfa diline göre yazar. Sembol her zaman başta ($60, €55, ₺2.000); sayı biçimi dile göre
/// (en: 1,250.50 · tr: 1.250,50). Kuruşsuz tutarlar ondalıksız yazılır ($60), aksi halde iki hane ($60.50).
/// Vitrinde fiyat yazan her yer bunu kullanır (view'da: @Prices.Format(money)).
/// </summary>
public static class MoneyFormatter
{
    public static string Format(Money money, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        var number = money.Amount == decimal.Truncate(money.Amount)
            ? money.Amount.ToString("#,0", culture)
            : money.Amount.ToString("#,0.00", culture);
        var sign = money.IsNegative ? "-" : string.Empty;
        return sign + Symbol(money.Currency) + number.TrimStart('-');
    }

    public static string Format(Money money) => Format(money, CultureInfo.CurrentCulture);

    public static string Symbol(Currency currency) => currency switch
    {
        Currency.USD => "$",
        Currency.EUR => "€",
        Currency.TRY => "₺",
        _ => throw new ArgumentOutOfRangeException(nameof(currency), currency, null),
    };
}
