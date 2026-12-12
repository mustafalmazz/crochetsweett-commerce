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

    string GetUrl(string publicId, ImageSize size);
}

public sealed record UploadedImage(string PublicId, int Width, int Height);

/// <summary>Sitede kullanılan görsel boyutları. Genişlikler implementasyonda tanımlıdır.</summary>
public enum ImageSize
{
    /// <summary>Admin listeleri, küçük önizleme (~160px).</summary>
    Thumb,

    /// <summary>Ürün kartı (~600px).</summary>
    Card,

    /// <summary>Ürün sayfası ana görsel (~1200px).</summary>
    Detail,

    /// <summary>Tam ekran galeri ve yakınlaştırma (~2400px; ilmekler seçilsin).</summary>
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
