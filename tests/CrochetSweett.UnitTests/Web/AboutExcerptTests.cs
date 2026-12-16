using CrochetSweett.Web.Content;

namespace CrochetSweett.UnitTests.Web;

public sealed class AboutExcerptTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n \r\n  ")]
    [InlineData("# Sadece başlık")]
    [InlineData("# Başlık\n\n## Alt başlık")]
    [InlineData("- madde bir\n- madde iki")]
    [InlineData("# Başlık\n- madde\n\n- başka madde")]
    public void Text_without_a_paragraph_gives_null(string? body)
    {
        var excerpt = AboutExcerpt.From(body);

        Assert.Null(excerpt);
    }

    [Fact]
    public void Heading_and_bullet_lines_before_the_paragraph_are_skipped()
    {
        var excerpt = AboutExcerpt.From("# Hikâyemiz\n\n- bir\n- iki\n\nİlk paragraf burada.\n\nİkinci paragraf.");

        Assert.Equal("İlk paragraf burada.", excerpt);
    }

    [Fact]
    public void Multi_line_first_paragraph_is_joined_with_single_spaces()
    {
        var excerpt = AboutExcerpt.From("Birinci satır\n   ikinci satır   \nüçüncü satır\n\nSonraki paragraf");

        Assert.Equal("Birinci satır ikinci satır üçüncü satır", excerpt);
    }

    [Fact]
    public void Windows_line_endings_are_handled()
    {
        var excerpt = AboutExcerpt.From("# Başlık\r\n\r\nBirinci satır\r\nikinci satır\r\n\r\nSonraki paragraf\r\n");

        Assert.Equal("Birinci satır ikinci satır", excerpt);
    }

    [Fact]
    public void A_heading_or_bullet_after_the_paragraph_started_ends_it()
    {
        Assert.Equal("Metin", AboutExcerpt.From("Metin\n# Başlık\ndevam"));
        Assert.Equal("Metin", AboutExcerpt.From("Metin\n- madde\ndevam"));
    }

    [Fact]
    public void A_hyphen_without_a_space_is_ordinary_text()
    {
        var excerpt = AboutExcerpt.From("-5 derece soğukta bile örüyoruz.");

        Assert.Equal("-5 derece soğukta bile örüyoruz.", excerpt);
    }

    [Fact]
    public void Text_of_exactly_the_maximum_length_is_kept_whole()
    {
        var text = new string('a', AboutExcerpt.MaxLength);

        var excerpt = AboutExcerpt.From(text);

        Assert.Equal(text, excerpt);
    }

    [Fact]
    public void Long_text_is_cut_at_a_word_boundary_with_an_ellipsis_within_the_limit()
    {
        var text = string.Join(' ', Enumerable.Repeat("kelime", 100));

        var excerpt = AboutExcerpt.From(text);

        Assert.NotNull(excerpt);
        Assert.EndsWith("…", excerpt, StringComparison.Ordinal);
        Assert.True(excerpt.Length <= AboutExcerpt.MaxLength, $"Uzunluk {excerpt.Length}");
        var body = excerpt[..^1];
        Assert.All(body.Split(' '), word => Assert.Equal("kelime", word));
    }

    [Fact]
    public void A_very_long_word_without_spaces_still_stays_within_the_limit()
    {
        var excerpt = AboutExcerpt.From(new string('x', 1000));

        Assert.NotNull(excerpt);
        Assert.EndsWith("…", excerpt, StringComparison.Ordinal);
        Assert.True(excerpt.Length <= AboutExcerpt.MaxLength, $"Uzunluk {excerpt.Length}");
    }

    [Theory]
    [InlineData(",")]
    [InlineData(";")]
    public void A_trailing_comma_or_semicolon_does_not_stay_before_the_ellipsis(string punctuation)
    {
        var text = new string('a', 270) + punctuation + " " + new string('b', 50);

        var excerpt = AboutExcerpt.From(text);

        Assert.Equal(new string('a', 270) + "…", excerpt);
    }
}
