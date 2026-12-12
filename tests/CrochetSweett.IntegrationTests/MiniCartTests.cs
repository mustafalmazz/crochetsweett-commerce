using System.Globalization;
using System.Net;
using CrochetSweett.IntegrationTests.Infrastructure;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Mini sepet (yan panel): htmx ile ekleme başarılıysa panel out-of-band dolar ve "cart-added" olayı gelir.</summary>
public sealed class MiniCartTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Successful_htmx_add_triggers_the_panel_and_fills_it_out_of_band()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        using var response = await AddAsync(client, "en", seed, seed.SlugEn, htmx: true, quantity: 2);
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("cart-added", Assert.Single(response.Headers.GetValues("HX-Trigger")));
        Assert.Contains("id=\"mini-cart-body\"", html, StringComparison.Ordinal);
        Assert.Contains("hx-swap-oob=\"outerHTML\"", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameEn, html, StringComparison.Ordinal);
        Assert.Contains("Checkout", html, StringComparison.Ordinal);
        Assert.Contains("Colour: Berry", html, StringComparison.Ordinal);
        Assert.Contains("$130", html, StringComparison.Ordinal); // 2 × (60 + 5)
        Assert.Contains("href=\"/en/checkout\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<html", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Turkish_panel_uses_turkish_texts_and_names()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        using var response = await AddAsync(client, "tr", seed, seed.SlugTr, htmx: true, quantity: 1);
        var html = await ReadHtmlAsync(response);

        Assert.Equal("cart-added", Assert.Single(response.Headers.GetValues("HX-Trigger")));
        Assert.Contains("id=\"mini-cart-body\"", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameTr, html, StringComparison.Ordinal);
        Assert.Contains("Ödemeye geç", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/tr/checkout\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(seed.NameEn, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Panel_lists_the_newest_line_first_and_totals_the_cart()
    {
        var first = await StorefrontSeed.ProductAsync(factory);
        var second = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        (await AddAsync(client, "en", first, first.SlugEn, htmx: true, quantity: 1)).Dispose();

        using var response = await AddAsync(client, "en", second, second.SlugEn, htmx: true, quantity: 1);
        var html = await ReadHtmlAsync(response);

        Assert.True(
            html.IndexOf(second.NameEn, StringComparison.Ordinal) < html.IndexOf(first.NameEn, StringComparison.Ordinal),
            "Yeni eklenen ürün panelde en üstte olmalı.");
        Assert.Contains("$130", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_htmx_add_does_not_trigger_the_panel_or_render_it()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, $"/en/p/{seed.SlugEn}");

        // Zorunlu "Renk" seçilmemiş.
        using var response = await PostAsync(client, "/en/cart/add", token, htmx: true, new()
        {
            ["productId"] = seed.ProductId.ToString(CultureInfo.InvariantCulture),
            ["quantity"] = "1",
            [$"g{seed.SizeGroupId}"] = seed.LargeId.ToString(CultureInfo.InvariantCulture),
        });
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("HX-Trigger"), "Başarısız eklemede panel açılmamalı.");
        Assert.Contains("choose your options again", html, StringComparison.Ordinal);
        Assert.DoesNotContain("mini-cart-body", html, StringComparison.Ordinal);
        Assert.DoesNotContain("mini-cart__", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Checkout", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Adding_an_unpublished_product_does_not_trigger_the_panel()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var draft = await StorefrontSeed.ProductAsync(factory, publish: false);
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, $"/en/p/{seed.SlugEn}");

        using var response = await PostAsync(client, "/en/cart/add", token, htmx: true, new()
        {
            ["productId"] = draft.ProductId.ToString(CultureInfo.InvariantCulture),
            ["quantity"] = "1",
            [$"g{draft.ColorGroupId}"] = draft.BerryId.ToString(CultureInfo.InvariantCulture),
            [$"g{draft.SizeGroupId}"] = draft.LargeId.ToString(CultureInfo.InvariantCulture),
        });
        var html = await ReadHtmlAsync(response);

        Assert.False(response.Headers.Contains("HX-Trigger"));
        Assert.Contains("can't be ordered right now", html, StringComparison.Ordinal);
        Assert.DoesNotContain("mini-cart-body", html, StringComparison.Ordinal);
        Assert.DoesNotContain(draft.NameEn, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Add_without_js_still_redirects_to_the_cart_page_without_panel_markup()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        using var response = await AddAsync(client, "en", seed, seed.SlugEn, htmx: false, quantity: 1);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/en/cart", response.Headers.Location?.OriginalString);
        Assert.False(response.Headers.Contains("HX-Trigger"));
        var html = await GetHtmlAsync(client, "/en/cart");
        Assert.Contains("Added to your cart.", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameEn, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Htmx_add_without_antiforgery_token_is_rejected_and_adds_nothing()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/en/cart/add")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["productId"] = seed.ProductId.ToString(CultureInfo.InvariantCulture),
                ["quantity"] = "1",
                [$"g{seed.ColorGroupId}"] = seed.BerryId.ToString(CultureInfo.InvariantCulture),
                [$"g{seed.SizeGroupId}"] = seed.LargeId.ToString(CultureInfo.InvariantCulture),
            }),
        };
        request.Headers.Add("HX-Request", "true");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(response.Headers.Contains("HX-Trigger"));
        Assert.Contains("Your cart is empty", await GetHtmlAsync(client, "/en/cart"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Layout_contains_the_empty_panel_on_every_storefront_page()
    {
        var client = factory.CreateBrowser();

        foreach (var url in new[] { "/en", "/tr", "/en/shop", "/en/cart" })
        {
            var html = await GetHtmlAsync(client, url);
            Assert.Contains("id=\"mini-cart\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"mini-cart-body\"", html, StringComparison.Ordinal);
        }
    }

    private static async Task<HttpResponseMessage> AddAsync(HttpClient client, string culture, StorefrontSeed.Seed seed, string slug, bool htmx, int quantity)
    {
        var token = await Forms.GetAntiforgeryTokenAsync(client, $"/{culture}/p/{slug}");
        return await PostAsync(client, $"/{culture}/cart/add", token, htmx, new()
        {
            ["productId"] = seed.ProductId.ToString(CultureInfo.InvariantCulture),
            ["quantity"] = quantity.ToString(CultureInfo.InvariantCulture),
            [$"g{seed.ColorGroupId}"] = seed.BerryId.ToString(CultureInfo.InvariantCulture),
            [$"g{seed.SizeGroupId}"] = seed.LargeId.ToString(CultureInfo.InvariantCulture),
        });
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string token, bool htmx, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = token;
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(fields) };
        if (htmx)
        {
            request.Headers.Add("HX-Request", "true");
        }

        return await client.SendAsync(request);
    }
}
