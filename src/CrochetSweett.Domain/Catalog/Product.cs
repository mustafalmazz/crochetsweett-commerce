using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Catalog;

/// <summary>
/// Katalog ürünü (aggregate root). Fiyatlar, görseller ve seçenekler sadece bu sınıfın metotlarıyla değişir.
/// Ürünler silinmez; <see cref="Archive"/> ile arşivlenir (eski siparişler bozulmasın).
/// </summary>
public sealed class Product : Entity, IAuditable
{
    public const int MaxProductionDays = 120;
    public const int SizeInfoMaxLength = 1000;
    public const int MaxCraftHours = 500;

    private readonly List<ProductPrice> _prices = [];
    private readonly List<ProductRegionPrice> _regionPrices = [];
    private readonly List<ProductImage> _images = [];
    private readonly List<OptionGroup> _optionGroups = [];

    private Product()
    {
        Name = LocalizedText.Empty;
        Slug = LocalizedText.Empty;
        Description = LocalizedText.Empty;
        CareNotes = LocalizedText.Empty;
        SizeInfo = LocalizedText.Empty;
    }

    public int CategoryId { get; private set; }

    public LocalizedText Name { get; private set; }

    public LocalizedText Slug { get; private set; }

    public LocalizedText Description { get; private set; }

    public LocalizedText CareNotes { get; private set; }

    /// <summary>Ölçüler ve malzeme (ör. "En 35 cm · Boy 30 cm · %100 pamuk"). İsteğe bağlı.</summary>
    public LocalizedText SizeInfo { get; private set; }

    public ProductStatus Status { get; private set; }

    public int ProductionDaysMin { get; private set; }

    public int ProductionDaysMax { get; private set; }

    /// <summary>Yaklaşık el emeği (saat). İsteğe bağlı; vitrinde "yaklaşık 8 saatte örüldü" olarak görünür.</summary>
    public int? CraftHours { get; private set; }

    public bool IsFeatured { get; private set; }

    public int SortOrder { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public IReadOnlyList<ProductPrice> Prices => _prices;

    /// <summary>Bölgeye özel fiyatlar (sadece satıcının yazdıkları).</summary>
    public IReadOnlyList<ProductRegionPrice> RegionPrices => _regionPrices;

    /// <summary>Görseller sıralı (ilk görsel kapak). Veritabanından gelen sıra garanti olmadığı için her erişimde sıralanır.</summary>
    public IReadOnlyList<ProductImage> Images => [.. _images.OrderBy(i => i.SortOrder)];

    public IReadOnlyList<OptionGroup> OptionGroups => [.. _optionGroups.OrderBy(g => g.SortOrder)];

    public static Product CreateDraft(int categoryId, LocalizedText name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.IsEmpty)
        {
            throw new DomainException("Ürün adı en az bir dilde girilmelidir.");
        }

        return new Product
        {
            CategoryId = categoryId,
            Name = name,
            Slug = new LocalizedText(Common.Slug.From(name.En), Common.Slug.From(name.Tr)),
            Status = ProductStatus.Draft,
            ProductionDaysMin = 1,
            ProductionDaysMax = 1,
        };
    }

    /// <summary>
    /// Ürünü taslak olarak kopyalar: kategori, metinler, süre, fiyatlar ve seçenekler taşınır;
    /// görseller (depoda tek sahipli oldukları için) ve "öne çıkar" taşınmaz.
    /// </summary>
    public static Product CopyAsDraft(Product source, LocalizedText name, LocalizedText slug)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(slug);
        if (name.IsEmpty)
        {
            throw new DomainException("Ürün adı en az bir dilde girilmelidir.");
        }

        CatalogRules.EnsureValidOrEmptySlugs(slug);

        var copy = new Product
        {
            CategoryId = source.CategoryId,
            Name = name,
            Slug = slug,
            Description = source.Description,
            CareNotes = source.CareNotes,
            SizeInfo = source.SizeInfo,
            Status = ProductStatus.Draft,
            ProductionDaysMin = source.ProductionDaysMin,
            ProductionDaysMax = source.ProductionDaysMax,
            CraftHours = source.CraftHours,
            IsFeatured = false,
            SortOrder = source.SortOrder,
        };

