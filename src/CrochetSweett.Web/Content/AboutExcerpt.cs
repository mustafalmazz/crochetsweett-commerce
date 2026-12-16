namespace CrochetSweett.Web.Content;

/// <summary>
/// Ana sayfadaki "Hikâyemiz" bölümü için Hakkımızda metninin ilk paragrafı (başlık ve madde satırları atlanır).
/// Uzunsa kelime sınırında kesilip "…" eklenir; satıcının ayrıca kısa metin yazması gerekmez.
/// </summary>
public static class AboutExcerpt
{
    public const int MaxLength = 280;

    public static string? From(string? body)
    {
        var text = (body ?? string.Empty).ReplaceLineEndings("\n");
        var lines = new List<string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                if (lines.Count > 0)
                {
                    break;
                }

                continue;
            }

            if (line.StartsWith('#') || line.StartsWith("- ", StringComparison.Ordinal))
            {
                if (lines.Count > 0)
                {
                    break;
                }

                continue;
            }

            lines.Add(line);
        }

        if (lines.Count == 0)
        {
            return null;
        }

        var paragraph = string.Join(' ', lines);
        if (paragraph.Length <= MaxLength)
        {
            return paragraph;
        }

        var cut = paragraph.LastIndexOf(' ', MaxLength - 1);
        return paragraph[..(cut > MaxLength / 2 ? cut : MaxLength - 1)].TrimEnd(',', ';', ':', '-', '–', ' ') + "…";
    }
}
