using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Common;
using CrochetSweett.Domain.Content;

namespace CrochetSweett.Application.Content;

/// <summary>Ana sayfa vitrini: vitrinde etkin görseller, admin'de en fazla <see cref="HomeSlide.MaxSlides"/> kayıt.</summary>
public interface IHomeSlideService
{
    /// <summary>
    /// Vitrin: etkin görseller sırayla, dile göre metin ve düğme hedefi. Hedef artık görünmüyorsa (kategori gizlendi,
    /// ürün yayından kalktı) düğme "Tüm ürünler"e gider.
    /// </summary>
    Task<IReadOnlyList<HomeSlideView>> ListActiveAsync(string culture, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HomeSlideAdminItem>> ListForAdminAsync(CancellationToken cancellationToken = default);

    Task<HomeSlideAdminItem?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Yeni görsel: fotoğraf zorunlu. En fazla <see cref="HomeSlide.MaxSlides"/>. Başarıda yeni kimlik.</summary>
    Task<OperationResult> CreateAsync(HomeSlideInput input, Stream? image, string? fileName, CancellationToken cancellationToken = default);

    /// <summary>Metin ve bağlantıyı kaydeder; fotoğraf verilirse eskisinin yerine geçer.</summary>
    Task<OperationResult> UpdateAsync(int id, HomeSlideInput input, Stream? image, string? fileName, CancellationToken cancellationToken = default);

    Task<OperationResult> DeleteAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Görseli vitrinde bir sıra yukarı/aşağı taşır (komşuyla yer değiştirir; uçta değişiklik olmaz).</summary>
    Task<OperationResult> MoveAsync(int id, MoveDirection direction, CancellationToken cancellationToken = default);
}

/// <summary>Url: geniş görsel (ImageSize.Detail); Link + slug ile adres Web katmanında kurulur.</summary>
public sealed record HomeSlideView(
    int Id,
    string ImageUrl,
    int ImageWidth,
    int ImageHeight,
    string Title,
    string Text,
    string ButtonLabel,
    SlideLink Link,
    string? TargetSlug)
{
    /// <summary>Odak noktası (yüzde); vitrinde object-position olarak kullanılır.</summary>
    public int FocusX { get; init; } = 50;

    public int FocusY { get; init; } = 50;
}

public sealed record HomeSlideAdminItem(
    int Id,
    string ThumbUrl,
    HomeSlideInput Input,
    string TargetName)
{
    /// <summary>Odak noktası seçimi için kırpılmamış görsel.</summary>
    public string EditorUrl { get; init; } = string.Empty;
}

public sealed class HomeSlideInput
{
    /// <summary>Odak noktası (yüzde, 0–100); gönderilmezse değişmez.</summary>
    public int? FocusX { get; set; }

    public int? FocusY { get; set; }

    public string? TitleTr { get; set; }

    public string? TitleEn { get; set; }

    public string? TextTr { get; set; }

    public string? TextEn { get; set; }

    public string? ButtonTr { get; set; }

    public string? ButtonEn { get; set; }

    public SlideLink Link { get; set; }

    public int? CategoryId { get; set; }

    public int? ProductId { get; set; }

    /// <summary>Formda gösterilmez; gönderilmezse (null) yeni görsel sona eklenir, mevcut görselin sırası korunur.</summary>
    public int? SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}
