using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Web.Catalog;

namespace CrochetSweett.UnitTests.Web;

public sealed class ProductListingTests
{
    [Theory]
    [InlineData(null, ProductSort.Featured)]
    [InlineData("", ProductSort.Featured)]
    [InlineData("bogus", ProductSort.Featured)]
    [InlineData("NEW", ProductSort.Featured)]
    [InlineData("new", ProductSort.Newest)]
    [InlineData("price-asc", ProductSort.PriceLow)]
    [InlineData("price-desc", ProductSort.PriceHigh)]
    public void Parse_reads_known_values_and_falls_back_to_featured(string? value, ProductSort expected) =>
        Assert.Equal(expected, ProductListing.Parse(value));

    [Fact]
    public void Query_value_round_trips_and_default_is_not_written_to_the_url()
    {
        Assert.Null(ProductListing.QueryValue(ProductSort.Featured));
        foreach (var sort in ProductListing.All.Where(s => s != ProductSort.Featured))
        {
            Assert.Equal(sort, ProductListing.Parse(ProductListing.QueryValue(sort)));
        }
    }

    [Fact]
    public void Apply_sorts_by_price_and_by_newest_and_keeps_featured_order()
    {
        IReadOnlyList<ProductCard> cards = [Card(2, 950m), Card(5, 2000m), Card(3, 1200m), Card(4, 1200m)];

        Assert.Equal([2, 5, 3, 4], Ids(ProductListing.Apply(cards, ProductSort.Featured)));
        Assert.Equal([5, 4, 3, 2], Ids(ProductListing.Apply(cards, ProductSort.Newest)));
        Assert.Equal([2, 3, 4, 5], Ids(ProductListing.Apply(cards, ProductSort.PriceLow))); // eşit fiyatta gelen sıra korunur
        Assert.Equal([5, 3, 4, 2], Ids(ProductListing.Apply(cards, ProductSort.PriceHigh)));
    }

    private static ProductCard Card(int id, decimal price) =>
        new(id, "P" + id, "p-" + id, new Money(price, Currency.TRY), null, null, 3);

    private static int[] Ids(IReadOnlyList<ProductCard> cards) => [.. cards.Select(c => c.Id)];
}
