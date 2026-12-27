using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Shopping;

/// <summary>
/// Kargo bölgesi (Türkiye, Avrupa, ABD-Kanada, Dünya). Ülke listesi boş olan bölge "diğer tüm ülkeler"dir.
/// Her bölgenin para birimi başına sabit ücreti ve isteğe bağlı "şu tutarın üstü ücretsiz" sınırı vardır.
/// Geçici model (karar 6): satıcının kargo bilgisi netleşince ağırlık gibi kurallara genişletilebilir.
/// </summary>
public sealed class ShippingZone : Entity, IAuditable
{
    private readonly List<ShippingRate> _rates = [];

    private ShippingZone()
    {
        Name = string.Empty;
        CountryCodes = string.Empty;
    }

    /// <summary>Admin'de görünen ad (Türkçe).</summary>
    public string Name { get; private set; }

    /// <summary>Virgülle ayrılmış ISO 3166-1 alpha-2 kodları ("DE,FR,IT"). Boşsa diğer tüm ülkeler.</summary>
    public string CountryCodes { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>Bu bölgeye gönderimde fiyatların gösterildiği ve ödemenin alındığı para birimi.</summary>
    public Currency Currency { get; private set; } = Currency.USD;

    /// <summary>Ürün fiyatlarına bu bölgede eklenen yüzde (ör. 20 = %20 daha pahalı, -10 = %10 daha ucuz). Kargoyu etkilemez.</summary>
    public decimal PricePercent { get; private set; }

    /// <summary>Satıcının kargo ücretini yazdığı para birimi: Türkiye'de TL, diğer bölgelerde dolar.</summary>
    public Currency InputCurrency => Currency == Currency.TRY ? Currency.TRY : Currency.USD;

    public Market Market => new(Id, Currency, PricePercent);

    public IReadOnlyList<ShippingRate> Rates => _rates;

    public bool IsRestOfWorld => CountryCodes.Length == 0;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static ShippingZone Create(string name, IEnumerable<string> countryCodes, int sortOrder, Currency currency = Currency.USD)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(countryCodes);
        return new ShippingZone
        {
            Name = name.Trim(),
            CountryCodes = string.Join(',', countryCodes.Select(Normalize).Distinct().Order(StringComparer.Ordinal)),
            SortOrder = sortOrder,
            Currency = currency,
        };
    }

    public void SetPricePercent(decimal percent)
    {
        if (!Market.IsValidPercent(percent))
        {
            throw new DomainException($"Fiyat farkı %{Market.MinPercent:0} ile %{Market.MaxPercent:0} arasında olmalı.");
        }

        if (Currency == Currency.TRY && percent != 0m)
        {
            throw new DomainException("Türkiye fiyatı ürünlerde TL olarak yazılır; fark girilmez.");
        }

        PricePercent = percent;
    }

    /// <summary>
    /// Bölgenin ülkelerini değiştirir. "Diğer tüm ülkeler" bölgesi düzenlenemez; ülkesi olan bölge boşaltılamaz
    /// (boş liste "diğer tüm ülkeler" anlamına gelir ve siparişte yanlış ücrete yol açar).
    /// </summary>
    public void SetCountries(IEnumerable<string> countryCodes)
    {
        ArgumentNullException.ThrowIfNull(countryCodes);
        if (IsRestOfWorld)
        {
            throw new DomainException("\"Diğer ülkeler\" bölgesinin ülkeleri seçilemez; listede olmayan tüm ülkeleri kapsar.");
        }

        var normalized = countryCodes.Select(Normalize).Distinct().Order(StringComparer.Ordinal).ToList();
        if (normalized.Count == 0)
        {
            throw new DomainException("Bölgede en az bir ülke olmalı.");
        }

        CountryCodes = string.Join(',', normalized);
    }

    public bool Lists(string countryCode) =>
        !IsRestOfWorld && CountryCodes.Split(',').Contains(Normalize(countryCode), StringComparer.Ordinal);

    public ShippingRate? RateIn(Currency currency) => _rates.FirstOrDefault(r => r.Currency == currency);

    /// <summary>Ücreti girer ya da günceller. Ücret 0 olabilir (ücretsiz kargo); ücretsiz sınırı varsa 0'dan büyük olmalı.</summary>
    public void SetRate(Currency currency, decimal amount, decimal? freeAbove)
    {
        _ = new Money(amount, currency); // ondalık basamak kontrolü
        if (amount < 0)
        {
            throw new DomainException("Kargo ücreti negatif olamaz.");
        }

        if (freeAbove is { } limit)
        {
            _ = new Money(limit, currency);
            if (limit <= 0)
            {
                throw new DomainException("Ücretsiz kargo sınırı 0'dan büyük olmalı (sınır yoksa boş bırakın).");
            }
        }

        var existing = RateIn(currency);
        if (existing is null)
        {
            _rates.Add(new ShippingRate(currency, amount, freeAbove));
        }
        else
        {
            existing.Amount = amount;
            existing.FreeAbove = freeAbove;
        }
    }

    /// <summary>Diğer para birimlerindeki kargo ücretlerini (ve ücretsiz kargo sınırlarını) satıcının yazdığı ücretten kurla hesaplar. Değiştiyse true.</summary>
    public bool ApplyUsdPricing(ExchangeRates rates)
    {
        ArgumentNullException.ThrowIfNull(rates);
        if (RateIn(InputCurrency) is not { } source)
        {
            return false;
        }

        decimal ConvertTo(decimal amount, Currency target) => InputCurrency == Currency.TRY
            ? UsdPricing.ConvertFromTry(amount, target, rates)
            : UsdPricing.Convert(amount, target, rates);

        var changed = false;
        foreach (var currency in Enum.GetValues<Currency>().Where(c => c != InputCurrency))
        {
            var amount = ConvertTo(source.Amount, currency);
            decimal? freeAbove = source.FreeAbove is { } limit ? ConvertTo(limit, currency) : null;
            if (RateIn(currency) is { } existing && existing.Amount == amount && existing.FreeAbove == freeAbove)
            {
                continue;
            }

            SetRate(currency, amount, freeAbove);
            changed = true;
        }

        return changed;
    }

    /// <summary>Bu ara toplam için kargo ücreti. Bu para biriminde ücret girilmemişse null.</summary>
    public Money? Quote(Money subtotal)
    {
        var rate = RateIn(subtotal.Currency);
        if (rate is null)
        {
            return null;
        }

        return rate.FreeAbove is { } limit && subtotal.Amount >= limit
            ? Money.Zero(subtotal.Currency)
            : new Money(rate.Amount, subtotal.Currency);
    }

    private static string Normalize(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var trimmed = code.Trim().ToUpperInvariant();
        if (trimmed.Length != 2 || !char.IsAsciiLetter(trimmed[0]) || !char.IsAsciiLetter(trimmed[1]))
        {
            throw new DomainException($"Geçersiz ülke kodu: \"{code}\".");
        }

        return trimmed;
    }
}

public sealed class ShippingRate
{
    private ShippingRate()
    {
    }

    internal ShippingRate(Currency currency, decimal amount, decimal? freeAbove)
    {
        Currency = currency;
        Amount = amount;
        FreeAbove = freeAbove;
    }

    public Currency Currency { get; private set; }

    public decimal Amount { get; internal set; }

    /// <summary>Ara toplam bu tutara eşit ya da üstündeyse kargo ücretsiz. Null: sınır yok.</summary>
    public decimal? FreeAbove { get; internal set; }
}
