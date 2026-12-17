using CrochetSweett.Domain.Common;
using CrochetSweett.Application.Images;
using CrochetSweett.Infrastructure.Images;
using Microsoft.Extensions.Options;

namespace CrochetSweett.UnitTests.Infrastructure;

/// <summary>URL üretimi saf hesaptır; ağ çağrısı yapılmaz (UploadAsync/DeleteAsync çağrılmaz).</summary>
public sealed class CloudinaryImageUrlTests
{
    private const string PublicId = "crochetsweett/products/bag_abc";

    private static CloudinaryImageService Create(bool allowLocal = false) =>
        new(Options.Create(new ImageOptions
        {
            CloudName = "demo",
            ApiKey = "key",
            ApiSecret = "secret",
            AllowLocalFallback = allowLocal,
        }));

    private static string[] Parts(string url) => url.Split('/', ',');

    [Theory]
    [InlineData(ImageSize.Thumb, 160, 200)]
    [InlineData(ImageSize.Card, 640, 800)]
    [InlineData(ImageSize.Gallery, 1400, 1750)]
    public void Cropped_sizes_fill_a_four_by_five_frame_around_the_subject(ImageSize size, int width, int height)
    {
        var url = Create().GetUrl(PublicId, size);
        var parts = Parts(url);

        Assert.Contains("c_fill", parts);
        Assert.Contains("g_center", parts); // "auto" her boyutta farklı bölge seçip fotoğrafı kaydırıyordu
        Assert.DoesNotContain("g_auto", parts);
        Assert.Contains($"w_{width}", parts);
        Assert.Contains($"h_{height}", parts);
        Assert.DoesNotContain("c_limit", parts);
    }

    [Theory]
    [InlineData(ImageSize.Detail, 1400)]
    [InlineData(ImageSize.Zoom, 2400)]
    public void Detail_and_zoom_keep_the_original_proportions(ImageSize size, int width)
    {
        var parts = Parts(Create().GetUrl(PublicId, size));

        Assert.Contains("c_limit", parts);
        Assert.Contains($"w_{width}", parts);
        Assert.DoesNotContain("c_fill", parts);
        Assert.DoesNotContain("g_auto", parts);
        Assert.DoesNotContain(parts, p => p.StartsWith("h_", StringComparison.Ordinal));
    }

    [Fact]
    public void Url_is_secure_automatic_format_and_quality_for_the_cloud_and_public_id()
    {
        var url = Create().GetUrl(PublicId, ImageSize.Card);
        var parts = Parts(url);

        Assert.StartsWith("https://res.cloudinary.com/demo/image/upload/", url, StringComparison.Ordinal);
        Assert.Contains("f_auto", parts);
        Assert.Contains("q_auto", parts);
        Assert.EndsWith(PublicId, url, StringComparison.Ordinal);
    }

    [Fact]
    public void Url_never_contains_the_api_secret_or_key()
    {
        var url = Create().GetUrl(PublicId, ImageSize.Card);

        Assert.DoesNotContain("secret", url, StringComparison.Ordinal);
        Assert.DoesNotContain("key", url, StringComparison.Ordinal);
    }

    [Fact]
    public void Placeholder_is_a_tiny_blurred_four_by_five_image()
    {
        var url = Create().GetPlaceholderUrl(PublicId);

        Assert.NotNull(url);
        var parts = Parts(url);
        Assert.Contains("w_32", parts);
        Assert.Contains("h_40", parts);
        Assert.Contains("c_fill", parts);
        Assert.Contains("g_center", parts);
        Assert.Contains("e_blur:200", parts);
        Assert.EndsWith(PublicId, url, StringComparison.Ordinal);
    }

    [Fact]
    public void Chosen_region_is_cut_first_with_ratio_values_in_every_cropped_size_and_the_placeholder()
    {
        var service = Create();
        var crop = new ImageCrop(0.1m, 0m, 0.45m, 1m);
        const string Region = "c_crop,h_1.0,w_0.45,x_0.1,y_0.0/";

        foreach (var size in new[] { ImageSize.Thumb, ImageSize.Card, ImageSize.Gallery })
        {
            var url = service.GetUrl(PublicId, size, crop);
            Assert.Contains(Region, url, StringComparison.Ordinal); // "1.0" = tamamı; "1" bir piksel olurdu
            Assert.True(url.IndexOf(Region, StringComparison.Ordinal) < url.IndexOf("c_fill", StringComparison.Ordinal));
        }

        Assert.Contains(Region, service.GetPlaceholderUrl(PublicId, crop), StringComparison.Ordinal);
        // Yakınlaştırmada da aynı bölge kesilir (ekran görüntüsü kenarları görünmesin), 4:5 doldurma yapılmaz.
        var zoom = service.GetUrl(PublicId, ImageSize.Zoom, crop);
        Assert.Contains(Region, zoom, StringComparison.Ordinal);
        Assert.Contains("c_limit,f_auto,q_auto,w_2400", zoom, StringComparison.Ordinal);
        Assert.DoesNotContain("c_fill", zoom, StringComparison.Ordinal);
        Assert.DoesNotContain("c_crop", service.GetUrl(PublicId, ImageSize.Zoom), StringComparison.Ordinal);
        Assert.DoesNotContain("c_crop", service.GetUrl(PublicId, ImageSize.Detail, crop), StringComparison.Ordinal);
    }

    [Fact]
    public void Legacy_local_image_has_no_placeholder_and_a_local_url_when_fallback_is_on()
    {
        var service = Create(allowLocal: true);
        var publicId = LocalImageService.PublicIdPrefix + "old.png";

        Assert.Null(service.GetPlaceholderUrl(publicId));
        Assert.StartsWith(LocalImageService.UrlPrefix, service.GetUrl(publicId, ImageSize.Card), StringComparison.Ordinal);
    }

    [Fact]
    public void Local_prefix_is_an_ordinary_cloudinary_id_when_fallback_is_off()
    {
        var service = Create(allowLocal: false);
        var publicId = LocalImageService.PublicIdPrefix + "old.png";

        Assert.NotNull(service.GetPlaceholderUrl(publicId));
        Assert.StartsWith("https://res.cloudinary.com/demo/", service.GetUrl(publicId, ImageSize.Card), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ImageSize.Thumb, true)]
    [InlineData(ImageSize.Card, true)]
    [InlineData(ImageSize.Gallery, true)]
    [InlineData(ImageSize.Detail, false)]
    [InlineData(ImageSize.Zoom, false)]
    public void Only_storefront_frame_sizes_are_cropped(ImageSize size, bool cropped)
    {
        Assert.Equal(cropped, ImageOptions.IsCropped(size));
    }
}
