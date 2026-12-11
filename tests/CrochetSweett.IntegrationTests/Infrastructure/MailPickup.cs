using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Pickup klasörüne yazılmış bir .eml dosyasının çözülmüş hâli.</summary>
internal sealed record SentMail(string To, string? ReplyTo, string From, string Subject, string Text, string Html);

/// <summary>Pickup klasöründeki .eml dosyalarını okur (başlıklar, multipart, base64/quoted-printable çözümü).</summary>
internal static partial class MailPickup
{
    public static IReadOnlyList<SentMail> Read(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return [.. Directory.GetFiles(directory, "*.eml").Select(file => Parse(File.ReadAllBytes(file)))];
    }

    /// <summary>İlk <paramref name="count"/> kadar ileti görünene dek bekler (gönderim istek sonrasında yapılır).</summary>
    public static async Task<IReadOnlyList<SentMail>> WaitForAsync(string directory, Func<SentMail, bool> match, int count = 1, int timeoutSeconds = 20)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (true)
        {
            var found = Read(directory).Where(match).ToList();
            if (found.Count >= count || DateTime.UtcNow > deadline)
            {
                return found;
            }

            await Task.Delay(100);
        }
    }

    internal static SentMail Parse(byte[] raw)
    {
        var (headers, body) = Split(Encoding.UTF8.GetString(raw));
        string? text = null;
        string? html = null;
        Collect(headers, body, ref text, ref html);
        return new SentMail(
            DecodeWords(headers.GetValueOrDefault("to") ?? string.Empty),
            headers.TryGetValue("reply-to", out var replyTo) ? replyTo : null,
            DecodeWords(headers.GetValueOrDefault("from") ?? string.Empty),
            DecodeWords(headers.GetValueOrDefault("subject") ?? string.Empty),
            text ?? string.Empty,
            html ?? string.Empty);
    }

    private static void Collect(Dictionary<string, string> headers, string body, ref string? text, ref string? html)
    {
        var type = headers.GetValueOrDefault("content-type") ?? "text/plain";
        if (type.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
        {
            var boundary = BoundaryRegex().Match(type).Groups["b"].Value;
            foreach (var part in body.Split("--" + boundary, StringSplitOptions.None).Skip(1))
            {
                if (part.StartsWith("--", StringComparison.Ordinal))
                {
                    break;
                }

                var (partHeaders, partBody) = Split(part.TrimStart('\r', '\n'));
                Collect(partHeaders, partBody, ref text, ref html);
            }

            return;
        }

        var decoded = DecodeBody(headers.GetValueOrDefault("content-transfer-encoding"), body);
        if (type.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
        {
            html ??= decoded;
        }
        else
        {
            text ??= decoded;
        }
    }

    private static (Dictionary<string, string> Headers, string Body) Split(string content)
    {
        var normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal);
        var end = normalized.IndexOf("\n\n", StringComparison.Ordinal);
        var head = end < 0 ? normalized : normalized[..end];
        var body = end < 0 ? string.Empty : normalized[(end + 2)..];

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? current = null;
        foreach (var line in head.Split('\n'))
        {
            if (line.Length > 0 && (line[0] == ' ' || line[0] == '\t') && current is not null)
            {
                headers[current] += " " + line.Trim();
                continue;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                continue;
            }

            current = line[..colon].Trim();
            headers[current] = line[(colon + 1)..].Trim();
        }

        return (headers, body);
    }

    private static string DecodeBody(string? encoding, string body)
    {
        var content = body.TrimEnd('\n', ' ');
        return (encoding ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "base64" => Encoding.UTF8.GetString(Convert.FromBase64String(content.Replace("\n", string.Empty, StringComparison.Ordinal))),
            "quoted-printable" => Encoding.UTF8.GetString(DecodeQuotedPrintable(content)),
            _ => content,
        };
    }

    private static byte[] DecodeQuotedPrintable(string content)
    {
        var bytes = new List<byte>(content.Length);
        var source = Encoding.UTF8.GetBytes(content.Replace("=\n", string.Empty, StringComparison.Ordinal));
        for (var i = 0; i < source.Length; i++)
        {
            if (source[i] == (byte)'=' && i + 2 < source.Length && Uri.IsHexDigit((char)source[i + 1]) && Uri.IsHexDigit((char)source[i + 2]))
            {
                bytes.Add(Convert.ToByte(Encoding.ASCII.GetString(source, i + 1, 2), 16));
                i += 2;
            }
            else
            {
                bytes.Add(source[i]);
            }
        }

        return [.. bytes];
    }

    private static string DecodeWords(string value)
    {
        var joined = WordGapRegex().Replace(value, "?==?");
        return EncodedWordRegex().Replace(joined, match =>
        {
            var charset = Encoding.GetEncoding(match.Groups["cs"].Value);
            var data = match.Groups["d"].Value;
            if (string.Equals(match.Groups["e"].Value, "B", StringComparison.OrdinalIgnoreCase))
            {
                return charset.GetString(Convert.FromBase64String(data));
            }

            return charset.GetString(DecodeQuotedPrintable(data.Replace('_', ' ')));
        });
    }

    [GeneratedRegex("boundary=\"?(?<b>[^\";\\s]+)\"?", RegexOptions.IgnoreCase)]
    private static partial Regex BoundaryRegex();

    [GeneratedRegex(@"\?=\s+=\?")]
    private static partial Regex WordGapRegex();

    [GeneratedRegex(@"=\?(?<cs>[^?]+)\?(?<e>[BbQq])\?(?<d>[^?]*)\?=")]
    private static partial Regex EncodedWordRegex();

    /// <summary>Düz metinde yaygın HTML varlıklarını açar (Html gövdesinde ararken kolaylık).</summary>
    public static string Plain(string html) => WebUtility.HtmlDecode(html);
}
