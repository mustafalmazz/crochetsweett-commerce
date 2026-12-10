using System.Globalization;
using System.Net;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Vitrin alışveriş akışı için HTTP yardımcıları (sepete ekleme, form gönderme, HTML okuma).</summary>
internal static class ShopClient
{
    public static async Task AddToCartAsync(HttpClient client, StorefrontSeed.Seed seed, int quantity = 1, int? sizeId = null)
    {
        var token = await Forms.GetAntiforgeryTokenAsync(client, $"/en/p/{seed.SlugEn}");
        using var response = await PostAsync(client, "/en/cart/add", token, new()
        {
            ["productId"] = seed.ProductId.ToString(CultureInfo.InvariantCulture),
            ["quantity"] = quantity.ToString(CultureInfo.InvariantCulture),
            [$"g{seed.ColorGroupId}"] = seed.BerryId.ToString(CultureInfo.InvariantCulture),
            [$"g{seed.SizeGroupId}"] = (sizeId ?? seed.LargeId).ToString(CultureInfo.InvariantCulture),
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string token, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = token;
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(fields) };
        return await client.SendAsync(request);
    }

    public static async Task<string> GetHtmlAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    public static async Task<string> ReadHtmlAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
}
