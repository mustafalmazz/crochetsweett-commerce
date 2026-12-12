using System.Globalization;
using System.Net;
using System.Text;

namespace CrochetSweett.Web.Email;

/// <summary>
/// E-posta HTML'i: e-posta istemcileri harici CSS ve çoğu modern özelliği desteklemez; düzen tablo, stiller satır içi
/// (bu, sitenin CSP kuralının kapsamı dışında: e-posta tarayıcıda sitemizden açılmaz). En fazla 600 px, telefonda tam genişlik.
/// Aynı içerikten düz metin sürümü de üretilir.
/// </summary>
internal sealed class EmailLayout
{
    public const string Ink = "#1F2A44";
    public const string Berry = "#B8336A";
    public const string Paper = "#FBF7F2";
    public const string Linen = "#F1E9DE";
    public const string Line = "#E6DED3";
    public const string Muted = "#4F5566";
    public const string Body = "#2E3750";

    private const string FontStack = "'Figtree','Segoe UI',Helvetica,Arial,sans-serif";
    private const string DisplayStack = "'Bricolage Grotesque','Figtree','Segoe UI',Helvetica,Arial,sans-serif";

    private readonly StringBuilder _html = new();
    private readonly StringBuilder _text = new();

    public static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    /// <summary>Küçük üst başlık (ör. "Sipariş CS-2612-7KQ4M").</summary>
    public EmailLayout Eyebrow(string text)
    {
        _html.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:0 0 8px;font:600 12px/1.4 {FontStack};letter-spacing:.08em;text-transform:uppercase;color:{Berry}\">{E(text)}</p>");
        _text.AppendLine(text.ToUpper(CultureInfo.CurrentCulture));
        return this;
    }

    public EmailLayout Heading(string text)
    {
        _html.Append(CultureInfo.InvariantCulture, $"<h1 style=\"margin:0 0 16px;font:700 28px/1.2 {DisplayStack};color:{Ink}\">{E(text)}</h1>");
        _text.AppendLine(text).AppendLine();
        return this;
    }

    public EmailLayout Paragraph(string text)
    {
        _html.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:0 0 16px;font:400 16px/1.6 {FontStack};color:{Body}\">{Multiline(text)}</p>");
        _text.AppendLine(text).AppendLine();
        return this;
    }

    public EmailLayout Small(string text)
    {
        _html.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:0 0 12px;font:400 13px/1.6 {FontStack};color:{Muted}\">{Multiline(text)}</p>");
        _text.AppendLine(text).AppendLine();
        return this;
    }

    /// <summary>Küçük metin + bağlantılar (ör. sipariş onayında sözleşme metinleri).</summary>
    public EmailLayout Links(string intro, IEnumerable<(string Label, string Url)> links)
    {
        var list = links.ToList();
        var anchors = string.Join(" · ", list.Select(l => $"<a href=\"{E(l.Url)}\" style=\"color:{Berry}\">{E(l.Label)}</a>"));
        _html.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:0 0 12px;font:400 13px/1.6 {FontStack};color:{Muted}\">{E(intro)} {anchors}</p>");
        _text.AppendLine(intro);
        foreach (var (label, url) in list)
        {
            _text.Append("- ").Append(label).Append(": ").AppendLine(url);
        }

        _text.AppendLine();
        return this;
    }

    /// <summary>Açık zeminli alıntı kutusu (müşteri mesajı, satıcı açıklaması).</summary>
    public EmailLayout Quote(string text)
    {
        _html.Append(CultureInfo.InvariantCulture, $"<div style=\"margin:0 0 20px;padding:16px 18px;background:{Paper};border-left:3px solid {Berry};border-radius:4px;font:400 15px/1.6 {FontStack};color:{Body}\">{Multiline(text)}</div>");
        foreach (var line in text.Split('\n'))
        {
            _text.Append("> ").AppendLine(line.TrimEnd('\r'));
        }

        _text.AppendLine();
        return this;
    }

    /// <summary>Ana eylem düğmesi (bulletproof: tablo hücresi + bağlantı).</summary>
    public EmailLayout Button(string label, string url)
    {
        _html.Append(CultureInfo.InvariantCulture, $"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:8px 0 24px\"><tr><td style=\"border-radius:999px;background:{Berry}\"><a href=\"{E(url)}\" style=\"display:inline-block;padding:14px 28px;font:600 16px/1 {FontStack};color:#FFFFFF;text-decoration:none;border-radius:999px\">{E(label)}</a></td></tr></table>");
        _text.Append(label).Append(": ").AppendLine(url).AppendLine();
        return this;
    }

    /// <summary>Etiket–değer satırları (ör. kargo firması, takip no).</summary>
    public EmailLayout Facts(IEnumerable<(string Label, string? Value)> facts)
    {
        _html.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:0 0 20px;border-collapse:collapse\">");
        foreach (var (label, value) in facts.Where(f => !string.IsNullOrWhiteSpace(f.Value)))
        {
            _html.Append(CultureInfo.InvariantCulture, $"<tr><td style=\"padding:8px 12px 8px 0;border-bottom:1px solid {Line};font:400 14px/1.5 {FontStack};color:{Muted};vertical-align:top;width:38%\">{E(label)}</td><td style=\"padding:8px 0;border-bottom:1px solid {Line};font:600 14px/1.5 {FontStack};color:{Ink};vertical-align:top\">{Multiline(value!)}</td></tr>");
            _text.Append(label).Append(": ").AppendLine(value);
        }

        _html.Append("</table>");
        _text.AppendLine();
        return this;
    }

    /// <summary>Sipariş satırları + toplamlar.</summary>
    public EmailLayout Items(IEnumerable<(string Name, string? Details, string? ImageUrl, int Quantity, string Total)> items, IEnumerable<(string Label, string Value, bool Strong)> totals)
    {
        _html.Append(CultureInfo.InvariantCulture, $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:0 0 8px;border-collapse:collapse;border-top:1px solid {Line}\">");
        foreach (var item in items)
        {
            var image = item.ImageUrl is null
                ? $"<div style=\"width:64px;height:64px;border-radius:8px;background:{Linen}\"></div>"
                : $"<img src=\"{E(item.ImageUrl)}\" width=\"64\" height=\"64\" alt=\"\" style=\"display:block;width:64px;height:64px;border-radius:8px;object-fit:cover;background:{Linen}\">";
            var quantity = item.Quantity > 1 ? $" × {item.Quantity.ToString(CultureInfo.InvariantCulture)}" : string.Empty;
            var details = string.IsNullOrWhiteSpace(item.Details) ? string.Empty : $"<div style=\"font:400 13px/1.5 {FontStack};color:{Muted}\">{E(item.Details)}</div>";
            _html.Append(CultureInfo.InvariantCulture, $"<tr><td style=\"padding:14px 14px 14px 0;border-bottom:1px solid {Line};width:64px;vertical-align:top\">{image}</td><td style=\"padding:14px 0;border-bottom:1px solid {Line};vertical-align:top\"><div style=\"font:600 15px/1.4 {FontStack};color:{Ink}\">{E(item.Name)}{E(quantity)}</div>{details}</td><td style=\"padding:14px 0 14px 12px;border-bottom:1px solid {Line};vertical-align:top;text-align:right;white-space:nowrap;font:600 15px/1.4 {FontStack};color:{Ink}\">{E(item.Total)}</td></tr>");
            _text.Append("- ").Append(item.Name).Append(quantity);
            if (!string.IsNullOrWhiteSpace(item.Details))
            {
                _text.Append(" (").Append(item.Details).Append(')');
            }

            _text.Append("  ").AppendLine(item.Total);
        }

        _html.Append("</table>");
        _html.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:0 0 24px;border-collapse:collapse\">");
        foreach (var (label, value, strong) in totals)
        {
            var weight = strong ? "700 17px" : "400 14px";
            var color = strong ? Ink : Muted;
            _html.Append(CultureInfo.InvariantCulture, $"<tr><td style=\"padding:4px 0;font:{weight}/1.5 {FontStack};color:{color}\">{E(label)}</td><td style=\"padding:4px 0;text-align:right;font:{weight}/1.5 {FontStack};color:{color}\">{E(value)}</td></tr>");
            _text.Append(label).Append(": ").AppendLine(value);
        }

        _html.Append("</table>");
        _text.AppendLine();
        return this;
    }

    public EmailLayout Divider()
    {
        _html.Append(CultureInfo.InvariantCulture, $"<div style=\"height:1px;background:{Line};margin:8px 0 24px\"></div>");
        _text.AppendLine("—").AppendLine();
        return this;
    }

    /// <summary>Tam belge. preheader: gelen kutusunda konunun yanında görünen önizleme metni.</summary>
    public (string Html, string Text) Build(string brand, string preheader, string footer, string homeUrl, string lang)
    {
        var html = new StringBuilder();
        html.Append(CultureInfo.InvariantCulture, $"<!DOCTYPE html><html lang=\"{E(lang)}\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><meta name=\"color-scheme\" content=\"light\"><title>{E(brand)}</title></head>");
        html.Append(CultureInfo.InvariantCulture, $"<body style=\"margin:0;padding:0;background:{Linen}\">");
        html.Append(CultureInfo.InvariantCulture, $"<div style=\"display:none;max-height:0;overflow:hidden;opacity:0\">{E(preheader)}</div>");
        html.Append(CultureInfo.InvariantCulture, $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"background:{Linen}\"><tr><td align=\"center\" style=\"padding:32px 12px\">");
        html.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"max-width:600px\">");
        html.Append(CultureInfo.InvariantCulture, $"<tr><td style=\"padding:0 8px 20px;text-align:center\"><a href=\"{E(homeUrl)}\" style=\"font:700 24px/1 {DisplayStack};color:{Ink};text-decoration:none;letter-spacing:-.01em\">Crochet<span style=\"color:{Berry}\">Sweett</span></a></td></tr>");
        html.Append(CultureInfo.InvariantCulture, $"<tr><td style=\"background:#FFFFFF;border-radius:16px;padding:36px 32px;border:1px solid {Line}\">");
        html.Append(_html);
        html.Append("</td></tr>");
        html.Append(CultureInfo.InvariantCulture, $"<tr><td style=\"padding:20px 16px 0;text-align:center;font:400 12px/1.6 {FontStack};color:{Muted}\">{Multiline(footer)}<br><a href=\"{E(homeUrl)}\" style=\"color:{Muted}\">{E(homeUrl.Replace("https://", string.Empty, StringComparison.Ordinal))}</a></td></tr>");
        html.Append("</table></td></tr></table></body></html>");

        var text = new StringBuilder().Append(brand).AppendLine().AppendLine().Append(_text).AppendLine("—").AppendLine(footer).AppendLine(homeUrl);
        return (html.ToString(), text.ToString());
    }

    private static string Multiline(string text) => E(text).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "<br>", StringComparison.Ordinal);
}
