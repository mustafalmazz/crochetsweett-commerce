using CrochetSweett.Domain.Common;

namespace CrochetSweett.UnitTests.Domain;

public sealed class SlugTests
{
    [Theory]
    [InlineData("Çantalar ve Şallar", "cantalar-ve-sallar")]
    [InlineData("IĞDIR İpek Örgü", "igdir-ipek-orgu")]
    [InlineData("  Granny   Square -- Bags! ", "granny-square-bags")]
    [InlineData("Café Crème", "cafe-creme")]
    [InlineData("100% Cotton", "100-cotton")]
    [InlineData("", "")]
    [InlineData("!!!", "")]
    public void From_produces_ascii_lowercase_dash_separated(string input, string expected)
    {
        Assert.Equal(expected, Slug.From(input));
    }

    [Fact]
    public void From_is_culture_independent()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.Equal("item-list", Slug.From("ITEM LIST"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("bags", true)]
    [InlineData("granny-square-bag-2", true)]
    [InlineData("Bags", false)]
    [InlineData("-bags", false)]
    [InlineData("bags-", false)]
    [InlineData("bag--s", false)]
    [InlineData("çanta", false)]
    [InlineData("", false)]
    public void IsValid_accepts_only_canonical_slugs(string slug, bool expected)
    {
        Assert.Equal(expected, Slug.IsValid(slug));
    }

    [Fact]
    public void From_truncates_to_max_length_without_trailing_dash()
    {
        var slug = Slug.From(string.Join(' ', Enumerable.Repeat("abcdefghi", 20)));

        Assert.True(slug.Length <= Slug.MaxLength);
        Assert.True(Slug.IsValid(slug));
    }
}
