using CrochetSweett.Application.Shopping;

namespace CrochetSweett.UnitTests.Web;

public class PlaceListTests
{
    [Fact]
    public void Turkey_has_81_provinces_and_973_districts_without_repeats()
    {
        Assert.Equal(81, TurkishProvinces.All.Count);
        Assert.Equal(973, TurkishProvinces.All.Sum(p => p.Districts.Count));
        Assert.All(TurkishProvinces.All, p => Assert.Same(p, TurkishProvinces.Find(p.Name)));
        Assert.All(TurkishProvinces.All, p => Assert.All(p.Districts, d => Assert.Equal(d, p.FindDistrict(d))));
        Assert.All(TurkishProvinces.All.SelectMany(p => p.Districts), d => Assert.Equal(d.Trim(), d));
    }

    [Theory]
    [InlineData("istanbul", "KADIKOY", "İstanbul", "Kadıköy")]
    [InlineData("ISTANBUL", "kagithane", "İstanbul", "Kâğıthane")]
    [InlineData(" Iğdır ", "merkez", "Iğdır", "Merkez")]
    [InlineData("izmir", "Karşıyaka", "İzmir", "Karşıyaka")]
    public void Spelling_differences_find_the_listed_name(string city, string district, string expectedCity, string expectedDistrict)
    {
        var province = TurkishProvinces.Find(city);

        Assert.Equal(expectedCity, province?.Name);
        Assert.Equal(expectedDistrict, province?.FindDistrict(district));
    }

    [Theory]
    [InlineData("Berlin")]
    [InlineData("")]
    [InlineData(null)]
    public void Unknown_province_is_not_found(string? city) => Assert.Null(TurkishProvinces.Find(city));

    [Fact]
    public void A_district_of_another_province_is_not_found() =>
        Assert.Null(TurkishProvinces.Find("Ankara")!.FindDistrict("Kadıköy"));

    [Theory]
    [InlineData("US", "california", "CA")]
    [InlineData("us", "ny", "NY")]
    [InlineData("CA", "Québec", "QC")]
    [InlineData("US", "Ontario", null)]
    [InlineData("DE", "Bayern", null)]
    public void States_are_found_by_code_or_name(string country, string value, string? code) =>
        Assert.Equal(code, CountryStates.Find(country, value)?.Code);

    [Fact]
    public void State_codes_are_unique()
    {
        Assert.Equal(54, CountryStates.For("US").Select(s => s.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(13, CountryStates.For("CA").Select(s => s.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.Empty(CountryStates.For("TR"));
    }
}
