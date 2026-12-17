using CrochetSweett.Domain.Common;
using CrochetSweett.Web.Areas.Admin.Controllers;

namespace CrochetSweett.UnitTests.Web;

public sealed class CropTextTests
{
    [Fact]
    public void Reads_ratio_values_and_writes_them_back()
    {
        var crop = CropText.Parse("0.10625,0.0,0.45,1.0");

        Assert.Equal(new ImageCrop(0.10625m, 0m, 0.45m, 1m), crop);
        Assert.Equal("0.10625,0,0.45,1", CropText.Format(crop));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0.1,0.2,0.3")]
    [InlineData("a,b,c,d")]
    [InlineData("0.8,0,0.5,1")]   // sağdan taşıyor
    [InlineData("0,0,0.01,0.01")] // aşırı küçük
    [InlineData("-0.1,0,0.5,0.5")]
    public void Missing_or_invalid_region_means_center_crop(string? text) => Assert.Null(CropText.Parse(text));

    [Fact]
    public void Rounding_overshoot_at_the_edge_is_trimmed()
    {
        var crop = new ImageCrop(0.55m, 0m, 0.45005m, 1m);

        Assert.Equal(0.45m, crop.Width);
    }
}
