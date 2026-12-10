using CrochetSweett.Web.Shopping;
using Microsoft.Extensions.Primitives;

namespace CrochetSweett.UnitTests.Web;

public sealed class OptionSelectionTests
{
    [Fact]
    public void Reads_group_named_fields_and_v_values_and_skips_others()
    {
        var ids = OptionSelection.Parse(Form(
            ("g12", "40"),
            ("g7", "3"),
            ("v", "5"),
            ("productId", "99"),
            ("quantity", "2"),
            ("gx", "1"),
            ("__RequestVerificationToken", "abc")));

        Assert.NotNull(ids);
        Assert.Equal([3, 5, 40], ids.Order());
    }

    [Fact]
    public void Empty_value_means_no_choice()
    {
        var ids = OptionSelection.Parse(Form(("g1", ""), ("g2", "8")));

        Assert.Equal([8], ids);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    public void Non_numeric_value_invalidates_the_selection(string value)
    {
        Assert.Null(OptionSelection.Parse(Form(("g1", value))));
    }

    private static Dictionary<string, StringValues> Form(params (string Key, string Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => new StringValues(p.Value), StringComparer.Ordinal);
}
