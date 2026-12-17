using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Content;

/// <summary>Vitrin görselinin düğmesi nereye gider. Adres her dilde ayrı olduğu için hedef kimlikle saklanır.</summary>
public enum SlideLink
{
    AllProducts,
    Category,
    Product,
    CustomOrder,
}

/// <summary>
/// Ana sayfa vitrini (en fazla <see cref="MaxSlides"/>): fotoğraf + başlık + kısa metin + düğme. Hiç etkin görsel yoksa
/// ana sayfa varsayılan karşılamayı gösterir. Başlık iki dilde zorunlu; metin ve düğme yazısı isteğe bağlı.
/// </summary>
public sealed class HomeSlide : Entity, IAuditable
{
    public const int MaxSlides = 3;
    public const int TitleMaxLength = 80;
    public const int TextMaxLength = 220;
    public const int ButtonMaxLength = 40;

    private HomeSlide()
    {
        ImagePublicId = string.Empty;
        Title = LocalizedText.Empty;
        Text = LocalizedText.Empty;
        ButtonLabel = LocalizedText.Empty;
    }

    public string ImagePublicId { get; private set; }

    public int ImageWidth { get; private set; }

    public int ImageHeight { get; private set; }

    public LocalizedText Title { get; private set; }

    public LocalizedText Text { get; private set; }

    public LocalizedText ButtonLabel { get; private set; }

    public SlideLink Link { get; private set; }

    /// <summary>Kategori ya da ürün kimliği (diğer bağlantılarda null).</summary>
    public int? LinkTargetId { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static HomeSlide Create(string imagePublicId, int width, int height)
    {
        var slide = new HomeSlide { IsActive = true };
        slide.ReplaceImage(imagePublicId, width, height);
        return slide;
    }

    /// <summary>Fotoğrafı değiştirir; depodan silinmesi için önceki public id'yi döner.</summary>
    public string ReplaceImage(string imagePublicId, int width, int height)
    {
        if (string.IsNullOrWhiteSpace(imagePublicId) || width <= 0 || height <= 0)
        {
            throw new DomainException("Vitrin için bir fotoğraf yükleyin.");
        }

        var previous = ImagePublicId;
        ImagePublicId = imagePublicId;
        ImageWidth = width;
        ImageHeight = height;
        FocusX = 50;
        FocusY = 50;
        return previous;
    }

    /// <summary>Fotoğrafın odak noktası (yüzde, sol üstten). Görsel ekranda hangi şekle kırpılırsa kırpılsın bu nokta görünür kalır.</summary>
    public int FocusX { get; private set; } = 50;

    public int FocusY { get; private set; } = 50;

    public void SetFocus(int x, int y)
    {
        FocusX = Math.Clamp(x, 0, 100);
        FocusY = Math.Clamp(y, 0, 100);
    }

    /// <summary>Sıra numarasını değiştirir (yukarı/aşağı taşıma için).</summary>
    public void SetSortOrder(int sortOrder) => SortOrder = sortOrder;

    public void Update(
        LocalizedText title,
        LocalizedText text,
        LocalizedText buttonLabel,
        SlideLink link,
        int? linkTargetId,
        int sortOrder,
        bool isActive)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(buttonLabel);

        if (!title.IsComplete)
        {
            throw new DomainException("Başlığı Türkçe ve İngilizce olarak yazın.");
        }

        Check(title, TitleMaxLength, "Başlık");
        Check(text, TextMaxLength, "Metin");
        Check(buttonLabel, ButtonMaxLength, "Düğme yazısı");

        if (!Enum.IsDefined(link))
        {
            throw new DomainException("Düğmenin gideceği yeri seçin.");
        }

        var needsTarget = link is SlideLink.Category or SlideLink.Product;
        if (needsTarget && linkTargetId is not > 0)
        {
            throw new DomainException(link == SlideLink.Category ? "Düğme için bir kategori seçin." : "Düğme için bir ürün seçin.");
        }

        Title = title;
        Text = text;
        ButtonLabel = buttonLabel;
        Link = link;
        LinkTargetId = needsTarget ? linkTargetId : null;
        SortOrder = sortOrder;
        IsActive = isActive;
    }

    private static void Check(LocalizedText value, int max, string label)
    {
        if (value.Tr.Length > max || value.En.Length > max)
        {
            throw new DomainException($"{label} en fazla {max} karakter olabilir.");
        }
    }
}
