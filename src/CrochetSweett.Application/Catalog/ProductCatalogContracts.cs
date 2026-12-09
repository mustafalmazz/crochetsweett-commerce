using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Application.Catalog;

/// <summary>
/// Vitrin ürün okuma. Sadece yayındaki ürünler ve görünür kategoriler. Metinler istenen dilde,
/// fiyatlar istenen para biriminde (o para biriminde fiyatı olmayan ürün listelenmez; yayın kuralı bunu zaten engeller).
/// Görsel URL'leri IImageService.GetUrl ile üretilir.
/// </summary>
public interface IProductCatalog
{
    Task<IReadOnlyList<ProductCard>> ListByCategoryAsync(string culture, int categoryId, Currency currency, CancellationToken cancellationToken = default);

    /// <summary>Ana sayfa: öne çıkanlar (IsFeatured), yoksa en yeniler.</summary>
    Task<IReadOnlyList<ProductCard>> ListFeaturedAsync(string culture, Currency currency, int take, CancellationToken cancellationToken = default);

    Task<ProductDetail?> FindBySlugAsync(string culture, string slug, Currency currency, CancellationToken cancellationToken = default);

    /// <summary>
    /// Seçilen seçeneklerle birim fiyat (Product.CalculateUnitPrice). Ürün yayında değilse veya seçim geçersizse
    /// (eksik zorunlu seçim dahil) null: vitrin o durumda taban fiyatı gösterir.
    /// </summary>
    Task<Money?> QuoteAsync(int productId, Currency currency, IReadOnlyCollection<int> selectedValueIds, CancellationToken cancellationToken = default);
}

public sealed record ProductCard(
    int Id,
    string Name,
    string Slug,
    Money Price,
    Money? CompareAtPrice,
    ProductImageView? Cover,
    int ProductionDaysMax);

public sealed record ProductDetail(
    int Id,
    string Name,
    string Slug,
    string AlternateSlug,
    string Description,
    string CareNotes,
    CategoryView Category,
    Money Price,
    Money? CompareAtPrice,
    int ProductionDaysMin,
    int ProductionDaysMax,
    IReadOnlyList<ProductImageView> Images,
    IReadOnlyList<OptionGroupView> Options);

/// <summary>Url: ImageSize.Card (kart) veya ImageSize.Detail (ürün sayfası); ThumbUrl: ImageSize.Thumb.</summary>
public sealed record ProductImageView(string Url, string ThumbUrl, int Width, int Height, string Alt);

public sealed record OptionGroupView(int Id, string Name, OptionDisplay Display, bool IsRequired, IReadOnlyList<OptionValueView> Values);

/// <summary>Adjustment: bu para birimindeki fiyat farkı (fark yoksa 0).</summary>
public sealed record OptionValueView(int Id, string Label, string? SwatchHex, bool IsAvailable, Money Adjustment);
