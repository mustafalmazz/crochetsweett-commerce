using System.Globalization;
using System.Text;

namespace CrochetSweett.Domain.Common;

/// <summary>URL parçası kuralları: küçük harf a-z, rakam ve tek tire; 1-80 karakter.</summary>
public static class Slug
{
    public const int MaxLength = 80;

    public static bool IsValid(string? slug)
    {
        if (string.IsNullOrEmpty(slug) || slug.Length > MaxLength || slug[0] == '-' || slug[^1] == '-')
        {
            return false;
        }

        var previousDash = false;
        foreach (var c in slug)
        {
            var isDash = c == '-';
            if (!(c is >= 'a' and <= 'z' || c is >= '0' and <= '9' || isDash) || (isDash && previousDash))
            {
                return false;
            }

            previousDash = isDash;
        }

        return true;
    }

    /// <summary>Metinden slug üretir. Türkçe harfler ASCII karşılıklarına çevrilir (ş→s, ı→i, İ→i, ğ→g...).</summary>
    public static string From(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var raw in text.Normalize(NormalizationForm.FormD))
        {
            var c = raw switch
            {
                'ı' or 'İ' or 'I' => 'i',
                'ş' or 'Ş' => 's',
                'ğ' or 'Ğ' => 'g',
                'ç' or 'Ç' => 'c',
                'ö' or 'Ö' => 'o',
                'ü' or 'Ü' => 'u',
                _ => char.ToLowerInvariant(raw),
            };

            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue; // ayrışmış aksanlar (é → e)
            }

            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                builder.Append(c);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        return slug.Length <= MaxLength ? slug : slug[..MaxLength].TrimEnd('-');
    }
}
