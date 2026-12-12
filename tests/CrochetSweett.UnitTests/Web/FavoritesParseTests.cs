using CrochetSweett.Web.Catalog;

namespace CrochetSweett.UnitTests.Web;

public sealed class FavoritesParseTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    public void Missing_or_empty_cookie_gives_no_favorites(string? value)
    {
        Assert.Empty(Favorites.Parse(value));
    }

    [Fact]
    public void Order_is_kept_and_repeats_are_dropped()
    {
        Assert.Equal([3, 1], Favorites.Parse("3.1.3"));
        Assert.Equal([12, 5, 3], Favorites.Parse("12.5.3.5.12"));
    }

    [Fact]
    public void Broken_parts_are_skipped()
    {
        Assert.Equal([4, 9], Favorites.Parse("a.-2.0.4.99999999999.1e3.+7.9. .x"));
    }

    [Fact]
    public void Parts_are_trimmed()
    {
        Assert.Equal([2, 8], Favorites.Parse(" 2 . 8 "));
    }

    [Fact]
    public void At_most_sixty_products_are_read()
    {
        var value = string.Join('.', Enumerable.Range(1, 100));

        var ids = Favorites.Parse(value);

        Assert.Equal(Favorites.Max, ids.Count);
        Assert.Equal(60, Favorites.Max);
        Assert.Equal(Enumerable.Range(1, 60), ids);
    }

    [Fact]
    public void Repeats_do_not_use_up_the_limit()
    {
        var value = string.Join('.', Enumerable.Range(1, 60).Concat(Enumerable.Range(1, 60)).Concat([61]));

        var ids = Favorites.Parse(value);

        Assert.Equal(60, ids.Count);
        Assert.DoesNotContain(61, ids);
    }

    [Fact]
    public void Parsing_does_not_depend_on_the_current_culture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

            Assert.Equal([1, 2], Favorites.Parse("1.2"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }
}
