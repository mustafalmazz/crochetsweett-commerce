using CrochetSweett.Application.Common;

namespace CrochetSweett.Application.Catalog;

/// <summary>Admin kategori yönetimi. ÖRNEK MODÜL: yeni admin modülleri bu kalıbı izler (arayüz + input/list DTO + OperationResult).</summary>
public interface ICategoryAdminService
{
    Task<IReadOnlyList<CategoryListItem>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Düzenleme formu için mevcut değerler; yoksa null.</summary>
    Task<CategoryInput?> GetForEditAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult> CreateAsync(CategoryInput input, CancellationToken cancellationToken = default);

    Task<OperationResult> UpdateAsync(int id, CategoryInput input, CancellationToken cancellationToken = default);

    /// <summary>Kategoriyi menüde bir sıra yukarı/aşağı taşır (komşuyla yer değiştirir; ilk/son uçta değişiklik olmaz).</summary>
    Task<OperationResult> MoveAsync(int id, MoveDirection direction, CancellationToken cancellationToken = default);

    /// <summary>Kategorideki fotoğraflı ürünler (kapak seçimi için), vitrindeki sırayla.</summary>
    Task<IReadOnlyList<CategoryCoverOption>> ListCoverOptionsAsync(int id, CancellationToken cancellationToken = default);
}

public sealed record CategoryListItem(int Id, string NameTr, string NameEn, int SortOrder, bool IsVisible, int ProductCount);

/// <summary>Kategori formu. Alan adları OperationResult hata anahtarlarıyla aynıdır.</summary>
public sealed class CategoryInput
{
    public string NameEn { get; set; } = string.Empty;

    public string NameTr { get; set; } = string.Empty;

    /// <summary>Boş bırakılırsa addan üretilir.</summary>
    public string? SlugEn { get; set; }

    public string? SlugTr { get; set; }

    /// <summary>Formda gösterilmez; gönderilmezse (null) yeni kategori sona eklenir, mevcut kategorinin sırası korunur.</summary>
    public int? SortOrder { get; set; }

    public bool IsVisible { get; set; } = true;

    /// <summary>Ana sayfa kartının kapak ürünü; boş ise kategorideki ilk ürün.</summary>
    public int? CoverProductId { get; set; }
}

/// <summary>Kapak seçimi için kategorideki fotoğraflı ürün.</summary>
public sealed record CategoryCoverOption(int ProductId, string Name, string ThumbUrl, bool IsPublished);

/// <summary>Vitrin için kategori okuma.</summary>
public interface ICategoryCatalog
{
    Task<IReadOnlyList<CategoryView>> ListVisibleAsync(string culture, CancellationToken cancellationToken = default);

    Task<CategoryView?> FindBySlugAsync(string culture, string slug, CancellationToken cancellationToken = default);

    /// <summary>
    /// Satışta ürünü olan görünür kategoriler, kapak fotoğrafıyla (ana sayfa kartları ve menü). Boş kategori listelenmez;
    /// sayfası yine açılır ama bağlantı verilmez.
    /// </summary>
    Task<IReadOnlyList<CategoryTile>> ListWithProductsAsync(string culture, CancellationToken cancellationToken = default);
}

/// <summary>Ana sayfa kategori kartı. Kapak: seçilen ürünün, yoksa kategorideki ilk ürünün ilk fotoğrafı (4:5, kırpılmış).</summary>
public sealed record CategoryTile(int Id, string Name, string Slug, string AlternateSlug, string? CoverUrl, string? CoverPlaceholderUrl);

/// <summary>Vitrin kategori görünümü; <see cref="AlternateSlug"/> dil değiştirici bağlantısı içindir.</summary>
public sealed record CategoryView(int Id, string Name, string Slug, string AlternateSlug);
