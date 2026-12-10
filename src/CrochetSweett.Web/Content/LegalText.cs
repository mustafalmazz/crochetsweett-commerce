using Microsoft.AspNetCore.Html;

namespace CrochetSweett.Web.Content;

/// <summary>
/// Yasal metin düz metnini HTML'e çevirir. Biçim: boş satır blokları ayırır; "# " başlık (h2), "## " alt başlık (h3);
/// art arda "- " satırları madde listesi; diğer bloklar paragraf (tek satır sonları korunur). Her şey kodlanır.
/// </summary>
public static class LegalText
{
    public static IHtmlContent Render(string? body)
    {
        var html = new HtmlContentBuilder();
        html.AppendHtml("<div class=\"legal-text\">");

        var text = (body ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var queue = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                Flush(html, queue);
            }
            else
            {
                queue.Add(raw.TrimEnd());
            }
        }

        Flush(html, queue);
        html.AppendHtml("</div>");
        return html;
    }

    private static void Flush(HtmlContentBuilder html, List<string> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var first = lines[0];
        if (lines.Count == 1 && first.StartsWith("## ", StringComparison.Ordinal))
        {
            Element(html, "h3", first[3..].Trim());
        }
        else if (lines.Count == 1 && first.StartsWith("# ", StringComparison.Ordinal))
        {
            Element(html, "h2", first[2..].Trim());
        }
        else if (lines.All(l => l.StartsWith("- ", StringComparison.Ordinal)))
        {
            html.AppendHtml("<ul>");
            foreach (var line in lines)
            {
                Element(html, "li", line[2..].Trim());
            }

            html.AppendHtml("</ul>");
        }
        else
        {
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
        }

        lines.Clear();
    }

    private static void Element(HtmlContentBuilder html, string tag, string text)
    {
        html.AppendHtml("<" + tag + ">");
        html.Append(text);
        html.AppendHtml("</" + tag + ">");
    }
}
