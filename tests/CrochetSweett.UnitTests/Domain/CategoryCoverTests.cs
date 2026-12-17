using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.UnitTests.Domain;

public sealed class CategoryCoverTests
{
    private static Category NewCategory() =>
        Category.Create(new LocalizedText("Bags", "Çantalar"), new LocalizedText("bags", "cantalar"), 0, true);

    [Fact]
    public void New_category_has_no_cover_product()
    {
        Assert.Null(NewCategory().CoverProductId);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(int.MaxValue)]
    public void Positive_cover_product_id_is_kept(int id)
    {
        var category = NewCategory();

        category.SetCoverProduct(id);

        Assert.Equal(id, category.CoverProductId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Null_zero_and_negative_cover_product_id_mean_automatic(int? id)
    {
        var category = NewCategory();
        category.SetCoverProduct(7);

        category.SetCoverProduct(id);

        Assert.Null(category.CoverProductId);
    }

    [Fact]
    public void Updating_the_category_keeps_the_chosen_cover()
    {
        var category = NewCategory();
        category.SetCoverProduct(7);

        category.Update(new LocalizedText("Totes", "Kol çantaları"), new LocalizedText("totes", "kol-cantalari"), 2, false);

        Assert.Equal(7, category.CoverProductId);
    }
}