        foreach (var price in source._prices)
        {
            copy.SetPrice(price.Currency, price.Price.Amount, price.CompareAtAmount, price.IsManual);
        }

        foreach (var region in source._regionPrices)
        {
            copy.SetRegionPrice(region.ShippingZoneId, region.Price);
        }

        foreach (var group in source.OptionGroups)
        {
            var newGroup = copy.AddOptionGroup(group.Name, group.Display, group.IsRequired);
            newGroup.Update(group.Name, group.Display, group.IsRequired, group.SortOrder);
            foreach (var value in group.Values)
            {
                List<Money> adjustments = [.. value.Prices.Select(p => p.Adjustment)];
                var newValue = newGroup.AddValue(value.Label, value.SwatchHex, value.SortOrder, adjustments);
                newValue.Update(value.Label, value.SwatchHex, value.SortOrder, value.IsAvailable, adjustments);
            }
        }

        return copy;
    }

    /// <summary>Kategori içindeki sıra numarasını değiştirir (yukarı/aşağı taşıma, yeni ürünü sona alma).</summary>
    public void SetSortOrder(int sortOrder) => SortOrder = sortOrder;

    public void UpdateDetails(
        int categoryId,
        LocalizedText name,
        LocalizedText slug,
        LocalizedText description,
        LocalizedText careNotes,
        int productionDaysMin,
        int productionDaysMax,
        bool isFeatured,
        int sortOrder,
        LocalizedText? sizeInfo = null,
        int? craftHours = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(slug);
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(careNotes);

        if (name.IsEmpty)
        {
            throw new DomainException("Ürün adı en az bir dilde girilmelidir.");
        }

        CatalogRules.EnsureValidOrEmptySlugs(slug);

        if (productionDaysMin < 1 || productionDaysMax < productionDaysMin || productionDaysMax > MaxProductionDays)
        {
            throw new DomainException($"Üretim süresi 1-{MaxProductionDays} gün arasında olmalı ve en az, en çoktan büyük olmamalı.");
        }

        if (craftHours is < 1 or > MaxCraftHours)
        {
            throw new DomainException($"El emeği 1-{MaxCraftHours} saat arasında olmalı ya da boş bırakılmalı.");
        }

        RejectIfPublished(
            !name.IsComplete || !Common.Slug.IsValid(slug.En) || !Common.Slug.IsValid(slug.Tr) || !description.IsComplete,
            "ad, adres ve açıklama iki dilde de dolu olmalı.");

        CategoryId = categoryId;
        Name = name;
        Slug = slug;
        Description = description;
        CareNotes = careNotes;
        if (sizeInfo is not null && (sizeInfo.Tr.Length > SizeInfoMaxLength || sizeInfo.En.Length > SizeInfoMaxLength))
        {
            throw new DomainException($"Ölçü bilgisi en fazla {SizeInfoMaxLength:N0} karakter olabilir.");
        }

        SizeInfo = sizeInfo ?? SizeInfo;
        ProductionDaysMin = productionDaysMin;
        ProductionDaysMax = productionDaysMax;
        CraftHours = craftHours;
        IsFeatured = isFeatured;
        SortOrder = sortOrder;
    }

    /// <summary>Ana sayfadaki "Seçtiklerimiz" sırasına alır ya da çıkarır.</summary>
    public void SetFeatured(bool isFeatured) => IsFeatured = isFeatured;

    // ---- Fiyatlar

    public void SetPrice(Currency currency, decimal amount, decimal? compareAtAmount = null, bool isManual = false)
    {
        var existing = _prices.FirstOrDefault(p => p.Currency == currency);
        if (existing is null)
        {
            existing = new ProductPrice(currency, amount, compareAtAmount);
            _prices.Add(existing);
        }

        existing.Set(amount, compareAtAmount, isManual);
    }

    /// <summary>TL fiyatını yeniden dolardan hesaplanır yapar; tutar sonraki <see cref="ApplyUsdPricing"/> ile güncellenir.</summary>
    public void UseConvertedPrice(Currency currency)
    {
        if (_prices.FirstOrDefault(p => p.Currency == currency) is { IsManual: true } price)
        {
            price.Set(price.Amount, price.CompareAtAmount);
        }
    }

    /// <summary>Bölgeye özel fiyat; null ise kaldırır (bölgenin yüzde farkına döner).</summary>
    public void SetRegionPrice(int shippingZoneId, Money? price)
    {
        var existing = _regionPrices.FirstOrDefault(p => p.ShippingZoneId == shippingZoneId);
        if (price is not { } value)
        {
            _regionPrices.RemoveAll(p => p.ShippingZoneId == shippingZoneId);
        }
        else if (existing is null)
        {
            _regionPrices.Add(new ProductRegionPrice(shippingZoneId, value));
        }
        else
        {
            existing.Set(value);
        }
    }

    /// <summary>
    /// Bölgedeki taban fiyat (seçenek farkları hariç) ve varsa eski fiyat: ürünün o bölgeye özel fiyatı, yoksa para birimi fiyatı + bölge farkı.
    /// O para biriminde fiyat yoksa null.
    /// </summary>
    public (Money Price, Money? CompareAt)? PriceIn(Market market)
    {
        ArgumentNullException.ThrowIfNull(market);
        if (_prices.FirstOrDefault(p => p.Currency == market.Currency) is not { } basePrice)
        {
            return null;
        }

        var own = _regionPrices.FirstOrDefault(p => p.ShippingZoneId == market.ZoneId && p.Currency == market.Currency);
        return ResolvePrice(market, basePrice.Amount, basePrice.CompareAtAmount, own?.Amount);
    }

    /// <summary><see cref="PriceIn"/> ile aynı kural; vitrin listeleri tutarları doğrudan veritabanından okur.</summary>
    public static (Money Price, Money? CompareAt) ResolvePrice(Market market, decimal baseAmount, decimal? compareAt, decimal? regionAmount)
    {
        ArgumentNullException.ThrowIfNull(market);
        var price = regionAmount is { } own ? new Money(own, market.Currency) : market.Adjust(new Money(baseAmount, market.Currency));
        Money? old = compareAt is { } compare && market.Adjust(new Money(compare, market.Currency)) is var adjusted && adjusted > price ? adjusted : null;
        return (price, old);
    }

    public void RemovePrice(Currency currency)
    {
        RejectIfPublished(_prices.Any(p => p.Currency == currency), "her para biriminde fiyat olmalı.");
        _prices.RemoveAll(p => p.Currency == currency);
    }

    public Money? BasePriceIn(Currency currency) => _prices.FirstOrDefault(p => p.Currency == currency)?.Price;

    /// <summary>
    /// TL ve euro fiyatlarını (fiyat, eski fiyat, seçenek farkları) dolar fiyatından kurla yeniden hesaplar.
    /// Dolar fiyatı yoksa hesaplanan fiyatlar da kalkar. Bir şey değiştiyse true.
    /// </summary>
    public bool ApplyUsdPricing(ExchangeRates rates)
    {
        ArgumentNullException.ThrowIfNull(rates);
        var changed = false;
        var usd = _prices.FirstOrDefault(p => p.Currency == Currency.USD);
        foreach (var currency in UsdPricing.Derived)
        {
            var existing = _prices.FirstOrDefault(p => p.Currency == currency);
            if (usd is null)
            {
                if (existing is { IsManual: false })
                {
                    _prices.Remove(existing);
                    changed = true;
                }

                continue;
            }

            var amount = UsdPricing.Convert(usd.Amount, currency, rates);
            var manual = existing is { IsManual: true };
            if (manual)
            {
                amount = existing!.Amount; // satıcının yazdığı TL fiyatı kurla değişmez
            }

            var compare = UsdPricing.ConvertCompareAt(usd.CompareAtAmount, amount, currency, rates);
            if (existing is not null && existing.Amount == amount && existing.CompareAtAmount == compare)
            {
                continue;
            }

            SetPrice(currency, amount, compare, manual);
            changed = true;
        }

        foreach (var value in _optionGroups.SelectMany(g => g.Values))
        {
            changed |= value.ApplyUsdPricing(rates);
        }

        return changed;
    }

    // ---- Görseller

    public ProductImage AddImage(string publicId, int width, int height, LocalizedText? alt = null, ImageCrop? crop = null)
    {
        if (_images.Count >= ProductImage.MaxPerProduct)
        {
            throw new DomainException($"Bir ürüne en fazla {ProductImage.MaxPerProduct} görsel eklenebilir.");
        }

        var image = new ProductImage(publicId, width, height, alt ?? LocalizedText.Empty, _images.Count);
        image.SetCrop(crop);
        _images.Add(image);
        return image;
    }

    public void RemoveImage(int imageId)
    {
        var image = _images.FirstOrDefault(i => i.Id == imageId)
            ?? throw new DomainException("Görsel bulunamadı.");
        RejectIfPublished(_images.Count == 1, "en az bir görsel olmalı.");
        _images.Remove(image);
        Renumber(_images);
    }

    /// <summary>Görselleri verilen sırayla dizer. Liste ürünün tüm görsellerini tam bir kez içermeli.</summary>
    public void ReorderImages(IReadOnlyList<int> imageIdsInOrder)
    {
        ArgumentNullException.ThrowIfNull(imageIdsInOrder);
        if (imageIdsInOrder.Count != _images.Count || !imageIdsInOrder.Order().SequenceEqual(_images.Select(i => i.Id).Order()))
        {
            throw new DomainException("Sıralama listesi ürünün görselleriyle eşleşmiyor.");
        }

        for (var i = 0; i < imageIdsInOrder.Count; i++)
        {
            _images.First(img => img.Id == imageIdsInOrder[i]).SortOrder = i;
        }

        _images.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
    }

    public void SetImageAlt(int imageId, LocalizedText alt)
    {
        var image = _images.FirstOrDefault(i => i.Id == imageId) ?? throw new DomainException("Görsel bulunamadı.");
        image.SetAlt(alt);
    }

    /// <summary>Fotoğrafın sitede gösterilecek bölgesini değiştirir (null: ortadan kırp).</summary>
    public void SetImageCrop(int imageId, ImageCrop? crop)
    {
        var image = _images.FirstOrDefault(i => i.Id == imageId) ?? throw new DomainException("Görsel bulunamadı.");
        image.SetCrop(crop);
    }

    // ---- Seçenekler

    public OptionGroup AddOptionGroup(LocalizedText name, OptionDisplay display, bool isRequired)
    {
        // Yayındaki ürüne zorunlu grup değersiz eklenemez: önce opsiyonel ekleyip değer girin, sonra zorunlu yapın.
        RejectIfPublished(isRequired, "zorunlu seçenek grubu değerleriyle birlikte olmalı; önce opsiyonel olarak ekleyin.");
        var group = new OptionGroup(name, display, isRequired, _optionGroups.Count == 0 ? 0 : _optionGroups.Max(g => g.SortOrder) + 1);
        _optionGroups.Add(group);
        return group;
    }

    /// <summary>Seçenek gruplarını verilen sırayla dizer. Liste ürünün tüm gruplarını tam bir kez içermeli.</summary>
    public void ReorderOptionGroups(IReadOnlyList<int> groupIdsInOrder)
    {
        ArgumentNullException.ThrowIfNull(groupIdsInOrder);
        if (groupIdsInOrder.Count != _optionGroups.Count || !groupIdsInOrder.Order().SequenceEqual(_optionGroups.Select(g => g.Id).Order()))
        {
            throw new DomainException("Sıralama listesi ürünün seçenek gruplarıyla eşleşmiyor.");
        }

        for (var i = 0; i < groupIdsInOrder.Count; i++)
        {
            _optionGroups.First(g => g.Id == groupIdsInOrder[i]).SetSortOrder(i);
        }
    }

    /// <summary>Bir gruptaki değerleri verilen sırayla dizer. Liste grubun tüm değerlerini tam bir kez içermeli.</summary>
    public void ReorderOptionValues(int groupId, IReadOnlyList<int> valueIdsInOrder)
    {
        ArgumentNullException.ThrowIfNull(valueIdsInOrder);
        var group = FindGroup(groupId);
        group.ReorderValues(valueIdsInOrder);
    }

    public void UpdateOptionGroup(int groupId, LocalizedText name, OptionDisplay display, bool isRequired, int sortOrder)
    {
        var group = FindGroup(groupId);
        RejectIfPublished(isRequired && !group.Values.Any(v => v.IsAvailable), "zorunlu grupta en az bir aktif değer olmalı.");
        group.Update(name, display, isRequired, sortOrder);
    }

    public void RemoveOptionGroup(int groupId) => _optionGroups.Remove(FindGroup(groupId));

    public OptionValue AddOptionValue(int groupId, LocalizedText label, string? swatchHex, IReadOnlyCollection<Money> adjustments)
    {
        ArgumentNullException.ThrowIfNull(adjustments);
        var group = FindGroup(groupId);
        RejectIfPublished(!OptionValue.AdjustmentsCoverAllOrNone(adjustments.Count), "fiyat farkı tüm para birimlerinde girilmeli.");
        var added = group.AddValue(label, swatchHex, group.Values.Count == 0 ? 0 : group.Values.Max(v => v.SortOrder) + 1, adjustments);
        group.SyncDisplayWithColors();
        return added;
    }

    public void UpdateOptionValue(int groupId, int valueId, LocalizedText label, string? swatchHex, int sortOrder, bool isAvailable, IReadOnlyCollection<Money> adjustments)
    {
        ArgumentNullException.ThrowIfNull(adjustments);
        var group = FindGroup(groupId);
        var value = FindValue(group, valueId);
        RejectIfPublished(!OptionValue.AdjustmentsCoverAllOrNone(adjustments.Count), "fiyat farkı tüm para birimlerinde girilmeli.");
        RejectIfPublished(
            group.IsRequired && !isAvailable && !group.Values.Any(v => v.Id != valueId && v.IsAvailable),
            "zorunlu grupta en az bir aktif değer kalmalı.");
        value.Update(label, swatchHex, sortOrder, isAvailable, adjustments);
        group.SyncDisplayWithColors();
    }

    public void RemoveOptionValue(int groupId, int valueId)
    {
        var group = FindGroup(groupId);
        var value = FindValue(group, valueId);
        RejectIfPublished(
            group.IsRequired && !group.Values.Any(v => v.Id != valueId && v.IsAvailable),
            "zorunlu grupta en az bir aktif değer kalmalı.");
        group.RemoveValue(value);
        group.SyncDisplayWithColors();
    }

    // ---- Durum

    /// <summary>
    /// Yayınlanmaya engel olan eksikler (admin'e kontrol listesi olarak gösterilir). Boşsa yayınlanabilir.
    /// </summary>
    public IReadOnlyList<string> GetPublishProblems()
    {
        var problems = new List<string>();

        if (!Name.IsComplete)
        {
            problems.Add("Ürün adı iki dilde de girilmeli.");
        }

        if (!Common.Slug.IsValid(Slug.En) || !Common.Slug.IsValid(Slug.Tr))
        {
            problems.Add("Adres (slug) iki dilde de girilmeli.");
        }

        if (!Description.IsComplete)
        {
            problems.Add("Açıklama iki dilde de girilmeli.");
        }

        // Satıcı dolar girer; TL/euro kurla hesaplanır (UsdPricing). Dolar varken TL/euro yoksa kur henüz alınamamıştır.
        if (BasePriceIn(Currency.USD) is null)
        {
            problems.Add("Dolar fiyatı girilmeli.");
        }
        else if (UsdPricing.Derived.Any(c => BasePriceIn(c) is null))
        {
            problems.Add("TL ve euro fiyatı döviz kuru alınınca hesaplanacak; biraz sonra fiyatı tekrar kaydedin.");
        }

        if (_images.Count == 0)
        {
            problems.Add("En az bir görsel eklenmeli.");
        }

        foreach (var group in _optionGroups)
        {
            if (group.IsRequired && !group.Values.Any(v => v.IsAvailable))
            {
                problems.Add($"Zorunlu \"{group.Name.Tr}\" seçeneğinde en az bir aktif değer olmalı.");
            }

            foreach (var value in group.Values)
            {
                // Bir para biriminde fark varsa hepsinde olmalı; yoksa o para biriminde fark yanlışlıkla 0 olur.
                if (!OptionValue.AdjustmentsCoverAllOrNone(value.Prices.Count))
                {
                    problems.Add($"\"{group.Name.Tr} / {value.Label.Tr}\" fiyat farkı tüm para birimlerinde girilmeli.");
                }
            }
        }

        return problems;
    }

    public bool IsPurchasable => Status == ProductStatus.Published;

    public void Publish()
    {
        var problems = GetPublishProblems();
        if (problems.Count > 0)
        {
            throw new DomainException("Ürün yayınlanamaz: " + string.Join(" ", problems));
        }

        Status = ProductStatus.Published;
    }

    public void Unpublish() => Status = ProductStatus.Draft;

    public void Archive() => Status = ProductStatus.Archived;

    // ---- Fiyat hesabı

    /// <summary>
    /// Seçilen değerlerle birim fiyatı hesaplar: temel fiyat + seçilen değerlerin farkları.
    /// Her zorunlu gruptan tam bir, opsiyonel gruptan en fazla bir değer seçilmeli; değerler aktif olmalı.
    /// </summary>
    public Money CalculateUnitPrice(Market market, IReadOnlyCollection<int> selectedValueIds)
    {
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(selectedValueIds);

        var price = PriceIn(market)?.Price ?? throw new DomainException($"Ürünün {market.Currency} fiyatı yok.");
        var remaining = selectedValueIds.ToHashSet();
        if (remaining.Count != selectedValueIds.Count)
        {
            throw new DomainException("Aynı seçenek birden fazla kez seçilmiş.");
        }

        foreach (var group in _optionGroups)
        {
            var chosen = group.Values.Where(v => remaining.Contains(v.Id)).ToList();
            if (chosen.Count > 1)
            {
                throw new DomainException($"\"{group.Name.Tr}\" için tek değer seçilebilir.");
            }

            if (chosen.Count == 0)
            {
                if (group.IsRequired)
                {
                    throw new DomainException($"\"{group.Name.Tr}\" seçilmeli.");
                }

                continue;
            }

            var value = chosen[0];
            if (!value.IsAvailable)
            {
                throw new DomainException($"\"{value.Label.Tr}\" şu an sunulmuyor.");
            }

            price += market.Adjust(value.AdjustmentIn(market.Currency));
            remaining.Remove(value.Id);
        }

        if (remaining.Count > 0)
        {
            throw new DomainException("Seçilen seçeneklerden bazıları bu ürüne ait değil.");
        }

        return price;
    }

    // ---- Yardımcılar

    /// <summary>
    /// Yayındaki ürün eksik hale getirilemez. Denetim değişiklikten ÖNCE yapılır: istisna atıldığında nesne değişmemiş kalır.
    /// Her mutasyon metodu, GetPublishProblems'taki hangi kuralı bozabileceğini burada sorar.
    /// </summary>
    private void RejectIfPublished(bool wouldBreakPublishRules, string rule)
    {
        if (Status == ProductStatus.Published && wouldBreakPublishRules)
        {
            throw new DomainException("Yayındaki ürün eksik kalamaz: " + rule + " Gerekirse önce yayından kaldırın.");
        }
    }

    private OptionGroup FindGroup(int groupId) =>
        _optionGroups.FirstOrDefault(g => g.Id == groupId) ?? throw new DomainException("Seçenek grubu bulunamadı.");

    private static OptionValue FindValue(OptionGroup group, int valueId) =>
        group.Values.FirstOrDefault(v => v.Id == valueId) ?? throw new DomainException("Seçenek değeri bulunamadı.");

    private static void Renumber(List<ProductImage> images)
    {
        images.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        for (var i = 0; i < images.Count; i++)
        {
            images[i].SortOrder = i;
        }
    }
}
