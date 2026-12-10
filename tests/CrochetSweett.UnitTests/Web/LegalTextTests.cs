using System.Text.Encodings.Web;
using CrochetSweett.Web.Content;

namespace CrochetSweett.UnitTests.Web;

public sealed class LegalTextTests
{
    private static string Html(string? body)
    {
        using var writer = new StringWriter();
        LegalText.Render(body).WriteTo(writer, HtmlEncoder.Default);
        return writer.ToString();
    }

    [Fact]
    public void Renders_headings_and_subheadings()
    {
        var html = Html("# Main heading\n\n## Sub heading");

        Assert.Contains("<h2>Main heading</h2>", html, StringComparison.Ordinal);
        Assert.Contains("<h3>Sub heading</h3>", html, StringComparison.Ordinal);
        Assert.StartsWith("<div class=\"legal-text\">", html, StringComparison.Ordinal);
        Assert.EndsWith("</div>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Consecutive_dash_lines_form_one_list()
    {
        var html = Html("- one\n- two\n- three");

        Assert.Equal("<div class=\"legal-text\"><ul><li>one</li><li>two</li><li>three</li></ul></div>", html);
    }

    [Fact]
    public void Paragraph_keeps_single_line_breaks_and_blank_line_splits_paragraphs()
    {
        var html = Html("line one\nline two\n\nsecond paragraph");

        Assert.Equal("<div class=\"legal-text\"><p>line one<br />line two</p><p>second paragraph</p></div>", html);
    }

    [Fact]
    public void Html_in_the_text_is_encoded()
    {
        var html = Html("# <script>alert(1)</script>\n\n- <b>x</b>\n\n<img src=x onerror=alert(1)>");

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<b>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n\n \n")]
    public void Empty_input_renders_only_the_container(string? body)
    {
        Assert.Equal("<div class=\"legal-text\"></div>", Html(body));
    }

    [Fact]
    public void Crlf_line_endings_behave_like_lf()
    {
        var crlf = Html("# Title\r\n\r\n- a\r\n- b\r\n\r\nfirst\r\nsecond");
        var lf = Html("# Title\n\n- a\n- b\n\nfirst\nsecond");

        Assert.Equal(lf, crlf);
        Assert.Contains("<ul><li>a</li><li>b</li></ul>", crlf, StringComparison.Ordinal);
        Assert.Contains("<p>first<br />second</p>", crlf, StringComparison.Ordinal);
    }

    [Fact]
    public void Dash_without_space_stays_a_paragraph()
    {
        var html = Html("-not a list");

        Assert.DoesNotContain("<ul>", html, StringComparison.Ordinal);
        Assert.Contains("<p>-not a list</p>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Headings_and_items_are_recognised_without_blank_lines()
    {
        // Avukattan gelen metinler genelde başlıktan sonra boş satır bırakmadan yapıştırılır.
        var html = Html("# 1. Taraflar\nSeller: CrochetSweett\nBuyer: customer\n## Teslimat\nThese:\n- kargo\n- ambalaj\nSon not");

        Assert.Equal(
            "<div class=\"legal-text\"><h2>1. Taraflar</h2><p>Seller: CrochetSweett<br />Buyer: customer</p><h3>Teslimat</h3>"
            + "<p>These:</p><ul><li>kargo</li><li>ambalaj</li></ul><p>Son not</p></div>",
            html);
    }
}
