using System.Globalization;
using CrochetSweett.Web.Email;

namespace CrochetSweett.UnitTests.Web;

public sealed class EmailLayoutTests
{
    private static (string Html, string Text) Build(EmailLayout layout) =>
        layout.Build("CrochetSweett", "Önizleme", "Alt bilgi", "https://shop.example", "en");

    [Fact]
    public void Customer_text_is_html_encoded_in_every_block()
    {
        var layout = new EmailLayout()
            .Eyebrow("<script>alert(1)</script>")
            .Heading("Tom & Jerry <b>")
            .Paragraph("a < b && c > d")
            .Small("<img src=x onerror=alert(2)>")
            .Quote("\"quoted\" <i>text</i>")
            .Facts([("<label>", "<value> & more")])
            .Items([("<Bag>", "<opt>", null, 2, "$10")], [("Total", "$20", true)]);

        var (html, _) = Build(layout);

        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img src=x", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<i>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<Bag>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<label>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html, StringComparison.Ordinal);
        Assert.Contains("Tom &amp; Jerry &lt;b&gt;", html, StringComparison.Ordinal);
        Assert.Contains("a &lt; b &amp;&amp; c &gt; d", html, StringComparison.Ordinal);
        Assert.Contains("&lt;Bag&gt;", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Button_url_is_encoded_so_it_cannot_break_out_of_the_attribute()
    {
        var layout = new EmailLayout().Button("Aç", "https://shop.example/o?a=1&b=\"><script>x</script>");

        var (html, text) = Build(layout);

        Assert.DoesNotContain("<script>x", html, StringComparison.Ordinal);
        Assert.Contains("a=1&amp;b=&quot;&gt;&lt;script&gt;", html, StringComparison.Ordinal);
        Assert.Contains("https://shop.example/o?a=1&b=\"><script>x</script>", text, StringComparison.Ordinal); // düz metinde kodlama yok
    }

    [Fact]
    public void Brand_preheader_and_footer_are_encoded_in_the_document_shell()
    {
        var (html, _) = new EmailLayout().Build("A&B", "<pre>", "<foot>", "https://shop.example/en", "en");

        Assert.Contains("<title>A&amp;B</title>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;pre&gt;", html, StringComparison.Ordinal);
        Assert.Contains("&lt;foot&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<pre>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Newlines_become_line_breaks_in_html_and_stay_in_text()
    {
        var layout = new EmailLayout().Paragraph("satır bir\nsatır iki").Facts([("Adres", "Cadde 1\nBerlin")]);

        var (html, text) = Build(layout);

        Assert.Contains("satır bir<br>satır iki", html, StringComparison.Ordinal);
        Assert.Contains("Cadde 1<br>Berlin", html, StringComparison.Ordinal);
        Assert.Contains("satır bir\nsatır iki", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<br>", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Plain_text_version_carries_the_same_content()
    {
        var layout = new EmailLayout()
            .Eyebrow("Sipariş CS-1")
            .Heading("Teşekkürler Ada")
            .Paragraph("Siparişiniz alındı.")
            .Quote("not satırı")
            .Facts([("Firma", "PTT"), ("Boş", null), ("Takip", "RR1")])
            .Items([("Çanta", "Renk: Mavi", null, 2, "$20")], [("Ara toplam", "$20", false), ("Toplam", "$50", true)])
            .Button("Siparişi gör", "https://shop.example/en/orders/CS-1?key=abc");

        var (_, text) = Build(layout);

        Assert.StartsWith("CrochetSweett", text, StringComparison.Ordinal);
        Assert.Contains("Teşekkürler Ada", text, StringComparison.Ordinal);
        Assert.Contains("Siparişiniz alındı.", text, StringComparison.Ordinal);
        Assert.Contains("> not satırı", text, StringComparison.Ordinal);
        Assert.Contains("Firma: PTT", text, StringComparison.Ordinal);
        Assert.Contains("Takip: RR1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Boş:", text, StringComparison.Ordinal);
        Assert.Contains("- Çanta × 2 (Renk: Mavi)  $20", text, StringComparison.Ordinal);
        Assert.Contains("Toplam: $50", text, StringComparison.Ordinal);
        Assert.Contains("Siparişi gör: https://shop.example/en/orders/CS-1?key=abc", text, StringComparison.Ordinal);
        Assert.Contains("Alt bilgi", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Html_document_declares_language_and_is_limited_to_600_pixels()
    {
        var (html, _) = Build(new EmailLayout().Paragraph("x"));

        Assert.StartsWith("<!DOCTYPE html><html lang=\"en\">", html, StringComparison.Ordinal);
        Assert.Contains("max-width:600px", html, StringComparison.Ordinal);
        Assert.Contains("href=\"https://shop.example\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Turkish_eyebrow_plain_text_keeps_the_dotted_capital_i()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

            var (_, text) = Build(new EmailLayout().Eyebrow("Özel sipariş"));

            Assert.Contains("ÖZEL SİPARİŞ", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ÖZEL SIPARIŞ", text, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void English_eyebrow_plain_text_uses_the_plain_capital_i()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

            var (_, text) = Build(new EmailLayout().Eyebrow("Custom order"));

            Assert.Contains("CUSTOM ORDER", text, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
