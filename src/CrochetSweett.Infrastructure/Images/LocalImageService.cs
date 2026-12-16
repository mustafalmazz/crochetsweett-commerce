using CrochetSweett.Application.Images;
using CrochetSweett.Domain.Common;
using Microsoft.AspNetCore.Hosting;

namespace CrochetSweett.Infrastructure.Images;

/// <summary>
/// SADECE geliştirme/test: Cloudinary hesabı yokken görselleri wwwroot/uploads-dev altına yazar.
/// Boyutlandırma yapmaz; tüm boyutlarda orijinal dosya döner.
/// </summary>
internal sealed class LocalImageService(IWebHostEnvironment environment) : IImageService
{
    public const string UrlPrefix = "/uploads-dev/";
    internal const string PublicIdPrefix = "local/";

    private string Root => Path.Combine(environment.WebRootPath, "uploads-dev");

    public async Task<UploadedImage> UploadAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var info = ImageProbe.Inspect(content);
        Directory.CreateDirectory(Root);

        var name = $"{Guid.NewGuid():N}.{info.Extension}";
        await using (var file = File.Create(Path.Combine(Root, name)))
        {
            await content.CopyToAsync(file, cancellationToken);
        }

        // Boyut okunamadıysa (HEIC vb.) yerleşim için makul bir varsayılan.
        return new UploadedImage(PublicIdPrefix + name, info.Width > 0 ? info.Width : 1200, info.Height > 0 ? info.Height : 1500);
    }

    public Task DeleteAsync(string publicId, CancellationToken cancellationToken = default)
    {
        var path = ResolvePath(publicId);
        if (path is not null && File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <remarks>Geliştirme deposu kırpmaz; dosya olduğu gibi döner (vitrin CSS'i ortadan kırpar).</remarks>
    public string GetUrl(string publicId, ImageSize size, ImageCrop? crop = null) =>
        publicId.StartsWith(PublicIdPrefix, StringComparison.Ordinal)
            ? UrlPrefix + Uri.EscapeDataString(publicId[PublicIdPrefix.Length..])
            : UrlPrefix + "missing.png";

    /// <summary>Yol geçişine (../) karşı: sadece kendi ürettiğimiz düz dosya adlarını kabul eder.</summary>
    private string? ResolvePath(string publicId)
    {
        if (!publicId.StartsWith(PublicIdPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var name = publicId[PublicIdPrefix.Length..];
        return name.Length > 0 && name == Path.GetFileName(name) && !name.Contains("..", StringComparison.Ordinal)
            ? Path.Combine(Root, name)
            : null;
    }
}
