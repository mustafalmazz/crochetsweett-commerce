using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Application.Engagement;

public enum QuoteState
{
    /// <summary>Teklif açık: müşteri adresini girip ödeyebilir.</summary>
    Open,

    /// <summary>Teklif ödendi; sipariş sayfasından izlenir.</summary>
    Paid,
}

/// <summary>Müşterinin teklif sayfası (gizli bağlantı: talep numarası + anahtar).</summary>
public sealed record QuoteView(
    string Number,
    string Name,
    string Email,
    string? Phone,
    string? CountryCode,
    string Description,
    string? InspirationName,
    string? Message,
    Money Price,
    int ProductionDays,
    IReadOnlyList<ReviewPhotoView> Photos,
    QuoteState State,
    string? OrderNumber,
    string? OrderKey);

/// <summary>Seçilen ülkeye göre kargo ve toplam (ülke yoksa ya da gönderim yoksa null).</summary>
public sealed record QuoteTotals(Money Price, string? CountryCode, Money? Shipping, Money? Total, bool ShipsToCountry);

/// <summary>Özel sipariş teklifi: müşteri tarafı.</summary>
public interface ICustomQuoteService
{
    /// <summary>Numara/anahtar yanlışsa ya da teklif yoksa null.</summary>
    Task<QuoteView?> GetAsync(string number, string? key, CancellationToken cancellationToken = default);

    Task<QuoteTotals?> TotalsAsync(string number, string? key, string? countryCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tekliften "ödeme bekleniyor" durumunda tek satırlı sipariş açar (lineName: siparişin dilinde satır adı).
    /// Önceki ödenmemiş teklif siparişi varsa iptal edilir. Teklif ödenmişse CartChanged döner.
    /// </summary>
    Task<PlaceOrderResult> PlaceOrderAsync(string number, string? key, CheckoutInput input, string culture, string lineName, CancellationToken cancellationToken = default);
}

/// <summary>Admin teklif formu.</summary>
public sealed class QuoteInput
{
    public decimal? Amount { get; set; }

    public Currency Currency { get; set; } = Currency.TRY;

    public int? ProductionDays { get; set; }

    /// <summary>Müşteriye görünen açıklama.</summary>
    public string? Message { get; set; }

    /// <summary>Kaydedince müşteriye e-posta gitsin.</summary>
    public bool Notify { get; set; } = true;
}
