namespace CrochetSweett.Domain.Common;

/// <summary>1 ABD dolarının TL ve euro karşılığı (TCMB döviz satış kuru) ve alındığı an.</summary>
public sealed record ExchangeRates(decimal UsdTry, decimal UsdEur, DateTimeOffset At)
{
    public decimal PerUsd(Currency currency) => currency switch
    {
        Currency.USD => 1m,
        Currency.TRY => UsdTry,
        Currency.EUR => UsdEur,
        _ => throw new ArgumentOutOfRangeException(nameof(currency), currency, null),
    };
}

/// <summary>
/// Satıcı fiyatları dolar olarak girer; TL ve euro fiyatları kurla hesaplanır ve vitrinde sade görünsün diye yukarı yuvarlanır:
/// TL 100 ve üstünde 10'un katına (2.437 → 2.440), altında tam sayıya; euro tam sayıya. Yukarı yuvarlama, kur
/// farkıyla satıcının dolar karşılığında zarar etmemesi içindir.
/// </summary>
public static class UsdPricing
{
    /// <summary>Dolardan hesaplanan para birimleri.</summary>
    public static IReadOnlyList<Currency> Derived { get; } = [Currency.TRY, Currency.EUR];

    public static decimal Convert(decimal usdAmount, Currency target, ExchangeRates rates)
    {
        ArgumentNullException.ThrowIfNull(rates);
        if (target == Currency.USD || usdAmount == 0)
        {
            return usdAmount;
        }

        return RoundUp(usdAmount * rates.PerUsd(target), target);
    }

    /// <summary>TL olarak girilen tutarın (Türkiye kargosu) dolar ve euro karşılığı.</summary>
    public static decimal ConvertFromTry(decimal tryAmount, Currency target, ExchangeRates rates)
    {
        ArgumentNullException.ThrowIfNull(rates);
        return target == Currency.TRY || tryAmount == 0
            ? tryAmount
            : RoundUp(tryAmount / rates.UsdTry * rates.PerUsd(target), target);
    }

    /// <summary>Sade fiyata yukarı yuvarlar: TL 100 ve üstünde 10'un katına, diğer durumlarda tam sayıya.</summary>
    public static decimal RoundUp(decimal raw, Currency currency)
    {
        var step = currency == Currency.TRY && raw >= 100 ? 10m : 1m;
        return Math.Ceiling(raw / step) * step;
    }

    /// <summary>Eski (indirim öncesi) fiyat: yuvarlama sonrası satış fiyatından büyük kalmıyorsa gösterilmez.</summary>
    public static decimal? ConvertCompareAt(decimal? usdCompareAt, decimal convertedAmount, Currency target, ExchangeRates rates) =>
        usdCompareAt is { } compare && Convert(compare, target, rates) is var converted && converted > convertedAmount
            ? converted
            : null;
}
