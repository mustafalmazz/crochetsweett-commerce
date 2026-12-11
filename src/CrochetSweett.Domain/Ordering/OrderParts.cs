using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Ordering;

/// <summary>Teslimat adresi. Ülke ISO 3166-1 alpha-2 kodudur ("TR").</summary>
public sealed record Address(
    string FullName,
    string Phone,
    string Line1,
    string? Line2,
    string City,
    string? Region,
    string PostalCode,
    string CountryCode)
{
    public const int NameMaxLength = 100;
    public const int PhoneMaxLength = 30;
    public const int LineMaxLength = 200;
    public const int CityMaxLength = 100;
    public const int PostalCodeMaxLength = 20;

    public static readonly Address Empty = new(string.Empty, string.Empty, string.Empty, null, string.Empty, null, string.Empty, string.Empty);
}

/// <summary>Sipariş satırı: sipariş anındaki ürün bilgisinin kopyası. Ürün silinirse ProductId null olur, satır kalır.</summary>
public sealed class OrderLine : Entity
{
    public const int NameMaxLength = 200;
    public const int OptionsMaxLength = 500;

    private OrderLine()
    {
        ProductName = string.Empty;
        OptionsText = string.Empty;
    }

    public OrderLine(int productId, string productName, string optionsText, string? imagePublicId, Money unitPrice, int quantity, int productionDaysMax)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productName);
        ArgumentNullException.ThrowIfNull(optionsText);
        if (quantity < 1)
        {
            throw new DomainException("Adet en az 1 olmalı.");
        }

        ProductId = productId;
        ProductName = productName;
        OptionsText = optionsText;
        ImagePublicId = imagePublicId;
        UnitPrice = unitPrice.Amount;
        UnitCurrency = unitPrice.Currency;
        Quantity = quantity;
        ProductionDaysMax = productionDaysMax;
    }

    /// <summary>Kataloğa bağlı olmayan satır (özel sipariş teklifi): ürün kimliği yok, ad ve fiyat tekliften gelir.</summary>
    public static OrderLine Custom(string name, string details, string? imagePublicId, Money price, int productionDaysMax)
    {
        ArgumentNullException.ThrowIfNull(details);
        return new OrderLine
        {
            ProductId = null,
            ProductName = Truncate(name, NameMaxLength),
            OptionsText = details.Trim().Length <= OptionsMaxLength ? details.Trim() : details.Trim()[..OptionsMaxLength],
            ImagePublicId = imagePublicId,
            UnitPrice = price.Amount,
            UnitCurrency = price.Currency,
            Quantity = 1,
            ProductionDaysMax = productionDaysMax,
        };
    }

    public int? ProductId { get; private set; }

    public string ProductName { get; private set; }

    /// <summary>"Renk: Böğürtlen · Boy: Büyük" (siparişin dilinde).</summary>
    public string OptionsText { get; private set; }

    public string? ImagePublicId { get; private set; }

    public decimal UnitPrice { get; private set; }

    public int Quantity { get; private set; }

    public int ProductionDaysMax { get; private set; }

    /// <summary>Sadece oluştururken para birimi denetimi için; para birimi siparişte tutulur.</summary>
    private Currency UnitCurrency { get; set; }

    internal Money LineTotalIn(Currency currency)
    {
        if (UnitCurrency != currency)
        {
            throw new CurrencyMismatchException(UnitCurrency, currency);
        }

        return new Money(UnitPrice, currency) * Quantity;
    }

    private static string Truncate(string value, int max)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}

public sealed class OrderStatusChange : Entity
{
    private OrderStatusChange()
    {
    }

    internal OrderStatusChange(OrderStatus from, OrderStatus to, DateTimeOffset at, string? note)
    {
        From = from;
        To = to;
        At = at;
        Note = note;
    }

    public OrderStatus From { get; private set; }

    public OrderStatus To { get; private set; }

    public DateTimeOffset At { get; private set; }

    public string? Note { get; private set; }
}

public enum PaymentStatus
{
    Pending,
    Succeeded,
    Failed,
}

/// <summary>Bir ödeme denemesi. Kart bilgisi asla burada (ya da uygulamada) değildir; ödeme sağlayıcının sayfasında alınır.</summary>
public sealed class Payment : Entity, IAuditable
{
    private Payment()
    {
        Provider = string.Empty;
        ConversationId = string.Empty;
    }

    internal Payment(string provider, string conversationId, Money amount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(conversationId);
        Provider = provider;
        ConversationId = conversationId;
        Amount = amount.Amount;
        Currency = amount.Currency;
        Status = PaymentStatus.Pending;
    }

    public string Provider { get; private set; }

    /// <summary>Bizim ürettiğimiz, sağlayıcıya gönderilen benzersiz deneme kimliği.</summary>
    public string ConversationId { get; private set; }

    /// <summary>Sağlayıcının ödeme sayfası oturumu (iyzico token); sonuç sonradan bununla tekrar sorulabilir.</summary>
    public string? ProviderToken { get; private set; }

    /// <summary>Sağlayıcının ödeme kimliği (başarılı ödemede).</summary>
    public string? ProviderPaymentId { get; private set; }

    public PaymentStatus Status { get; private set; }

    public decimal Amount { get; private set; }

    public Currency Currency { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    internal void AttachToken(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ProviderToken = token;
    }

    internal void Succeed(string providerPaymentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerPaymentId);
        ProviderPaymentId = providerPaymentId;
        Status = PaymentStatus.Succeeded;
    }

    internal void Fail()
    {
        if (Status == PaymentStatus.Pending)
        {
            Status = PaymentStatus.Failed;
        }
    }
}
