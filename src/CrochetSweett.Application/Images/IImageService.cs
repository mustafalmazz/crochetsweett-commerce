using CrochetSweett.Domain.Common;

namespace CrochetSweett.Application.Images;

/// <summary>
/// Görsel depolama. Uygulamanın geri kalanı sadece bu arayüzü bilir; veritabanında public id saklanır,
/// URL her zaman <see cref="GetUrl"/> ile üretilir. Canlıda Cloudinary, ayar yoksa geliştirme için yerel klasör.
/// </summary>
public interface IImageService
{
    /// <summary>Görseli yükler. Desteklenmeyen veya bozuk dosyada <see cref="InvalidImageException"/> fırlatır.</summary>
    Task<UploadedImage> UploadAsync(Stream content, string fileName, CancellationToken cancellationToken = default);

    Task DeleteAsync(string publicId, CancellationToken cancellationToken = default);

    /// <summary>Görselin istenen boyuttaki adresi.</summary>
    /// <param name="publicId">Depodaki kimlik (veritabanında saklanan).</param>
    /// <param name="size">Sitedeki kullanım boyutu.</param>
    /// <param name="crop">
    /// Kırpılan boyutlarda (Thumb, Card, Gallery ve ön görüntü) gösterilecek bölge; null ise fotoğraf ortadan kırpılır.
    /// Her boyutta aynı bölge kullanılır ki fotoğraf yüklenirken kaymasın. Zoom'da bölge kesilir ama 4:5'e zorlanmaz;
    /// Detail kırpılmaz.
    /// </param>
    string GetUrl(string publicId, ImageSize size, ImageCrop? crop = null);

    /// <summary>
    /// Fotoğraf inene kadar arkada görünen çok küçük, bulanık ön izleme (birkaç yüz bayt). Depo üretemiyorsa null.
    /// </summary>
    string? GetPlaceholderUrl(string publicId, ImageCrop? crop = null) => null;
}

public sealed record UploadedImage(string PublicId, int Width, int Height);

/// <summary>Sitede kullanılan görsel boyutları. Genişlikler implementasyonda tanımlıdır.</summary>
public enum ImageSize
{
    /// <summary>Küçük önizleme (160x200, 4:5 kırpma).</summary>
    Thumb,

    /// <summary>Ürün kartı (640x800, 4:5 kırpma).</summary>
    Card,

    /// <summary>Ürün sayfası galerisi (1400x1750, 4:5 kırpma).</summary>
    Gallery,

    /// <summary>Kırpılmamış geniş görsel: vitrin, hakkımızda (~1400px).</summary>
    Detail,

    /// <summary>Tam ekran galeri ve yakınlaştırma (~2400px; ilmekler seçilsin). Satıcının seçtiği bölge gösterilir.</summary>
    Zoom,
}

public sealed class InvalidImageException : Exception
{
    public InvalidImageException()
    {
    }

    public InvalidImageException(string message)
        : base(message)
    {
    }

    public InvalidImageException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
