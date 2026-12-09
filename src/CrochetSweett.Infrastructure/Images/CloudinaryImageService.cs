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
        await _cloudinary.DestroyAsync(new DeletionParams(publicId) { ResourceType = ResourceType.Image });
    }

    public string GetUrl(string publicId, ImageSize size) =>
        _cloudinary.Api.UrlImgUp
            .Transform(new Transformation()
                .Width(ImageOptions.WidthOf(size).ToString(CultureInfo.InvariantCulture))
                .Crop("limit")
                .FetchFormat("auto")
                .Quality("auto"))
            .BuildUrl(publicId);
}
