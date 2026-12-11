using System.Net.Http.Headers;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Fotoğraf yüklemeli formlar (özel sipariş, yorum) için multipart gönderimi.</summary>
internal static class MultipartForms
{
    /// <summary>1x1 piksellik geçerli PNG.</summary>
    public const string PixelPngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    public static byte[] PixelPng() => Convert.FromBase64String(PixelPngBase64);

    public static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string url,
        string token,
        Dictionary<string, string> fields,
        int photoCount = 0,
        byte[]? photoBytes = null,
        string photoFileName = "photo.png")
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(token), "__RequestVerificationToken");
        foreach (var (name, value) in fields)
        {
            content.Add(new StringContent(value), name);
        }

        for (var i = 0; i < photoCount; i++)
        {
            var file = new ByteArrayContent(photoBytes ?? PixelPng());
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(file, "photos", $"{i}-{photoFileName}");
        }

        return await client.PostAsync(url, content);
    }
}
