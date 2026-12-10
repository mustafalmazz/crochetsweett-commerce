using Microsoft.AspNetCore.Html;

namespace CrochetSweett.Web.Content;

/// <summary>
/// Yasal metin düz metnini HTML'e çevirir. Satır satır okunur: "# " ile başlayan satır başlık (h2), "## " alt başlık (h3);
/// "- " ile başlayan satırlar madde listesi; diğer satırlar paragraf (paragraf içindeki tek satır sonları korunur).
/// Boş satır paragrafı ve listeyi bitirir. Başlık ve maddelerin öncesinde boş satır gerekmez (avukattan gelen metinler
/// genelde böyle yapıştırılır). Her şey HTML olarak kodlanır.
/// </summary>
public static class LegalText
{
    public static IHtmlContent Render(string? body)
    {
        var html = new HtmlContentBuilder();
        html.AppendHtml("<div class=\"legal-text\">");

        var paragraph = new List<string>();
        var list = new List<string>();
        var text = (body ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                FlushParagraph(html, paragraph);
                FlushList(html, list);
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("# ", StringComparison.Ordinal))
            {
                FlushParagraph(html, paragraph);
                FlushList(html, list);
                var sub = line.StartsWith("## ", StringComparison.Ordinal);
                Element(html, sub ? "h3" : "h2", line[(sub ? 3 : 2)..].Trim());
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                FlushParagraph(html, paragraph);
                list.Add(line[2..].Trim());
            }
            else
            {
                FlushList(html, list);
                paragraph.Add(line);
            }
        }

        FlushParagraph(html, paragraph);
        FlushList(html, list);
        html.AppendHtml("</div>");
        return html;
    }

    private static void FlushParagraph(HtmlContentBuilder html, List<string> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        html.AppendHtml("<p>");
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                html.AppendHtml("<br />");
            }

            html.Append(lines[i]);
        }

        html.AppendHtml("</p>");
        lines.Clear();
    }

    private static void FlushList(HtmlContentBuilder html, List<string> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        html.AppendHtml("<ul>");
        foreach (var item in items)
        {
            Element(html, "li", item);
        }

        html.AppendHtml("</ul>");
        items.Clear();
    }

    private static void Element(HtmlContentBuilder html, string tag, string text)
    {
        html.AppendHtml("<" + tag + ">");
        html.Append(text);
        html.AppendHtml("</" + tag + ">");
    }
}
