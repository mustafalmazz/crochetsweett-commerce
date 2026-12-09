namespace CrochetSweett.Domain.Common;

public sealed class CurrencyMismatchException : InvalidOperationException
{
    public CurrencyMismatchException()
    {
    }

    public CurrencyMismatchException(string message)
        : base(message)
    {
    }

    public CurrencyMismatchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public CurrencyMismatchException(Currency left, Currency right)
        : base($"Farklı para birimleri birlikte kullanılamaz: {left} ve {right}.")
    {
        Left = left;
        Right = right;
    }

    public Currency? Left { get; }

    public Currency? Right { get; }
}
