using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>Misafir sepeti: ürün sayfasından ekleme (htmx ve JS'siz), sepet sayfası, adet/kaldır, güvenlik.</summary>
public sealed partial class CartTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Adding_without_js_redirects_to_cart_with_options_and_live_prices()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        using var response = await AddAsync(client, seed, quantity: 2, htmx: false);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/en/cart", response.Headers.Location?.OriginalString);
        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("cs_cart=", StringComparison.Ordinal));
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);

        var html = await GetHtmlAsync(client, "/en/cart");
        Assert.Contains("Added to your cart.", html, StringComparison.Ordinal);
        Assert.Contains(seed.NameEn, html, StringComparison.Ordinal);
        Assert.Contains("Colour: Berry", html, StringComparison.Ordinal);
        Assert.Contains("Size: Large", html, StringComparison.Ordinal);
        Assert.Contains("$65 each", html, StringComparison.Ordinal);
        Assert.Contains("$130", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Cart, 2 items\"", html, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex", html, StringComparison.Ordinal);

        // Aynı sepet Türkçe ve TL ile: fiyat her gösterimde yeniden hesaplanır.
        var tr = await GetHtmlAsync(client, "/tr/cart");
        Assert.Contains("Renk: Ahududu", tr, StringComparison.Ordinal);
        Assert.Contains("₺4.300", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Adding_with_htmx_returns_confirmation_and_out_of_band_cart_count()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        using var response = await AddAsync(client, seed, quantity: 3, htmx: true);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Added to your cart.", html, StringComparison.Ordinal);
        Assert.Contains("id=\"cart-link\"", html, StringComparison.Ordinal);
        Assert.Contains("hx-swap-oob=\"true\"", html, StringComparison.Ordinal);
        Assert.Contains(">3</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<html", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Same_selection_merges_and_different_selection_adds_a_line()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        (await AddAsync(client, seed, quantity: 1, htmx: true)).Dispose();
        (await AddAsync(client, seed, quantity: 2, htmx: true)).Dispose();
        (await AddAsync(client, seed, quantity: 1, htmx: true, sizeId: seed.SmallId)).Dispose();

        var html = await GetHtmlAsync(client, "/en/cart");
        Assert.Equal(2, CartLineRegex().Count(html));
        Assert.Contains("$195", html, StringComparison.Ordinal); // 3 × 65
        Assert.Contains("$255", html, StringComparison.Ordinal); // 195 + 60
        Assert.Contains("aria-label=\"Cart, 4 items\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quantity_is_capped_per_line()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();

        (await AddAsync(client, seed, quantity: 8, htmx: true)).Dispose();
        using var response = await AddAsync(client, seed, quantity: 8, htmx: true);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Contains("up to 10", html, StringComparison.Ordinal);
        Assert.Contains(">10</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_selection_or_unpublished_product_is_not_added()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var draft = await StorefrontSeed.ProductAsync(factory, publish: false);
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, $"/en/p/{seed.SlugEn}");

        // Zorunlu "Renk" seçilmemiş.
        using var missing = await PostAsync(client, "/en/cart/add", token, htmx: true, new()
        {
            ["productId"] = seed.ProductId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["quantity"] = "1",
            [$"g{seed.SizeGroupId}"] = seed.LargeId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        Assert.Contains("choose your options again", WebUtility.HtmlDecode(await missing.Content.ReadAsStringAsync()), StringComparison.Ordinal);

        // Başka ürünün seçenek değeri.
        using var foreign = await AddAsync(client, seed, quantity: 1, htmx: true, colorId: draft.BerryId);
        Assert.Contains("choose your options again", WebUtility.HtmlDecode(await foreign.Content.ReadAsStringAsync()), StringComparison.Ordinal);

        using var unpublished = await PostAsync(client, "/en/cart/add", token, htmx: true, new()
        {
            ["productId"] = draft.ProductId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["quantity"] = "1",
            [$"g{draft.ColorGroupId}"] = draft.BerryId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            [$"g{draft.SizeGroupId}"] = draft.LargeId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        Assert.Contains("can't be ordered right now", WebUtility.HtmlDecode(await unpublished.Content.ReadAsStringAsync()), StringComparison.Ordinal);

        var html = await GetHtmlAsync(client, "/en/cart");
        Assert.Contains("Your cart is empty", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changing_quantity_and_removing_updates_the_cart_body()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        (await AddAsync(client, seed, quantity: 1, htmx: true)).Dispose();
        var page = await GetHtmlAsync(client, "/en/cart");
        var itemId = ItemIdRegex().Match(page).Groups["id"].Value;
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/cart");

        using var increased = await PostAsync(client, "/en/cart/update", token, htmx: true, new() { ["itemId"] = itemId, ["quantity"] = "2" });
        var body = WebUtility.HtmlDecode(await increased.Content.ReadAsStringAsync());
        Assert.StartsWith("<div id=\"cart-body\">", body.TrimStart(), StringComparison.Ordinal);
        Assert.Contains("$130", body, StringComparison.Ordinal);
        Assert.Contains("hx-swap-oob=\"true\"", body, StringComparison.Ordinal);

        using var removed = await PostAsync(client, "/en/cart/update", token, htmx: false, new() { ["itemId"] = itemId, ["quantity"] = "0" });
        Assert.Equal(HttpStatusCode.Redirect, removed.StatusCode);
        Assert.Contains("Your cart is empty", await GetHtmlAsync(client, "/en/cart"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_visitor_cannot_change_someone_elses_cart()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var owner = factory.CreateBrowser();
        (await AddAsync(owner, seed, quantity: 1, htmx: true)).Dispose();
        var itemId = ItemIdRegex().Match(await GetHtmlAsync(owner, "/en/cart")).Groups["id"].Value;

        var stranger = factory.CreateBrowser();
        Assert.Contains("Your cart is empty", await GetHtmlAsync(stranger, "/en/cart"), StringComparison.Ordinal);
        var token = await Forms.GetAntiforgeryTokenAsync(stranger, $"/en/p/{seed.SlugEn}");
        (await PostAsync(stranger, "/en/cart/update", token, htmx: true, new() { ["itemId"] = itemId, ["quantity"] = "0" })).Dispose();

        Assert.Contains(seed.NameEn, await GetHtmlAsync(owner, "/en/cart"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_or_garbage_cart_cookie_is_treated_as_empty()
    {
        var html = await GetHtmlAsync(factory.CreateBrowser(), "/en/cart", "cs_cart=not-a-guid");
        Assert.Contains("Your cart is empty", html, StringComparison.Ordinal);

        html = await GetHtmlAsync(factory.CreateBrowser(), "/en/cart", "cs_cart=" + Guid.NewGuid().ToString("N"));
        Assert.Contains("Your cart is empty", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Line_whose_product_was_unpublished_is_flagged_and_excluded_from_total()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var other = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        (await AddAsync(client, seed, quantity: 1, htmx: true)).Dispose();
        (await AddAsync(client, other, quantity: 1, htmx: true, sizeId: other.SmallId)).Dispose();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.SingleAsync(p => p.Id == seed.ProductId);
            product.Unpublish();
            await db.SaveChangesAsync();
        }

        var html = await GetHtmlAsync(client, "/en/cart");
        Assert.Contains("No longer available", html, StringComparison.Ordinal);
        Assert.Contains("not included in the total", html, StringComparison.Ordinal);
        Assert.Matches(@"Subtotal</dt>\s*<dd>\$60</dd>", html);
    }

    [Fact]
    public async Task Cart_pages_have_no_inline_styles_or_handlers()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        Assert.DoesNotContain(" style=\"", await GetHtmlAsync(client, "/en/cart"), StringComparison.OrdinalIgnoreCase);

        (await AddAsync(client, seed, quantity: 1, htmx: true)).Dispose();
        var html = await GetHtmlAsync(client, "/tr/cart");
        Assert.DoesNotContain(" style=\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(" onclick=", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Purge_deletes_only_abandoned_carts()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        (await AddAsync(client, seed, quantity: 1, htmx: true)).Dispose();

        await using var scope = factory.Services.CreateAsyncScope();
        var carts = scope.ServiceProvider.GetRequiredService<ICartService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var before = await db.Carts.CountAsync();

        Assert.Equal(0, await carts.PurgeAbandonedAsync(DateTimeOffset.UtcNow.AddDays(-30)));
        Assert.Equal(before, await db.Carts.CountAsync());

        Assert.True(await carts.PurgeAbandonedAsync(DateTimeOffset.UtcNow.AddMinutes(1)) >= 1);
        Assert.Equal(0, await db.Carts.CountAsync());
        Assert.Equal(0, await db.Set<Domain.Shopping.CartItem>().CountAsync());
    }

    private static async Task<HttpResponseMessage> AddAsync(HttpClient client, StorefrontSeed.Seed seed, int quantity, bool htmx, int? colorId = null, int? sizeId = null)
    {
        var token = await Forms.GetAntiforgeryTokenAsync(client, $"/en/p/{seed.SlugEn}");
        return await PostAsync(client, "/en/cart/add", token, htmx, new()
        {
            ["productId"] = seed.ProductId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["quantity"] = quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
            [$"g{seed.ColorGroupId}"] = (colorId ?? seed.BerryId).ToString(System.Globalization.CultureInfo.InvariantCulture),
            [$"g{seed.SizeGroupId}"] = (sizeId ?? seed.LargeId).ToString(System.Globalization.CultureInfo.InvariantCulture),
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

    private static async Task<string> GetHtmlAsync(HttpClient client, string url, string? cookie = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    [GeneratedRegex("<li class=\"cart-line")]
    private static partial Regex CartLineRegex();

    [GeneratedRegex("name=\"itemId\" value=\"(?<id>\\d+)\"")]
    private static partial Regex ItemIdRegex();
}
