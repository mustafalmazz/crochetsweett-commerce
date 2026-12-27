using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Catalog;

public enum ProductStatus
{
    Draft,
    Published,
    Archived,
}

public enum OptionDisplay
{
    Dropdown,
    Swatch,
    Buttons,
}

/// <summary>Ürünün bir para birimindeki fiyatı. Ürün başına her para biriminden en fazla bir tane.</summary>
public sealed class ProductPrice
{
    private ProductPrice()
    {
    }

    internal ProductPrice(Currency currency, decimal amount, decimal? compareAtAmount)
    {
        Currency = currency;
        Set(amount, compareAtAmount);
    }

    public Currency Currency { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>İndirim gösterimi için eski fiyat; varsa Amount'tan büyük olmalı.</summary>
    public decimal? CompareAtAmount { get; private set; }

    /// <summary>Satıcı bu fiyatı kendisi yazdı (Türkiye için TL); kur değişince yeniden hesaplanmaz.</summary>
    public bool IsManual { get; private set; }

    public Money Price => new(Amount, Currency);

    internal void Set(decimal amount, decimal? compareAtAmount, bool isManual = false)
    {
        _ = new Money(amount, Currency); // ondalık basamak kontrolü
        if (amount <= 0)
        {
            throw new DomainException($"{Currency} fiyatı sıfırdan büyük olmalı.");
        }

        if (compareAtAmount is { } compare)
        {
            _ = new Money(compare, Currency);
            if (compare <= amount)
            {
                throw new DomainException($"{Currency} için eski fiyat, satış fiyatından büyük olmalı.");
            }
        }

        Amount = amount;
        CompareAtAmount = compareAtAmount;
        IsManual = isManual;
    }
}

/// <summary>Satıcının bu ürün için bir bölgeye özel yazdığı fiyat; varsa bölgenin yüzde farkı yerine bu geçerlidir.</summary>
public sealed class ProductRegionPrice
{
    private ProductRegionPrice()
    {
    }

    internal ProductRegionPrice(int shippingZoneId, Money price)
    {
        ShippingZoneId = shippingZoneId;
        Set(price);
    }

    public int ShippingZoneId { get; private set; }

    public Currency Currency { get; private set; }

    public decimal Amount { get; private set; }

    public Money Price => new(Amount, Currency);

    internal void Set(Money price)
    {
        if (price.Amount <= 0)
        {
            throw new DomainException("Bölge fiyatı sıfırdan büyük olmalı.");
        }

        Currency = price.Currency;
        Amount = price.Amount;
    }
}

public sealed class ProductImage : Entity
{
    public const int MaxPerProduct = 5;

    private ProductImage()
    {
        PublicId = string.Empty;
        Alt = LocalizedText.Empty;
    }

    internal ProductImage(string publicId, int width, int height, LocalizedText alt, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(publicId))
        {
            throw new DomainException("Görsel kimliği boş olamaz.");
        }

        if (width <= 0 || height <= 0)
        {
            throw new DomainException("Görsel boyutları geçersiz.");
        }

        PublicId = publicId;
        Width = width;
        Height = height;
        Alt = alt;
        SortOrder = sortOrder;
    }

    /// <summary>Cloudinary public_id. Tam URL değil; URL'yi IImageService üretir.</summary>
    public string PublicId { get; private set; }

    public int Width { get; private set; }

    public int Height { get; private set; }

    public LocalizedText Alt { get; private set; }

    public int SortOrder { get; internal set; }

    // Satıcının seçtiği gösterim bölgesi (oran). Hepsi null ise fotoğraf ortadan kırpılır.
    public decimal? CropX { get; private set; }

    public decimal? CropY { get; private set; }

    public decimal? CropWidth { get; private set; }

    public decimal? CropHeight { get; private set; }

    public ImageCrop? Crop => ImageCrop.From(CropX, CropY, CropWidth, CropHeight);

    internal void SetAlt(LocalizedText alt) => Alt = alt;

    internal void SetCrop(ImageCrop? crop)
    {
        CropX = crop?.X;
        CropY = crop?.Y;
        CropWidth = crop?.Width;
        CropHeight = crop?.Height;
    }
}

public sealed class OptionGroup : Entity
{
    private readonly List<OptionValue> _values = [];

    private OptionGroup()
    {
        Name = LocalizedText.Empty;
    }

    internal OptionGroup(LocalizedText name, OptionDisplay display, bool isRequired, int sortOrder)
    {
        Name = LocalizedText.Empty;
        Update(name, display, isRequired, sortOrder);
    }

    public LocalizedText Name { get; private set; }

    public OptionDisplay Display { get; private set; }

    public bool IsRequired { get; private set; }

    public int SortOrder { get; private set; }

    public IReadOnlyList<OptionValue> Values => [.. _values.OrderBy(v => v.SortOrder)];

    internal void Update(LocalizedText name, OptionDisplay display, bool isRequired, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!name.IsComplete)
        {
            throw new DomainException("Seçenek adı iki dilde de girilmelidir.");
        }

