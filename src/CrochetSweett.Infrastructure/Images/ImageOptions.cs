namespace CrochetSweett.Infrastructure.Images;

/// <summary>
/// "Images" ayar bölümü. Cloudinary bilgileri asla repoya yazılmaz (user-secrets / hosting ortam değişkenleri).
/// Cloudinary ayarlı değilse ve AllowLocalFallback açıksa (sadece Development/Testing) görseller yerel klasöre yazılır.
/// </summary>
public sealed class ImageOptions
{
    public const string SectionName = "Images";

    public string? CloudName { get; set; }

    public string? ApiKey { get; set; }

    public string? ApiSecret { get; set; }

    /// <summary>Cloudinary'de klasör (ör. "crochetsweett/products").</summary>
    public string Folder { get; set; } = "crochetsweett";

    public bool AllowLocalFallback { get; set; }

    public bool CloudinaryConfigured =>
        !string.IsNullOrWhiteSpace(CloudName) && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiSecret);

    /// <summary>ImageSize → piksel genişlik.</summary>
    public static int WidthOf(Application.Images.ImageSize size) => size switch
    {
        Application.Images.ImageSize.Thumb => 160,
        Application.Images.ImageSize.Card => 640,
        Application.Images.ImageSize.Gallery => 1400,
        Application.Images.ImageSize.Detail => 1400,
        Application.Images.ImageSize.Zoom => 2400,
        _ => throw new ArgumentOutOfRangeException(nameof(size), size, null),
    };

    /// <summary>Vitrin çerçevesine (4:5) kırpılan boyutlar; diğerleri orijinal oranını korur.</summary>
    public static bool IsCropped(Application.Images.ImageSize size) =>
        size is Application.Images.ImageSize.Thumb or Application.Images.ImageSize.Card or Application.Images.ImageSize.Gallery;
}
