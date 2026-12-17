using CrochetSweett.Web.Content;

namespace CrochetSweett.UnitTests.Web;

public sealed class FocusClassTests
{
    [Theory]
    [InlineData(50, 50, "has-focus fx-50 fy-50")]
    [InlineData(20, 80, "has-focus fx-20 fy-80")]
    [InlineData(37, 38, "has-focus fx-35 fy-40")]
    [InlineData(103, -4, "has-focus fx-100 fy-0")]
    [InlineData(0, 100, "has-focus fx-0 fy-100")]
    [InlineData(42, 43, "has-focus fx-40 fy-45")]
    public void Focus_values_are_rounded_to_steps_of_five(int x, int y, string expected)
    {
        Assert.Equal(expected, FocusClass.Of(x, y));
    }

    [Fact]
    public void Extreme_values_stay_inside_the_range()
    {
        Assert.Equal("has-focus fx-0 fy-100", FocusClass.Of(int.MinValue, int.MaxValue));
    }
}
