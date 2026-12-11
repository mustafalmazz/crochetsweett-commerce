using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Engagement;

/// <summary>Müşterinin yüklediği fotoğraf (özel sipariş için ilham görseli ya da yorum fotoğrafı). IImageService public id'si.</summary>
public sealed class CustomerPhoto : Entity
{
    public const int MaxPerSubmission = 3;

    private CustomerPhoto()
    {
        PublicId = string.Empty;
    }

    public CustomerPhoto(string publicId, int width, int height)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicId);
        PublicId = publicId;
        Width = width;
        Height = height;
    }

    public string PublicId { get; private set; }

    public int Width { get; private set; }

    public int Height { get; private set; }

    public int SortOrder { get; internal set; }

    internal static void AddAll(List<CustomerPhoto> target, IReadOnlyCollection<CustomerPhoto> photos)
    {
        if (photos.Count > MaxPerSubmission)
        {
            throw new DomainException(EngagementErrors.Photos);
        }

        var order = 0;
        foreach (var photo in photos)
        {
            photo.SortOrder = order++;
            target.Add(photo);
        }
    }
}
