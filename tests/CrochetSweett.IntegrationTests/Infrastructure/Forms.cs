using System.Text.RegularExpressions;

namespace CrochetSweett.IntegrationTests.Infrastructure;

internal static partial class Forms
{
    /// <summary>Sayfadaki ilk antiforgery token'ını döndürür.</summary>
    public static async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string url)
    {
        var html = await client.GetStringAsync(url);
        var match = TokenRegex().Match(html);
        Assert.True(match.Success, $"{url} sayfasında antiforgery token bulunamadı.");
        return match.Groups["token"].Value;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"(?<token>[^\"]+)\"")]
    private static partial Regex TokenRegex();
}
