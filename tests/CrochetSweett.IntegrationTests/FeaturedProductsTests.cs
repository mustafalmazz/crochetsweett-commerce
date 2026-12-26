using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>"Seçtiklerimiz": ürün listesindeki yıldız, 8 ürün sınırı ve ana sayfaya yansıması. Sayaç tüm veritabanına baktığı için tek test, sırayla.</summary>
public sealed class FeaturedProductsTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Star_adds_and_removes_products_up_to_the_limit()
    {
        var ids = new List<int>();
        for (var i = 0; i <= FeaturedProducts.Max; i++)
        {
            ids.Add((await StorefrontSeed.ProductAsync(factory)).ProductId);
        }

        var hidden = (await StorefrontSeed.ProductAsync(factory, publish: false)).ProductId;
        var hiddenButSelected = (await StorefrontSeed.ProductAsync(factory, publish: false, featured: true)).ProductId; // sonradan gizlenmiş: yer tutmaz
        var client = await NotificationProbe.AdminAsync(factory);

        // Listede satıştaki her ürünün yıldızı var; gizli ürününki yok, sunucu da kabul etmez.
        var page = await ShopClient.GetHtmlAsync(client, "/admin/products");
        Assert.Contains($"<span data-feature-count>0</span> / {FeaturedProducts.Max}", page, StringComparison.Ordinal);
        Assert.Contains($"/admin/Products/Feature/{ids[0]}", page, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"/admin/Products/Feature/{hidden}\"", page, StringComparison.OrdinalIgnoreCase);
        Assert.False((await ToggleAsync(client, hidden, on: true)).Ok);

        Assert.DoesNotContain($"id=\"urun-{hiddenButSelected}\"", await ShopClient.GetHtmlAsync(client, "/admin/products?featured=true"), StringComparison.Ordinal);

        // Yıldız: sayfa yenilenmeden (fetch) eklenir; aynı isteğin tekrarı zararsızdır.
        for (var i = 0; i < FeaturedProducts.Max; i++)
        {
            Assert.Equal(new Toggle(true, true, i + 1), await ToggleAsync(client, ids[i], on: true));
        }

        Assert.Equal(new Toggle(true, true, FeaturedProducts.Max), await ToggleAsync(client, ids[0], on: true));

        // Dolu: dokuzuncu eklenmez, ne listeden ne ürün sayfasından.
        Assert.Equal(new Toggle(false, false, FeaturedProducts.Max), await ToggleAsync(client, ids[^1], on: true));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var products = scope.ServiceProvider.GetRequiredService<IProductAdminService>();
            var details = (await products.GetAsync(ids[^1]))!.Details;
            details.IsFeatured = true;
            var rejected = await products.UpdateDetailsAsync(ids[^1], details);
            Assert.True(rejected.Errors.ContainsKey(nameof(ProductDetailsInput.IsFeatured)));

            // Zaten seçili ürünün diğer bilgileri sınır doluyken de kaydedilir.
            var selected = (await products.GetAsync(ids[0]))!.Details;
            Assert.True(selected.IsFeatured);
            Assert.True((await products.UpdateDetailsAsync(ids[0], selected)).Succeeded);

            var catalog = scope.ServiceProvider.GetRequiredService<IProductCatalog>();
            var home = await catalog.ListFeaturedAsync("tr", Currency.TRY, FeaturedProducts.Max);
            Assert.Equal(ids.Take(FeaturedProducts.Max).Order(), home.Select(p => p.Id).Order());
        }

        // Süzgeç sadece seçilenleri gösterir.
        var only = await ShopClient.GetHtmlAsync(client, "/admin/products?featured=true");
        Assert.Equal(FeaturedProducts.Max, Regex.Count(only, "aria-pressed=\"true\"", RegexOptions.None, TimeSpan.FromSeconds(5)));
        Assert.DoesNotContain($"id=\"urun-{ids[^1]}\"", only, StringComparison.Ordinal);

        // Biri çıkarılınca yer açılır.
        Assert.Equal(new Toggle(true, false, FeaturedProducts.Max - 1), await ToggleAsync(client, ids[0], on: false));
        Assert.Equal(new Toggle(true, true, FeaturedProducts.Max), await ToggleAsync(client, ids[^1], on: true));

        // JS yoksa form: süzgeç korunur, aynı satıra dönülür.
        using var posted = await PostAsync(client, ids[^1], on: false, fetch: false, ("status", nameof(ProductStatus.Published)));
        Assert.Equal(HttpStatusCode.Redirect, posted.StatusCode);
        Assert.Contains("status=Published", posted.Headers.Location!.OriginalString, StringComparison.Ordinal);
        Assert.EndsWith($"#urun-{ids[^1]}", posted.Headers.Location!.OriginalString, StringComparison.Ordinal);

        using var missing = await PostAsync(client, 999_999, on: true, fetch: true);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private sealed record Toggle(bool Ok, bool On, int Count);

    private static async Task<Toggle> ToggleAsync(HttpClient client, int id, bool on)
    {
        using var response = await PostAsync(client, id, on, fetch: true);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("message").GetString()));
        return new Toggle(root.GetProperty("ok").GetBoolean(), root.GetProperty("on").GetBoolean(), root.GetProperty("count").GetInt32());
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, int id, bool on, bool fetch, params (string Key, string Value)[] extra)
    {
        var page = await ShopClient.GetHtmlAsync(client, "/admin/products");
        var token = Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups[1].Value;
        var fields = extra.ToDictionary(e => e.Key, e => e.Value);
        fields["__RequestVerificationToken"] = token;
        fields["on"] = on ? "true" : "false";
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/admin/products/feature/{id}") { Content = new FormUrlEncodedContent(fields) };
        if (fetch)
        {
            request.Headers.Add("X-Requested-With", "fetch");
        }

        return await client.SendAsync(request);
    }
}
