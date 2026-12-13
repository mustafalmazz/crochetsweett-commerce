using System.Globalization;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using CrochetSweett.Application.Images;
using Microsoft.Extensions.Options;

namespace CrochetSweett.Infrastructure.Images;

internal sealed class CloudinaryImageService : IImageService
{
    private readonly Cloudinary _cloudinary;
    private readonly ImageOptions _options;

    public CloudinaryImageService(IOptions<ImageOptions> options)
    {
        _options = options.Value;
        _cloudinary = new Cloudinary(new Account(_options.CloudName, _options.ApiKey, _options.ApiSecret));
        _cloudinary.Api.Secure = true;
    }

    public async Task<UploadedImage> UploadAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        ImageProbe.Inspect(content); // biçim ve boyut sınırı; geçersizse InvalidImageException

        var parameters = new ImageUploadParams
        {
            File = new FileDescription(Path.GetFileName(fileName), content),
            Folder = _options.Folder,
            UseFilename = false,
            UniqueFilename = true,
            Overwrite = false,
        };

        var result = await _cloudinary.UploadAsync(parameters, cancellationToken);
        if (result.Error is not null || string.IsNullOrEmpty(result.PublicId))
        {
            throw new InvalidImageException("Görsel yüklenemedi: " + (result.Error?.Message ?? "bilinmeyen hata"));
        }

        return new UploadedImage(result.PublicId, result.Width, result.Height);
    }

    public async Task DeleteAsync(string publicId, CancellationToken cancellationToken = default)
    {
        if (IsLegacyLocal(publicId))
        {
            return; // geliştirme klasöründeki eski görsel; Cloudinary'de yok
        }

        await _cloudinary.DestroyAsync(new DeletionParams(publicId) { ResourceType = ResourceType.Image });
    }

    public string GetUrl(string publicId, ImageSize size) =>
        IsLegacyLocal(publicId)
            ? LocalImageService.UrlPrefix + Uri.EscapeDataString(publicId[LocalImageService.PublicIdPrefix.Length..])
            : _cloudinary.Api.UrlImgUp
            .Transform(Resize(size).FetchFormat("auto").Quality("auto"))
            .BuildUrl(publicId);

    public string? GetPlaceholderUrl(string publicId) =>
        IsLegacyLocal(publicId)
            ? null
            : _cloudinary.Api.UrlImgUp
            .Transform(Fill(32).Effect("blur:200").FetchFormat("auto").Quality("auto"))
            .BuildUrl(publicId);

    private static Transformation Resize(ImageSize size)
    {
        var width = ImageOptions.WidthOf(size);
        return ImageOptions.IsCropped(size)
            ? Fill(width)
            : new Transformation().Width(width.ToString(CultureInfo.InvariantCulture)).Crop("limit");
    }

    /// <summary>4:5 kırpma; gravity "auto" fotoğraftaki ürünü bulup çerçevede tutar.</summary>
    private static Transformation Fill(int width) =>
        new Transformation()
            .Width(width.ToString(CultureInfo.InvariantCulture))
            .Height((width * 5 / 4).ToString(CultureInfo.InvariantCulture))
            .Crop("fill")
            .Gravity("auto");

    /// <summary>
    /// Geliştirmede Cloudinary'ye geçmeden önce yerel klasöre yüklenmiş görseller ("local/..."): sadece
    /// AllowLocalFallback açıkken (Development/Testing) yerelden gösterilir. Canlıda bu ayar kapalıdır.
    /// </summary>
    private bool IsLegacyLocal(string publicId) =>
        _options.AllowLocalFallback && publicId.StartsWith(LocalImageService.PublicIdPrefix, StringComparison.Ordinal);
}
