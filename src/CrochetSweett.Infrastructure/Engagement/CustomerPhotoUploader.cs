using CrochetSweett.Application.Engagement;
using CrochetSweett.Application.Images;
using CrochetSweett.Domain.Engagement;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Engagement;

/// <summary>
/// Müşteri fotoğraflarını (özel sipariş, yorum) yükler. Sayı ve boyut sınırı burada; dosya türü ve bozukluk
/// IImageService'te (içerikten) denetlenir. Bir dosya başarısız olursa o ana kadar yüklenenler silinir.
/// </summary>
internal sealed partial class CustomerPhotoUploader(IImageService images, ILogger<CustomerPhotoUploader> logger)
{
    /// <summary>Başarılıysa fotoğraflar, değilse resx hata anahtarı (Validation.Photos).</summary>
    public async Task<(IReadOnlyList<CustomerPhoto>? Photos, string? ErrorKey)> UploadAsync(
        IReadOnlyList<UploadFile> files,
        CancellationToken cancellationToken)
    {
        var real = files.Where(f => f.Length > 0).ToList();
        if (real.Count == 0)
        {
            return ([], null);
        }

        if (real.Count > UploadLimits.MaxFiles || real.Any(f => f.Length > UploadLimits.MaxFileBytes))
        {
            return (null, EngagementErrors.Photos);
        }

        var uploaded = new List<CustomerPhoto>();
        try
        {
            foreach (var file in real)
            {
                await using var buffer = new MemoryStream();
                await file.Content.CopyToAsync(buffer, cancellationToken);
                if (buffer.Length > UploadLimits.MaxFileBytes)
                {
                    throw new InvalidImageException("Dosya çok büyük.");
                }

                buffer.Position = 0;
                var image = await images.UploadAsync(buffer, file.FileName, cancellationToken);
                uploaded.Add(new CustomerPhoto(image.PublicId, image.Width, image.Height));
            }
        }
        catch (InvalidImageException)
        {
            await DeleteAsync(uploaded);
            return (null, EngagementErrors.Photos);
        }

        return (uploaded, null);
    }

    /// <summary>Kayıt başarısız olursa ya da kayıt silinirse fotoğrafları depodan kaldırır. Hata sadece loglanır.</summary>
    public async Task DeleteAsync(IEnumerable<CustomerPhoto> photos)
    {
        foreach (var photo in photos)
        {
            try
            {
                await images.DeleteAsync(photo.PublicId, CancellationToken.None);
            }
#pragma warning disable CA1031 // Depo temizliği ana işlemin sonucunu bozmamalı.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogDeleteFailed(ex, photo.PublicId);
            }
        }
    }

    public ReviewPhotoView View(CustomerPhoto photo) =>
        new(images.GetUrl(photo.PublicId, ImageSize.Thumb), images.GetUrl(photo.PublicId, ImageSize.Detail), photo.Width, photo.Height);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Müşteri fotoğrafı depodan silinemedi: {PublicId}")]
    private partial void LogDeleteFailed(Exception exception, string publicId);
}
