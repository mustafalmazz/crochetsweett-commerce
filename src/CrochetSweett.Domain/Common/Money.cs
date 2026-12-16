namespace CrochetSweett.Domain.Common;

/// <summary>
/// Tutar + para birimi. Farklı para birimlerindeki tutarlar asla birbirine eklenemez veya karşılaştırılamaz;
/// denenirse <see cref="CurrencyMismatchException"/> fırlatılır. Her para biriminin fiyatı ayrı saklanır; satıcı dolar girer,
/// TL/euro karşılığı kurla önceden hesaplanıp kaydedilir (<see cref="UsdPricing"/>), sepette/siparişte dönüşüm yapılmaz.
/// </summary>
public readonly record struct Money
{
    /// <summary>Saklanan ondalık basamak sayısı (TRY, USD, EUR için 2).</summary>
    public const int Decimals = 2;

    public decimal Amount { get; }

    public Currency Currency { get; }

    public Money(decimal amount, Currency currency)
    {
        if (!Enum.IsDefined(currency))
        {
            throw new ArgumentOutOfRangeException(nameof(currency), currency, "Tanımsız para birimi.");
        }

        if (decimal.Round(amount, Decimals) != amount)
        {
            throw new ArgumentException($"Tutar en fazla {Decimals} ondalık basamak içerebilir: {amount}.", nameof(amount));
        }

        Amount = amount;
        Currency = currency;
    }

    public static Money Zero(Currency currency) => new(0m, currency);

    public bool IsZero => Amount == 0m;

    public bool IsNegative => Amount < 0m;

    public static Money operator +(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return new Money(left.Amount + right.Amount, left.Currency);
    }

    public static Money operator -(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return new Money(left.Amount - right.Amount, left.Currency);
    }

    /// <summary>Adet ile çarpma. Sonuç tam sayı adet olduğu için yuvarlama gerektirmez.</summary>
    public static Money operator *(Money money, int quantity) => new(money.Amount * quantity, money.Currency);

    public static bool operator <(Money left, Money right) => Compare(left, right) < 0;

    public static bool operator >(Money left, Money right) => Compare(left, right) > 0;

    public static bool operator <=(Money left, Money right) => Compare(left, right) <= 0;

    public static bool operator >=(Money left, Money right) => Compare(left, right) >= 0;

    public static Money Add(Money left, Money right) => left + right;

    public static Money Subtract(Money left, Money right) => left - right;

    public static Money Multiply(Money money, int quantity) => money * quantity;

    public static int Compare(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return left.Amount.CompareTo(right.Amount);
    }

    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Amount:0.00} {Currency}");

    private static void EnsureSameCurrency(Money left, Money right)
    {
        if (left.Currency != right.Currency)
        {
            throw new CurrencyMismatchException(left.Currency, right.Currency);
        }
    }
}
