using System.Globalization;
using System.Text;

namespace CrochetSweett.Application.Catalog;

/// <summary>
/// Vitrin araması için metin sadeleştirme: küçük harf, Türkçe harfler ve aksanlar sade Latin harfe ("Çanta" → "canta",
/// "ışık" → "isik"); böylece Türkçe klavyesi olmayan ziyaretçi de bulur.
/// </summary>
public static class SearchText
{
    public const int MaxQueryLength = 80;

    private const int MaxTokens = 6;

    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            switch (c)
            {
                case 'ı':
                case 'İ':
                case 'I':
                    builder.Append('i');
                    continue;
            }

            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue; // ç → c + ̧ : işaret atılır
            }

            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return builder.ToString();
    }

    /// <summary>Sorgudaki kelimeler (sadeleştirilmiş, tekrarsız, en fazla 6). Boş ya da anlamsız sorguda boş liste.</summary>
    public static IReadOnlyList<string> Tokens(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var text = query.Length > MaxQueryLength ? query[..MaxQueryLength] : query;
        return [.. Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).Take(MaxTokens)];
    }

    /// <summary>
    /// Ürün puanı: her kelime adda bir kelimenin başında geçerse 3, adın içinde 2, kategoride 1. Bir kelime hiçbir yerde
    /// yoksa 0 (eşleşmez).
    /// </summary>
    public static int Score(IReadOnlyList<string> tokens, string foldedName, string foldedCategory)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(foldedName);
        ArgumentNullException.ThrowIfNull(foldedCategory);

        var total = 0;
        foreach (var token in tokens)
        {
            if ((" " + foldedName).Contains(" " + token, StringComparison.Ordinal))
            {
                total += 3;
            }
            else if (foldedName.Contains(token, StringComparison.Ordinal))
            {
                total += 2;
            }
            else if (foldedCategory.Contains(token, StringComparison.Ordinal))
            {
                total += 1;
            }
            else
            {
                return 0;
            }
        }

        return total;
    }
}
