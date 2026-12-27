using CrochetSweett.Application.Common;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Application.Catalog;

/// <summary>
/// Admin ürün yönetimi. Kalıp ICategoryAdminService ile aynı (OperationResult, alan bazlı hata, PRG).
/// Ürün düzenleme ekranı tek sayfada birden çok formdan oluşur (bilgiler, fiyatlar, görseller, seçenekler, durum);
/// her form ürünün o anki <c>Version</c>'ını gönderir. Arada ürün başka yerde değiştiyse
/// <see cref="OperationResult.Conflict"/> döner (iki sekmede düzenleme veya satıcı + bakımcı aynı anda).
/// </summary>
public interface IProductAdminService
{
    Task<IReadOnlyList<ProductListItem>> ListAsync(ProductListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Düzenleme sayfasının tüm verisi; ürün yoksa null.</summary>
    Task<ProductEditView?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Taslak oluşturur (sadece kategori + ad). Başarılıysa Id yeni ürünün kimliğidir.</summary>
    Task<OperationResult> CreateDraftAsync(ProductCreateInput input, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ürünü taslak olarak kopyalar (görseller ve "öne çıkar" hariç). Başarılıysa Id yeni ürünün kimliğidir;
    /// kaynak yoksa NotFound.
    /// </summary>
    Task<OperationResult> DuplicateAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult> UpdateDetailsAsync(int id, ProductDetailsInput input, CancellationToken cancellationToken = default);

    /// <summary>Tüm para birimlerinin fiyatlarını birlikte kaydeder. Amount boş = o para biriminde fiyat yok.</summary>
    Task<OperationResult> SetPricesAsync(int id, ProductPricesInput input, CancellationToken cancellationToken = default);

    /// <summary>Görseli IImageService ile yükler ve ürüne ekler. Geçersiz dosya alan hatası ("Image") döner.</summary>
    Task<OperationResult> AddImageAsync(int id, Stream content, string fileName, string version, CancellationToken cancellationToken = default);

    /// <summary>Yükler ve satıcının seçtiği gösterim bölgesiyle ekler (null: ortadan kırpılır).</summary>
    Task<OperationResult> AddImageAsync(int id, Stream content, string fileName, string version, ImageCrop? crop, CancellationToken cancellationToken = default);

    /// <summary>Fotoğrafın sitede gösterilecek bölgesini değiştirir (null: ortadan kırp).</summary>
    Task<OperationResult> SetImageCropAsync(int id, int imageId, ImageCrop? crop, string version, CancellationToken cancellationToken = default);

    Task<OperationResult> UpdateImageAltAsync(int id, int imageId, ImageAltInput input, CancellationToken cancellationToken = default);

    /// <summary>Görseli üründen kaldırır; kayıt başarılıysa depodan da siler (silme hatası loglanır, işlemi bozmaz).</summary>
    Task<OperationResult> RemoveImageAsync(int id, int imageId, string version, CancellationToken cancellationToken = default);

    /// <summary>Görseli bir sıra öne/arkaya taşır (ilk görsel kapak).</summary>
    /// <summary>Görselleri verilen sırayla dizer (sürükle-bırak, "Kapak yap"). İlk görsel kapaktır.</summary>
    Task<OperationResult> ReorderImagesAsync(int id, IReadOnlyList<int> imageIdsInOrder, string version, CancellationToken cancellationToken = default);
    Task<OperationResult> MoveImageAsync(int id, int imageId, MoveDirection direction, string version, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ürünü kendi kategorisindeki vitrin sırasında bir yukarı/aşağı taşır (komşuyla yer değiştirir; uçta değişiklik olmaz).
    /// </summary>
    Task<OperationResult> MoveProductAsync(int id, MoveDirection direction, CancellationToken cancellationToken = default);

    /// <summary>Ürünü ana sayfadaki "Seçtiklerimiz"e ekler ya da çıkarır. Eklemek için ürün satışta olmalı ve <see cref="FeaturedProducts.Max"/> dolmamış olmalı.</summary>
    Task<OperationResult> SetFeaturedAsync(int id, bool featured, CancellationToken cancellationToken = default);

    /// <summary>"Seçtiklerimiz"de olan, satıştaki ürün sayısı.</summary>
    Task<int> CountFeaturedAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> MoveOptionGroupAsync(int id, int groupId, MoveDirection direction, string version, CancellationToken cancellationToken = default);

    Task<OperationResult> MoveOptionValueAsync(int id, int groupId, int valueId, MoveDirection direction, string version, CancellationToken cancellationToken = default);

    Task<OperationResult> AddOptionGroupAsync(int id, OptionGroupInput input, CancellationToken cancellationToken = default);

    Task<OperationResult> UpdateOptionGroupAsync(int id, int groupId, OptionGroupInput input, CancellationToken cancellationToken = default);

    Task<OperationResult> RemoveOptionGroupAsync(int id, int groupId, string version, CancellationToken cancellationToken = default);

    Task<OperationResult> AddOptionValueAsync(int id, int groupId, OptionValueInput input, CancellationToken cancellationToken = default);

    Task<OperationResult> UpdateOptionValueAsync(int id, int groupId, int valueId, OptionValueInput input, CancellationToken cancellationToken = default);

    Task<OperationResult> RemoveOptionValueAsync(int id, int groupId, int valueId, string version, CancellationToken cancellationToken = default);

    /// <summary>Yayınla / yayından kaldır / arşivle. Yayınlama eksik varsa form geneli hata döner.</summary>
    Task<OperationResult> ChangeStatusAsync(int id, ProductStatusChange change, string version, CancellationToken cancellationToken = default);
}

/// <summary>Ana sayfadaki "Seçtiklerimiz" sırası.</summary>
public static class FeaturedProducts
{
    /// <summary>Sıradaki yer sayısı; satıcı en fazla bu kadar ürün seçer, boş kalanı en yeniler doldurur.</summary>
    public const int Max = 8;
}

public enum ProductStatusChange
{
    Publish,
    Unpublish,
    Archive,
}

public enum MoveDirection
{
    Up,
    Down,
}

// Query: ad (TR/EN) veya adres içinde geçen metin; boşsa filtre yok. En fazla MaxQueryLength karakter. FeaturedOnly: sadece "Seçtiklerimiz".
public sealed record ProductListFilter(int? CategoryId = null, ProductStatus? Status = null, string? Query = null, bool FeaturedOnly = false)
{
    public const int MaxQueryLength = 100;
}

/// <summary>Liste satırı. Fiyat TRY (satıcının en çok baktığı); yoksa null.</summary>
public sealed record ProductListItem(
    int Id,
    string NameTr,
    string CategoryNameTr,
    ProductStatus Status,
    string? ThumbUrl,
    decimal? PriceTry,
    bool IsFeatured,
    DateTimeOffset UpdatedAt);

public sealed record ProductEditView(
    int Id,
    string Version,
    ProductStatus Status,
    ProductDetailsInput Details,
    IReadOnlyList<PriceRow> Prices,
    IReadOnlyList<ImageRow> Images,
    IReadOnlyList<OptionGroupRow> OptionGroups,
    IReadOnlyList<string> PublishProblems)
{
    /// <summary>Türkiye için satıcının yazdığı TL fiyatı; null ise dolardan hesaplanır.</summary>
    public decimal? TurkeyPrice { get; init; }

    /// <summary>Türkiye dışındaki bölgeler: müşterinin gördüğü fiyat ve varsa bu ürüne özel yazılan fiyat.</summary>
    public IReadOnlyList<RegionPriceRow> Regions { get; init; } = [];
}

/// <summary>Shown: vitrindeki fiyat (dolar fiyatı girilmemişse null). Own: satıcının bu bölge için yazdığı fiyat (yoksa null).</summary>
public sealed record RegionPriceRow(int ZoneId, string Name, decimal Percent, Currency Currency, Money? Shown, decimal? Own);

/// <summary>Her para birimi için bir satır (fiyat girilmemişse Amount null).</summary>
public sealed record PriceRow(Currency Currency, decimal? Amount, decimal? CompareAtAmount);

public sealed record ImageRow(int Id, string ThumbUrl, int Width, int Height, string AltTr, string AltEn)
{
    /// <summary>Kırpma ekranı için kırpılmamış görsel.</summary>
    public string EditorUrl { get; init; } = string.Empty;

    public ImageCrop? Crop { get; init; }
}

public sealed record OptionGroupRow(
    int Id,
    string NameTr,
    string NameEn,
    OptionDisplay Display,
    bool IsRequired,
    int SortOrder,
    IReadOnlyList<OptionValueRow> Values);

/// <summary>Adjustments: fark tanımlı para birimleri (boşsa fark yok).</summary>
public sealed record OptionValueRow(
    int Id,
    string LabelTr,
    string LabelEn,
    string? SwatchHex,
    int SortOrder,
    bool IsAvailable,
    IReadOnlyList<AdjustmentInput> Adjustments);

public sealed class ProductCreateInput
{
    public int CategoryId { get; set; }

    public string NameTr { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;
}

public sealed class ProductDetailsInput
{
    public int CategoryId { get; set; }

    public string NameTr { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    /// <summary>Boşsa addan üretilir.</summary>
    public string? SlugTr { get; set; }

    public string? SlugEn { get; set; }

    public string DescriptionTr { get; set; } = string.Empty;

    public string DescriptionEn { get; set; } = string.Empty;

    public string CareNotesTr { get; set; } = string.Empty;

    public string CareNotesEn { get; set; } = string.Empty;

    /// <summary>Ölçüler ve malzeme (ör. "En 35 cm · Boy 30 cm · %100 pamuk").</summary>
    public string SizeInfoTr { get; set; } = string.Empty;

    public string SizeInfoEn { get; set; } = string.Empty;

    public int ProductionDaysMin { get; set; } = 1;

    public int ProductionDaysMax { get; set; } = 1;

    /// <summary>Yaklaşık el emeği (saat); boş bırakılabilir.</summary>
    public int? CraftHours { get; set; }

    public bool IsFeatured { get; set; }

    /// <summary>Formda gösterilmez; gönderilmezse (null) mevcut sıra korunur. Sıra ürünler listesindeki ok düğmeleriyle değişir.</summary>
    public int? SortOrder { get; set; }

    public string Version { get; set; } = string.Empty;
}

public sealed class ProductPricesInput
{
    public List<PriceInput> Prices { get; set; } = [];

    /// <summary>Türkiye (TL) ve bölge fiyatları birlikte; null ise mevcut bölge fiyatları değişmez.</summary>
    public RegionPricesInput? Regional { get; set; }

    public string Version { get; set; } = string.Empty;
}

public sealed class RegionPricesInput
{
    /// <summary>Türkiye fiyatı (TL). Boşsa dolar fiyatından kurla hesaplanır.</summary>
    public decimal? Turkey { get; set; }

    /// <summary>Bölgeye özel fiyatlar, bölgenin para biriminde. Tutarı boş olan bölge kendi fiyat farkını kullanır.</summary>
    public List<RegionPriceInput> Zones { get; set; } = [];
}

public sealed class RegionPriceInput
{
    public int ZoneId { get; set; }

    public decimal? Amount { get; set; }
}

public sealed class PriceInput
{
    public Currency Currency { get; set; }

    public decimal? Amount { get; set; }

    public decimal? CompareAtAmount { get; set; }
}

public sealed class ImageAltInput
{
    public string AltTr { get; set; } = string.Empty;

    public string AltEn { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;
}

public sealed class OptionGroupInput
{
    public string NameTr { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    /// <summary>
    /// Formda gösterilmez: görünüm değerlerin renklerinden belirlenir (renkli değer varsa renk kutucukları, yoksa düğmeler).
    /// Null gönderilirse yeni grup düğme görünümüyle açılır, mevcut grubun görünümü korunur.
    /// </summary>
    public OptionDisplay? Display { get; set; }

    public bool IsRequired { get; set; }

    /// <summary>Formda gösterilmez; null ise yeni grup sona eklenir, mevcut grubun sırası korunur.</summary>
    public int? SortOrder { get; set; }

    public string Version { get; set; } = string.Empty;
}

public sealed class OptionValueInput
{
    public string LabelTr { get; set; } = string.Empty;

    public string LabelEn { get; set; } = string.Empty;

    /// <summary>#RRGGBB; renk olmayan seçeneklerde boş.</summary>
    public string? SwatchHex { get; set; }

    /// <summary>Formda gösterilmez; null ise mevcut değerin sırası korunur (yeni değer her zaman sona eklenir).</summary>
    public int? SortOrder { get; set; }

    public bool IsAvailable { get; set; } = true;

    /// <summary>Para birimi başına fiyat farkı. Hepsi boş = fark yok; biri dolu ise hepsi dolu olmalı (yayın kuralı).</summary>
    public List<AdjustmentInput> Adjustments { get; set; } = [];

    public string Version { get; set; } = string.Empty;
}

public sealed class AdjustmentInput
{
    public Currency Currency { get; set; }

    public decimal? Amount { get; set; }
}
