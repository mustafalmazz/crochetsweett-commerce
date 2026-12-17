using System.Globalization;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using CrochetSweett.Application.Images;
using CrochetSweett.Domain.Common;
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

    public string GetUrl(string publicId, ImageSize size, ImageCrop? crop = null) =>
        IsLegacyLocal(publicId)
            ? LocalImageService.UrlPrefix + Uri.EscapeDataString(publicId[LocalImageService.PublicIdPrefix.Length..])
            : _cloudinary.Api.UrlImgUp
            .Transform(Resize(size, crop).FetchFormat("auto").Quality("auto"))
            .BuildUrl(publicId);

    public string? GetPlaceholderUrl(string publicId, ImageCrop? crop = null) =>
        IsLegacyLocal(publicId)
            ? null
            : _cloudinary.Api.UrlImgUp
            .Transform(Fill(32, crop).Effect("blur:200").FetchFormat("auto").Quality("auto"))
            .BuildUrl(publicId);

    private static Transformation Resize(ImageSize size, ImageCrop? crop)
    {
        var width = ImageOptions.WidthOf(size);
        if (ImageOptions.IsCropped(size))
        {
            return Fill(width, crop);
        }

        // Yakınlaştırma: satıcının seçtiği bölge kesilir (ekran görüntüsündeki yazılar vb. büyütünce de görünmesin),
        // sonra büyütmeden sınırlanır. Detail (vitrin, hakkımızda) kırpılmaz.
        var limit = new Transformation();
        if (size == ImageSize.Zoom && crop is not null)
        {
            limit = limit
                .X(Ratio(crop.X)).Y(Ratio(crop.Y)).Width(Ratio(crop.Width)).Height(Ratio(crop.Height))
                .Crop("crop")
                .Chain();
        }

        return limit.Width(width.ToString(CultureInfo.InvariantCulture)).Crop("limit");
    }

    /// <summary>
    /// 4:5 kırpma. Satıcının seçtiği bölge varsa önce o kesilir (oran değerleri: x_0.1 = %10), sonra 4:5'e sığdırılır;
    /// yoksa ortadan kırpılır. Bölge her boyutta aynıdır: eskiden kullanılan "gravity auto" küçük ön görüntü ile
    /// büyük görsel için farklı bölgeler seçip fotoğrafın yüklenirken kaymasına yol açıyordu.
    /// </summary>
    private static Transformation Fill(int width, ImageCrop? crop)
    {
        var fill = new Transformation();
        if (crop is not null)
        {
            fill = fill
                .X(Ratio(crop.X)).Y(Ratio(crop.Y)).Width(Ratio(crop.Width)).Height(Ratio(crop.Height))
                .Crop("crop")
                .Chain();
        }

        return fill
            .Width(width.ToString(CultureInfo.InvariantCulture))
            .Height((width * 5 / 4).ToString(CultureInfo.InvariantCulture))
            .Crop("fill")
            .Gravity("center");
    }

    // Cloudinary'de ondalıklı değer orandır; "1" bir piksel, "1.0" tamamı demektir: her zaman ondalıkla yazılır.
    private static string Ratio(decimal value) => value.ToString("0.0####", CultureInfo.InvariantCulture);

    /// <summary>
    /// Geliştirmede Cloudinary'ye geçmeden önce yerel klasöre yüklenmiş görseller ("local/..."): sadece
    /// AllowLocalFallback açıkken (Development/Testing) yerelden gösterilir. Canlıda bu ayar kapalıdır.
    /// </summary>
    private bool IsLegacyLocal(string publicId) =>
        _options.AllowLocalFallback && publicId.StartsWith(LocalImageService.PublicIdPrefix, StringComparison.Ordinal);
}
