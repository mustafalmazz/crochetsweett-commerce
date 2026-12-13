using System.Globalization;
using CrochetSweett.Web.Catalog;

namespace CrochetSweett.UnitTests.Web;

public sealed class ShipByTests
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    [Fact]
    public void Utc_evening_already_counts_as_the_next_day_in_turkey()
    {
        // 13 Aralık 2026 21:30 UTC = 14 Aralık 00:30 Türkiye (pazartesi); +4 gün = 18 Aralık cuma.
        var date = ShipBy.On(Utc(2026, 12, 13, 21, 30), 4);

        Assert.Equal(new DateOnly(2026, 12, 18), date);
    }

    [Fact]
    public void Utc_afternoon_stays_on_the_same_day_in_turkey()
    {
        // 13 Aralık 20:59 UTC = 23:59 Türkiye; aynı gün (pazar), +4 = 17 Aralık perşembe.
        var date = ShipBy.On(Utc(2026, 12, 13, 20, 59), 4);

        Assert.Equal(new DateOnly(2026, 12, 17), date);
    }

    [Fact]
    public void Offset_of_the_input_does_not_change_the_result()
    {
        var utc = Utc(2026, 12, 14, 12);
        var elsewhere = utc.ToOffset(TimeSpan.FromHours(-8));

        Assert.Equal(ShipBy.On(utc, 3), ShipBy.On(elsewhere, 3));
    }

    [Fact]
    public void Promise_falling_on_a_sunday_moves_to_monday()
    {
        // 14 Aralık 2026 pazartesi + 6 gün = 20 Aralık pazar -> 21 Aralık pazartesi.
        var date = ShipBy.On(Utc(2026, 12, 14, 9), 6);

        Assert.Equal(new DateOnly(2026, 12, 21), date);
        Assert.Equal(DayOfWeek.Monday, date.DayOfWeek);
    }

    [Fact]
    public void Saturday_is_kept()
    {
        var date = ShipBy.On(Utc(2026, 12, 14, 9), 5);

        Assert.Equal(DayOfWeek.Saturday, date.DayOfWeek);
        Assert.Equal(new DateOnly(2026, 12, 19), date);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(1)]
    public void Days_below_one_count_as_one(int days)
    {
        var date = ShipBy.On(Utc(2026, 12, 14, 9), days);

        Assert.Equal(new DateOnly(2026, 12, 15), date);
    }

    [Fact]
    public void Zero_days_ending_on_a_sunday_still_moves_to_monday()
    {
        // 12 Aralık 2026 cumartesi + 1 = pazar -> pazartesi 14 Aralık.
        var date = ShipBy.On(Utc(2026, 12, 12, 9), 0);

        Assert.Equal(new DateOnly(2026, 12, 14), date);
    }

    [Fact]
    public void Turkish_text_is_day_month_weekday()
    {
        var text = ShipBy.Text(new DateOnly(2026, 12, 18), Tr);

        Assert.Equal("18 Aralık Cuma", text);
    }

    [Fact]
    public void English_text_is_weekday_month_day()
    {
        var text = ShipBy.Text(new DateOnly(2026, 12, 18), En);

        Assert.Equal("Friday, December 18", text);
    }

    [Fact]
    public void Text_does_not_depend_on_the_current_thread_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("18 Aralık Cuma", ShipBy.Text(new DateOnly(2026, 12, 18), Tr));
            Assert.Equal("Friday, December 18", ShipBy.Text(new DateOnly(2026, 12, 18), En));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Combined_overload_gives_the_same_text()
    {
        var from = Utc(2026, 12, 13, 21, 30);

        Assert.Equal("18 Aralık Cuma", ShipBy.Text(from, 4, Tr));
        Assert.Equal("Friday, December 18", ShipBy.Text(from, 4, En));
    }

    [Fact]
    public void Year_end_rolls_into_the_next_year()
    {
        // 30 Aralık 2026 12:00 UTC + 3 gün = 2 Ocak 2027 cumartesi.
        var from = Utc(2026, 12, 30, 12);

        Assert.Equal(new DateOnly(2027, 1, 2), ShipBy.On(from, 3));
        Assert.Equal("2 Ocak Cumartesi", ShipBy.Text(from, 3, Tr));
        Assert.Equal("Saturday, January 2", ShipBy.Text(from, 3, En));
    }

    [Fact]
    public void New_year_eve_evening_utc_is_already_new_year_in_turkey()
    {
        // 31 Aralık 21:30 UTC = 1 Ocak 00:30 Türkiye (cuma); +1 gün = 2 Ocak cumartesi.
        var date = ShipBy.On(Utc(2026, 12, 31, 21, 30), 1);

        Assert.Equal(new DateOnly(2027, 1, 2), date);
    }

    [Fact]
    public void Null_culture_is_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => ShipBy.Text(new DateOnly(2026, 12, 18), null!));
    }
}
