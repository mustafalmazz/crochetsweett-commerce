namespace CrochetSweett.Domain.Common;

/// <summary>
/// Fiyatın gösterildiği bölge: gönderim ülkesinin kargo bölgesi, o bölgede kullanılan para birimi ve satıcının bölgeye verdiği fiyat farkı.
/// Aynı ürün farklı bölgelerde farklı fiyata satılabilir (gümrük ve vergi satıcıya ait olduğu için).
/// </summary>
public sealed record Market(int? ZoneId, Currency Currency, decimal Percent)
{
    public const decimal MinPercent = -50m;
    public const decimal MaxPercent = 200m;

    /// <summary>Bölge farkı olmayan sade para birimi fiyatı (ör. admin önizlemesi).</summary>
    public static Market FromCurrency(Currency currency) => new(null, currency, 0m);

    public static implicit operator Market(Currency currency) => FromCurrency(currency);

    /// <summary>
    /// Tutara bölge farkını uygular. Fark varsa sonuç vitrinde sade görünsün diye yukarı yuvarlanır
    /// (TL 100 ve üstünde 10'un katına, diğerleri tam sayıya); fark yoksa tutar aynen kalır.
    /// </summary>
    public Money Adjust(Money money)
    {
        if (money.Currency != Currency)
        {
            throw new CurrencyMismatchException(money.Currency, Currency);
        }

        if (Percent == 0m || money.IsZero)
        {
            return money;
        }

        return new Money(UsdPricing.RoundUp(money.Amount * (1m + (Percent / 100m)), Currency), Currency);
    }

    public static bool IsValidPercent(decimal percent) =>
        percent is >= MinPercent and <= MaxPercent && decimal.Round(percent, 2) == percent;
}