        Name = name;
        Display = display;
        IsRequired = isRequired;
        SortOrder = sortOrder;
    }

    internal OptionValue AddValue(LocalizedText label, string? swatchHex, int sortOrder, IReadOnlyCollection<Money> adjustments)
    {
        var value = new OptionValue(label, swatchHex, sortOrder, adjustments); // tümü doğrulandıktan sonra listeye girer
        _values.Add(value);
        return value;
    }

    internal void RemoveValue(OptionValue value) => _values.Remove(value);

    internal void SetSortOrder(int sortOrder) => SortOrder = sortOrder;

    internal void ReorderValues(IReadOnlyList<int> valueIdsInOrder)
    {
        if (valueIdsInOrder.Count != _values.Count || !valueIdsInOrder.Order().SequenceEqual(_values.Select(v => v.Id).Order()))
        {
            throw new DomainException("Sıralama listesi grubun değerleriyle eşleşmiyor.");
        }

        for (var i = 0; i < valueIdsInOrder.Count; i++)
        {
            _values.First(v => v.Id == valueIdsInOrder[i]).SetSortOrder(i);
        }
    }

    /// <summary>
    /// Görünümü değerlerin renklerinden belirler: renkli değer varsa renk kutucukları; renk kalmadıysa ve görünüm
    /// renk kutucuklarıysa düğmeler. Açılır liste seçilmiş renksiz gruplara dokunulmaz (eski kayıtlar bozulmasın).
    /// </summary>
    internal void SyncDisplayWithColors()
    {
        if (_values.Any(v => v.SwatchHex is not null))
        {
            Display = OptionDisplay.Swatch;
        }
        else if (Display == OptionDisplay.Swatch)
        {
            Display = OptionDisplay.Buttons;
        }
    }
}

public sealed class OptionValue : Entity
{
    private readonly List<OptionValuePrice> _prices = [];

    private OptionValue()
    {
        Label = LocalizedText.Empty;
    }

    internal OptionValue(LocalizedText label, string? swatchHex, int sortOrder, IReadOnlyCollection<Money> adjustments)
    {
        Label = LocalizedText.Empty;
        Update(label, swatchHex, sortOrder, isAvailable: true, adjustments);
    }

    public LocalizedText Label { get; private set; }

    /// <summary>Renk örneği için #RRGGBB; renk olmayan seçeneklerde null.</summary>
    public string? SwatchHex { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>Geçici olarak sunulmayan değer (ör. ip rengi bitti).</summary>
    public bool IsAvailable { get; private set; }

    internal void SetSortOrder(int sortOrder) => SortOrder = sortOrder;

    public IReadOnlyList<OptionValuePrice> Prices => _prices;

    /// <summary>Bu değerin para birimindeki fiyat farkı. Hiç fark tanımlanmamışsa 0.</summary>
    public Money AdjustmentIn(Currency currency) =>
        _prices.FirstOrDefault(p => p.Currency == currency)?.Adjustment ?? Money.Zero(currency);

    /// <summary>
    /// Tüm alanları ve fiyat farklarını birlikte günceller; önce hepsi doğrulanır, sonra uygulanır (yarım güncelleme olmaz).
    /// Fiyat farkları: ya hiç (fark yok) ya da para birimi başına bir tane, 0 veya pozitif. Hepsi 0 ise "fark yok" sayılır.
    /// </summary>
    internal void Update(LocalizedText label, string? swatchHex, int sortOrder, bool isAvailable, IReadOnlyCollection<Money> adjustments)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(adjustments);
        if (!label.IsComplete)
        {
            throw new DomainException("Seçenek değeri iki dilde de girilmelidir.");
        }

        if (swatchHex is not null && !IsHexColor(swatchHex))
        {
            throw new DomainException("Renk kodu #RRGGBB biçiminde olmalı.");
        }

        if (adjustments.GroupBy(a => a.Currency).Any(g => g.Count() > 1))
        {
            throw new DomainException("Her para birimi için tek fiyat farkı girilebilir.");
        }

        if (adjustments.Any(a => a.IsNegative))
        {
            throw new DomainException("Fiyat farkı negatif olamaz.");
        }

        Label = label;
        SwatchHex = swatchHex?.ToUpperInvariant();
        SortOrder = sortOrder;
        IsAvailable = isAvailable;

        _prices.Clear();
        if (adjustments.Any(a => !a.IsZero))
        {
            // Sıfırlar da saklanır: "bu para biriminde bilerek 0" ile "girilmemiş" ayrışsın.
            _prices.AddRange(adjustments.Select(a => new OptionValuePrice(a)));
        }
    }

    /// <summary>Fiyat farkını dolar farkından kurla hesaplar (dolar farkı yoksa ya da 0 ise fark yok). Değiştiyse true.</summary>
    internal bool ApplyUsdPricing(ExchangeRates rates)
    {
        var usd = _prices.FirstOrDefault(p => p.Currency == Currency.USD);
        if (usd is null || usd.Amount == 0)
        {
            if (_prices.Count == 0)
            {
                return false;
            }

            _prices.Clear();
            return true;
        }

        var wanted = Enum.GetValues<Currency>()
            .Select(c => new Money(UsdPricing.Convert(usd.Amount, c, rates), c))
            .ToList();
        if (_prices.Count == wanted.Count && wanted.All(w => _prices.Any(p => p.Currency == w.Currency && p.Amount == w.Amount)))
        {
            return false;
        }

        _prices.Clear();
        _prices.AddRange(wanted.Select(w => new OptionValuePrice(w)));
        return true;
    }

    /// <summary>Fark ya hiç girilmemiş ya da her para biriminde girilmiş mi.</summary>
    internal static bool AdjustmentsCoverAllOrNone(int adjustmentCount) =>
        adjustmentCount == 0 || adjustmentCount == Enum.GetValues<Currency>().Length;

    private static bool IsHexColor(string value) =>
        value.Length == 7 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);
}

public sealed class OptionValuePrice
{
    private OptionValuePrice()
    {
    }

    internal OptionValuePrice(Money adjustment)
    {
        Currency = adjustment.Currency;
        Amount = adjustment.Amount;
    }

    public Currency Currency { get; private set; }

    public decimal Amount { get; private set; }

    public Money Adjustment => new(Amount, Currency);
}
