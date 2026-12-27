using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Application.Catalog;

/// <summary>
/// Vitrin ürün okuma. Sadece yayındaki ürünler ve görünür kategoriler. Metinler istenen dilde,
/// fiyatlar istenen bölgede (<see cref="Market"/>: para birimi + bölge farkı; o para biriminde fiyatı olmayan ürün listelenmez; yayın kuralı bunu zaten engeller).
/// Görsel URL'leri IImageService.GetUrl ile üretilir.
/// </summary>
public interface IProductCatalog
{
    Task<IReadOnlyList<ProductCard>> ListByCategoryAsync(string culture, int categoryId, Market market, CancellationToken cancellationToken = default);

    /// <summary>Ana sayfa: öne çıkanlar (IsFeatured), yoksa en yeniler.</summary>
    Task<IReadOnlyList<ProductCard>> ListFeaturedAsync(string culture, Market market, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ana sayfanın ikinci ürün sırası. Son <see cref="HomeShelf.BestsellerDays"/> günde ödenmiş siparişlerde en az
    /// <see cref="HomeShelf.MinBestsellers"/> farklı ürün satıldıysa en çok satanlar (adet), yoksa en yeni ürünler.
    /// <paramref name="excludeIds"/> (ilk sırada zaten gösterilenler) dışarıda kalır; <see cref="HomeShelf.MinProducts"/>'tan azsa sıra boştur.
    /// </summary>
    Task<HomeShelf> GetHomeShelfAsync(string culture, Market market, IReadOnlyCollection<int> excludeIds, int take, CancellationToken cancellationToken = default);

    Task<ProductDetail?> FindBySlugAsync(string culture, string slug, Market market, CancellationToken cancellationToken = default);

    /// <summary>
    /// Seçilen seçeneklerle birim fiyat (Product.CalculateUnitPrice). Ürün yayında değilse veya seçim geçersizse
    /// (eksik zorunlu seçim dahil) null: vitrin o durumda taban fiyatı gösterir.
    /// </summary>
    Task<Money?> QuoteAsync(int productId, Market market, IReadOnlyCollection<int> selectedValueIds, CancellationToken cancellationToken = default);

    /// <summary>Ürün sayfası "Bunları da beğenebilirsiniz": önce aynı kategori, eksik kalırsa diğer yayındaki ürünler; bu ürün hariç.</summary>
    Task<IReadOnlyList<ProductCard>> ListRelatedAsync(string culture, int productId, int categoryId, Market market, int take, CancellationToken cancellationToken = default);

    /// <summary>"Tüm ürünler" sayfası: görünür kategorilerdeki yayındaki ürünler; önce IsFeatured, sonra kategori sırası, ürün sırası, Id.</summary>
    Task<IReadOnlyList<ProductCard>> ListAllAsync(string culture, Market market, CancellationToken cancellationToken = default);

    /// <summary>
    /// Yayındaki ürünlerde arama (ad iki dilde ve kategori adı; Türkçe harf/aksan duyarsız, bkz. <see cref="SearchText"/>).
    /// En iyi eşleşen önce; en fazla <paramref name="take"/> ürün.
    /// </summary>
    Task<IReadOnlyList<ProductCard>> SearchAsync(string culture, string? query, Market market, int take, CancellationToken cancellationToken = default);

    /// <summary>sitemap.xml: görünür kategorilerdeki yayındaki ürünlerin iki dildeki adresi.</summary>
    Task<IReadOnlyList<ProductSitemapEntry>> ListForSitemapAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// SADECE admin önizlemesi: durumdan ve kategori görünürlüğünden bağımsız, Id ile. Taslakta eksik olabilenler:
    /// boş metinler boş string kalır; o para biriminde fiyat yoksa Price = 0 ve <see cref="ProductPreview.HasPrice"/> false.
    /// </summary>
    Task<ProductPreview?> FindForPreviewAsync(int productId, string culture, Market market, CancellationToken cancellationToken = default);
}

public enum HomeShelfKind
{
    Bestsellers,
    NewArrivals,
}

public sealed record HomeShelf(HomeShelfKind Kind, IReadOnlyList<ProductCard> Products)
{
    public const int BestsellerDays = 90;
    public const int MinBestsellers = 3;
    public const int MinProducts = 2;

    public static HomeShelf Empty { get; } = new(HomeShelfKind.NewArrivals, []);
}

public sealed record ProductSitemapEntry(string SlugEn, string SlugTr, DateTimeOffset UpdatedAt);

public sealed record ProductPreview(ProductDetail Detail, bool HasPrice);

public sealed record ProductCard(
    int Id,
    string Name,
    string Slug,
    Money Price,
    Money? CompareAtPrice,
    ProductImageView? Cover,
    int ProductionDaysMax)
{
    /// <summary>Kartın üzerine gelince gösterilen ikinci fotoğraf (yoksa null).</summary>
    public ProductImageView? HoverImage { get; init; }

    /// <summary>Onaylı yorumların ortalaması (yorum yoksa 0).</summary>
    public double RatingAverage { get; init; }

    public int RatingCount { get; init; }
}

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
    IReadOnlyList<OptionGroupView> Options)
{
    /// <summary>Ölçüler ve malzeme (boş olabilir).</summary>
    public string SizeInfo { get; init; } = string.Empty;

    /// <summary>Yaklaşık el emeği (saat); girilmemişse null.</summary>
    public int? CraftHours { get; init; }
}

/// <summary>Url: ImageSize.Card (kart) veya ImageSize.Gallery (ürün sayfası); ThumbUrl: ImageSize.Thumb.</summary>
public sealed record ProductImageView(string Url, string ThumbUrl, int Width, int Height, string Alt)
{
    /// <summary>Tam ekran galeri için büyük boy (ürün sayfasında dolu; yoksa Url kullanılır).</summary>
    public string? ZoomUrl { get; init; }

    /// <summary>Fotoğraf inene kadar görünen küçük bulanık ön izleme (yoksa null).</summary>
    public string? PlaceholderUrl { get; init; }
}

public sealed record OptionGroupView(int Id, string Name, OptionDisplay Display, bool IsRequired, IReadOnlyList<OptionValueView> Values);

/// <summary>Adjustment: bu para birimindeki fiyat farkı (fark yoksa 0).</summary>
public sealed record OptionValueView(int Id, string Label, string? SwatchHex, bool IsAvailable, Money Adjustment);
