using CrochetSweett.Application.Common;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Ordering;

namespace CrochetSweett.Application.Shopping;

/// <summary>Kargo ücreti: ülkeye göre bölge, bölgenin para birimi ücreti, varsa ücretsiz kargo sınırı.</summary>
public interface IShippingCalculator
{
    /// <summary>Bu ülkeye bu ara toplamla kargo ücreti. Ülke bilinmiyorsa ya da ücret girilmemişse null (gönderim yok).</summary>
    Task<Money?> QuoteAsync(string countryCode, Money subtotal, CancellationToken cancellationToken = default);

    /// <summary>Bu ülkede bu para biriminde ücretsiz kargo sınırı varsa sınır ve kalan tutar; yoksa null.</summary>
    Task<FreeShippingProgress?> FreeShippingAsync(string countryCode, Money subtotal, CancellationToken cancellationToken = default);
}

/// <summary>Remaining sıfırsa ücretsiz kargo hak edildi.</summary>
public sealed record FreeShippingProgress(Money Threshold, Money Remaining)
{
    public bool Reached => Remaining.IsZero;

    /// <summary>0-100 arası, ilerleme çubuğu için (10'un katına yuvarlanır: CSS sınıfıyla çizilir).</summary>
    public int PercentStep
    {
        get
        {
            if (Reached || Threshold.Amount <= 0)
            {
                return 100;
            }

            var percent = (Threshold.Amount - Remaining.Amount) / Threshold.Amount * 100m;
            return (int)(Math.Floor(percent / 10m) * 10m);
        }
    }
}

/// <summary>Ödeme adımı: sepetten sipariş açar. Fiyatlar sunucuda, o anki ürün verisiyle yeniden hesaplanır.</summary>
public interface ICheckoutService
{
    /// <summary>Ödeme sayfasının özeti. Ülke verilirse kargo ve genel toplam da hesaplanır.</summary>
    Task<CheckoutSummary> SummarizeAsync(Guid? cartId, string? countryCode, string culture, Currency currency, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sepetten "ödeme bekleniyor" durumunda sipariş açar. Sepet boşaltılmaz (ödeme başarısız olursa müşteri tekrar dener);
    /// ödeme onaylanınca boşaltılır.
    /// </summary>
    Task<PlaceOrderResult> PlaceOrderAsync(Guid? cartId, CheckoutInput input, string culture, Currency currency, CancellationToken cancellationToken = default);
}

public sealed record CheckoutInput(
    string Email,
    string FullName,
    string Phone,
    string CountryCode,
    string Line1,
    string? Line2,
    string City,
    string? Region,
    string PostalCode,
    string? Note);

public sealed record CheckoutSummary(
    CartView Cart,
    string? CountryCode,
    Money? Shipping,
    Money? Total,
    bool ShipsToCountry)
{
    /// <summary>Seçili ülkede ücretsiz kargoya kalan tutar (sınır yoksa null).</summary>
    public FreeShippingProgress? FreeShipping { get; init; }
    /// <summary>Sipariş verilebilir: sepet boş değil ve her satır hâlâ satışta.</summary>
    public bool CanOrder => !Cart.IsEmpty && !Cart.HasUnavailableLines;
}

public enum CheckoutProblem
{
    None,
    CartEmpty,

    /// <summary>Sepette artık satılmayan ürün var; müşteri sepete dönmeli.</summary>
    CartChanged,

    /// <summary>Bu ülkeye gönderim yok (ücret tanımlı değil) ya da ülke kodu geçersiz.</summary>
    CountryNotShipped,
}

public sealed record PlaceOrderResult(CheckoutProblem Problem, string? OrderNumber = null, string? AccessToken = null)
{
    public bool Succeeded => Problem == CheckoutProblem.None;
}

/// <summary>Misafir sipariş takibi: numara + gizli anahtar birlikte doğruysa sipariş görünür.</summary>
public interface IOrderTracking
{
    Task<OrderView?> FindAsync(string number, string? accessToken, CancellationToken cancellationToken = default);
}

public sealed record OrderView(
    string Number,
    OrderStatus Status,
    DateTimeOffset PlacedAt,
    string Email,
    Address ShippingAddress,
    IReadOnlyList<OrderLineView> Lines,
    Money Subtotal,
    Money Shipping,
    Money Total,
    int ProductionDaysMax,
    string? CustomerNote,
    string? Carrier,
    string? TrackingNumber);

public sealed record OrderLineView(string Name, string Options, string? ImageUrl, int Quantity, Money UnitPrice, Money LineTotal);

/// <summary>Admin: kargo bölgeleri ve ücretleri.</summary>
public interface IShippingAdminService
{
    Task<IReadOnlyList<ShippingZoneAdminView>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Bölgenin kargo ücretini dolar olarak kaydeder; TL ve euro kurla hesaplanır. Ücretsiz kargo sınırı değişmez.</summary>
    Task<OperationResult> SaveRateAsync(int zoneId, decimal? amountUsd, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ücretsiz kargo sınırlarını (dolar) birlikte kaydeder: hepsi ya da hiçbiri. Tutarı null olan bölgede sınır kalkar, listede
    /// olmayan bölge değişmez. Hata anahtarı bölgenin kimliğidir.
    /// </summary>
    Task<OperationResult> SaveFreeLimitsAsync(IReadOnlyDictionary<int, decimal?> limitsUsd, CancellationToken cancellationToken = default);
}

public sealed record ShippingZoneAdminView(int Id, string Name, IReadOnlyList<string> CountryCodes, IReadOnlyList<ShippingRateInput> Rates);

public sealed record ShippingRateInput(Currency Currency, decimal? Amount, decimal? FreeAbove);
