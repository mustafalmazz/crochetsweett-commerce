using System.Globalization;
using CrochetSweett.Application.Catalog;

namespace CrochetSweett.UnitTests.Search;

public sealed class SearchTextTests
{
    [Theory]
    [InlineData("Çanta", "canta")]
    [InlineData("IŞIK", "isik")]
    [InlineData("ışık", "isik")]
    [InlineData("İğne", "igne")]
    [InlineData("ÖĞRENCİ ÜRÜN", "ogrenci urun")]
    [InlineData("Café Crème", "cafe creme")]
    [InlineData("granny42", "granny42")]
    public void Fold_lowercases_and_strips_turkish_letters_and_accents(string input, string expected)
    {
        Assert.Equal(expected, SearchText.Fold(input));
    }

    [Theory]
    [InlineData("canta,sepet!", "canta sepet ")]
    [InlineData("a-b_c", "a b c")]
    [InlineData("  x  ", "  x  ")]
    public void Fold_turns_punctuation_into_spaces(string input, string expected)
    {
        Assert.Equal(expected, SearchText.Fold(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Fold_returns_empty_for_null_or_empty(string? input)
    {
        Assert.Equal(string.Empty, SearchText.Fold(input));
    }

    [Fact]
    public void Fold_is_culture_independent()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal("item list", SearchText.Fold("ITEM LIST"));
            Assert.Equal("isik", SearchText.Fold("IŞIK"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!! ---")]
    public void Tokens_is_empty_for_blank_or_meaningless_queries(string? query)
    {
        Assert.Empty(SearchText.Tokens(query));
    }

    [Fact]
    public void Tokens_splits_into_folded_words()
    {
        Assert.Equal(["mavi", "canta"], SearchText.Tokens("  Mavi   ÇANTA "));
    }

    [Fact]
    public void Tokens_removes_duplicates_including_ones_that_fold_to_the_same_word()
    {
        Assert.Equal(["canta"], SearchText.Tokens("Çanta canta CANTA, canta"));
    }

    [Fact]
    public void Tokens_keeps_at_most_six_words()
    {
        var tokens = SearchText.Tokens("a1 b2 c3 d4 e5 f6 g7 h8");

        Assert.Equal(["a1", "b2", "c3", "d4", "e5", "f6"], tokens);
    }

    [Fact]
    public void Tokens_truncates_queries_longer_than_the_limit()
    {
        var query = new string('a', 70) + " " + new string('b', 20); // 91 karakter; 80. karakterden sonrası atılır

        var tokens = SearchText.Tokens(query);

        Assert.Equal(2, tokens.Count);
        Assert.Equal(new string('a', 70), tokens[0]);
        Assert.Equal(new string('b', SearchText.MaxQueryLength - 71), tokens[1]);
    }

    [Theory]
    [InlineData("kucuk canta", "", 3)] // kelime başı
    [InlineData("supercanta", "", 2)] // kelimenin içinde
    [InlineData("bere", "canta aksesuar", 1)] // sadece kategoride
    [InlineData("bere", "", 0)] // hiçbir yerde yok
    public void Score_weighs_word_start_inside_and_category(string name, string category, int expected)
    {
        Assert.Equal(expected, SearchText.Score(["canta"], name, category));
    }

    [Fact]
    public void Score_prefers_the_name_over_the_category()
    {
        // Kelime hem adda hem kategoride varsa ad puanı geçerli.
        Assert.Equal(3, SearchText.Score(["canta"], "mavi canta", "canta"));
    }

    [Fact]
    public void Score_adds_up_for_several_words()
    {
        Assert.Equal(6, SearchText.Score(["mavi", "canta"], "mavi canta", string.Empty));
        Assert.Equal(5, SearchText.Score(["mavi", "canta"], "mavi supercanta", string.Empty));
        Assert.Equal(4, SearchText.Score(["mavi", "canta"], "mavi bere", "canta"));
    }

    [Fact]
    public void Score_is_zero_when_any_word_is_missing()
    {
        Assert.Equal(0, SearchText.Score(["mavi", "sal"], "mavi canta", "aksesuar"));
    }

    [Fact]
    public void Score_is_zero_without_words()
    {
        Assert.Equal(0, SearchText.Score([], "mavi canta", "canta"));
    }

    [Fact]
    public void Score_rejects_null_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => SearchText.Score(null!, "a", "b"));
        Assert.Throws<ArgumentNullException>(() => SearchText.Score(["a"], null!, "b"));
        Assert.Throws<ArgumentNullException>(() => SearchText.Score(["a"], "a", null!));
    }
}
