namespace CrochetSweett.Domain.Common;

/// <summary>İş kuralı ihlali. Mesaj admin'e gösterilebilecek Türkçe bir açıklamadır.</summary>
public class DomainException : Exception
{
    public DomainException()
    {
    }

    public DomainException(string message)
        : base(message)
    {
    }

    public DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
