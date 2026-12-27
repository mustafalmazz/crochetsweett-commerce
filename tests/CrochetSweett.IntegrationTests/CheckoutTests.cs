using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>Ödeme sayfası, canlı kargo hesabı, sipariş oluşturma ve misafir sipariş sayfası.</summary>
public sealed partial class CheckoutTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Empty_cart_is_sent_back_to_cart()
    {
        using var response = await factory.CreateBrowser().GetAsync("/en/checkout");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/en/cart", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Consent_links_open_the_contracts_and_privacy_notice_in_a_new_tab()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);

        var en = await GetHtmlAsync(client, "/en/checkout");
        var tr = await GetHtmlAsync(client, "/tr/checkout");

        Assert.Contains("I have read and accept the <a href=\"/en/legal/pre-information-form\" target=\"_blank\" rel=\"noopener\">Pre-Information Form</a> and the <a href=\"/en/legal/distance-sales-agreement\"", en, StringComparison.Ordinal);
        Assert.Contains("href=\"/en/legal/privacy-notice\"", en, StringComparison.Ordinal);
        Assert.Contains(">Ön Bilgilendirme Formu</a>'nu ve <a href=\"/tr/legal/mesafeli-satis-sozlesmesi\"", tr, StringComparison.Ordinal);
        Assert.Contains("href=\"/tr/legal/kvkk-aydinlatma-metni\"", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Checkout_page_shows_summary_and_turkish_default_shipping()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed, quantity: 2);

        var en = await GetHtmlAsync(client, "/en/checkout");
        Assert.Contains(seed.NameEn, en, StringComparison.Ordinal);
        Assert.Contains("$130", en, StringComparison.Ordinal);
        Assert.Contains("Select a country", en, StringComparison.Ordinal);
        Assert.Contains("autocomplete=\"address-line1\"", en, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", en, StringComparison.OrdinalIgnoreCase);

        using var page = await client.GetAsync("/tr/checkout");
        Assert.True(page.Headers.CacheControl?.NoStore);
        var tr = await ReadHtmlAsync(page);
        Assert.Matches("<option (selected=\"selected\" value=\"TR\"|value=\"TR\" selected=\"selected\")>Türkiye</option>", tr);
        Assert.Contains("₺150", tr, StringComparison.Ordinal);
        Assert.Contains("₺4.450", tr, StringComparison.Ordinal); // 2 × 2150 + 150
    }

    [Theory]
    [InlineData("DE", "€28", "€87.50")] // 55 + 4,50 (beden farkı) + 28
    [InlineData("US", "$35", "$100")]
    [InlineData("JP", "$40", "$105")]
    [InlineData("TR", "₺150", "₺2,300")]
    public async Task Shipping_follows_the_zone_of_the_chosen_country(string country, string shipping, string total)
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);

        var html = await GetHtmlAsync(client, $"/en/checkout/totals?Form.CountryCode={country}");

        Assert.Matches($@"Shipping</dt>\s*<dd>\{shipping}</dd>", html);
        Assert.Matches($@"Total</dt>\s*<dd>\{total}</dd>", html);
    }

    [Theory]
    [InlineData("TR", ">İlçe</label>", "₺2.300")]
    [InlineData("US", ">Eyalet</label>", "$")]
    [InlineData("DE", ">Eyalet <span", "€")]
    public async Task Changing_the_country_refreshes_the_place_fields_and_the_amount_on_the_button(string country, string label, string amount)
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);

        var html = await GetHtmlAsync(client, $"/tr/checkout/totals?Form.CountryCode={country}&place={(country == "TR" ? "-" : "TR")}");

        Assert.Contains(label, html, StringComparison.Ordinal);
        Assert.Contains("id=\"city-field\" hx-swap-oob=\"true\"", html, StringComparison.Ordinal);
        Assert.Equal(country == "TR", html.Contains("<option value=\"İzmir\">", StringComparison.Ordinal));
        Assert.Contains("<span id=\"pay-total\" hx-swap-oob=\"true\">· " + amount, html, StringComparison.Ordinal);
        Assert.Contains("<strong id=\"fold-total\" hx-swap-oob=\"true\">" + amount, html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("FR", "-", false, false)] // Almanya → Fransa: yazılanlar durur
    [InlineData("US", "-", false, true)] // şehir durur, eyalet listesi gelir
    [InlineData("TR", "US", true, true)]
    [InlineData("TR", "TR", false, false)]
    public async Task Typed_places_are_kept_when_the_kind_of_field_does_not_change(string country, string place, bool city, bool region)
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);

        var html = await GetHtmlAsync(client, $"/en/checkout/totals?Form.CountryCode={country}&place={place}");

        Assert.Equal(city, html.Contains("id=\"city-field\"", StringComparison.Ordinal));
        Assert.Equal(region, html.Contains("id=\"region-field\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Choosing_a_province_lists_only_its_districts()
    {
        var client = factory.CreateBrowser();

        var ankara = await GetHtmlAsync(client, "/tr/checkout/districts?Form.City=Ankara");
        var none = await GetHtmlAsync(client, "/tr/checkout/districts?Form.City=");

        Assert.Contains("<option value=\"Çankaya\">", ankara, StringComparison.Ordinal);
        Assert.DoesNotContain("Kadıköy", ankara, StringComparison.Ordinal);
        Assert.DoesNotContain(" disabled", ankara, StringComparison.Ordinal);
        Assert.Contains(">Önce şehir<", none, StringComparison.Ordinal);
        Assert.Contains(" disabled", none, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("TR", "İstanbul", " ", "This field is required")]
    [InlineData("TR", "Ankara", "Kadıköy", "Please choose from the list")]
    [InlineData("US", "Austin", " ", "This field is required")]
    [InlineData("CA", "Toronto", "Texas", "Please choose from the list")]
    public async Task District_or_state_must_come_from_the_list(string country, string city, string region, string message)
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);
        var form = ValidForm(country);
        form["Form.City"] = city;
        form["Form.Region"] = region;

        using var response = await PlaceAsync(client, form);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await ReadHtmlAsync(response);
        Assert.Matches("data-valmsg-for=\"Form.Region\"[^>]*>" + message, html);
        Assert.Matches("(<option value=\"" + city + "\" selected|value=\"" + city + "\")", html); // girilen şehir korunur
    }

    [Theory]
    [InlineData("TR", "Berlin", "Mitte", HttpStatusCode.OK)]
    [InlineData("DE", "Berlin", " ", HttpStatusCode.Redirect)]
    [InlineData("TR", "istanbul", "kadikoy", HttpStatusCode.Redirect)]
    [InlineData("US", "Austin", "Texas", HttpStatusCode.Redirect)]
    public async Task City_is_checked_against_the_list_only_for_turkey(string country, string city, string region, HttpStatusCode expected)
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);
        var form = ValidForm(country);
        form["Form.Email"] = $"{Guid.NewGuid():N}@example.com";
        form["Form.City"] = city;
        form["Form.Region"] = region;

        using var response = await PlaceAsync(client, form);

        Assert.Equal(expected, response.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var email = form["Form.Email"];
        var address = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.SingleOrDefaultAsync(o => o.Email == email))?.ShippingAddress;
        var saved = address is null ? null : $"{address.City}/{address.Region}";
        Assert.Equal(expected == HttpStatusCode.OK ? null : country switch { "TR" => "İstanbul/Kadıköy", "US" => "Austin/TX", _ => "Berlin/" }, saved);
    }

    [Fact]
    public async Task Unknown_country_shows_no_shipping()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);

        var html = await GetHtmlAsync(client, "/en/checkout/totals?Form.CountryCode=XX");

        Assert.Contains("Select a country", html, StringComparison.Ordinal);
        Assert.Matches(@"Total</dt>\s*<dd>—</dd>", html);
    }

    [Fact]
    public async Task Placing_an_order_saves_a_snapshot_and_opens_the_private_order_page()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed, quantity: 2);

        using var response = await PlaceAsync(client, ValidForm("DE"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        var match = OrderUrlRegex().Match(location);
        Assert.True(match.Success, location);
        var number = match.Groups["number"].Value;
        var key = match.Groups["key"].Value;

        var html = await GetHtmlAsync(client, location);
        Assert.Contains(number, html, StringComparison.Ordinal);
        Assert.Contains("Awaiting payment", html, StringComparison.Ordinal);
        Assert.Contains("Colour: Berry · Size: Large", html, StringComparison.Ordinal);
        Assert.Contains("Ada Lovelace", html, StringComparison.Ordinal);
        Assert.Contains("Germany", html, StringComparison.Ordinal);
        Assert.Matches(@"Total</dt>\s*<dd>€147</dd>", html); // 2 × 59,50 + 28
        Assert.Contains("<meta name=\"robots\" content=\"noindex", html, StringComparison.Ordinal);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var order = await db.Orders.Include(o => o.Lines).SingleAsync(o => o.Number == number);
            Assert.Equal(OrderStatus.PendingPayment, order.Status);
            Assert.Equal(Domain.Common.Currency.EUR, order.Currency);
            Assert.Equal("en", order.Culture);
            Assert.Equal(119m, order.Subtotal);
            Assert.Equal(28m, order.ShippingTotal);
            Assert.Equal(147m, order.Total);
            Assert.NotEqual(key, order.AccessTokenHash);
            Assert.True(order.HasAccessToken(key));
            var line = Assert.Single(order.Lines);
            Assert.Equal(seed.NameEn, line.ProductName);
            Assert.Equal(59.5m, line.UnitPrice);
            Assert.Equal(2, line.Quantity);
            Assert.Equal("products/first", line.ImagePublicId);
            Assert.Equal("DE", order.ShippingAddress.CountryCode);
        }

        // Sepet ödeme onaylanana kadar durur (ödeme başarısız olursa müşteri tekrar dener).
        Assert.Contains(seed.NameEn, await GetHtmlAsync(client, "/en/cart"), StringComparison.Ordinal);

        // Türkçe görünüm aynı anahtarla açılır.
        var tr = await GetHtmlAsync(client, $"/tr/orders/{number}?key={key}");
        Assert.Contains("Ödeme bekleniyor", tr, StringComparison.Ordinal);
        Assert.Contains("Almanya", tr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Order_page_requires_the_matching_key()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);
        using var placed = await PlaceAsync(client, ValidForm("TR"));
        var match = OrderUrlRegex().Match(placed.Headers.Location!.OriginalString);
        var number = match.Groups["number"].Value;

        var stranger = factory.CreateBrowser();
        using var noKey = await stranger.GetAsync($"/en/orders/{number}");
        using var wrongKey = await stranger.GetAsync($"/en/orders/{number}?key=" + new string('A', 43));
        using var unknown = await stranger.GetAsync($"/en/orders/CS-0000-AAAAA?key={match.Groups["key"].Value}");

        Assert.Equal(HttpStatusCode.NotFound, noKey.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, wrongKey.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task Invalid_form_is_redrawn_with_localized_errors_and_no_order()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);
        var form = ValidForm("DE");
        form["Form.Email"] = "not-an-email";
        form.Remove("Form.FullName");
        form["Form.AcceptTerms"] = "false";

        using var response = await PlaceAsync(client, form, culture: "tr");
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Lütfen işaretli alanları kontrol edin.", html, StringComparison.Ordinal);
        Assert.Contains("Geçerli bir e-posta adresi girin.", html, StringComparison.Ordinal);
        Assert.Contains("Bu alan zorunlu.", html, StringComparison.Ordinal);
        Assert.Contains("Devam etmek için sözleşmeleri onaylayın.", html, StringComparison.Ordinal);
        Assert.Contains("value=\"Baker Street 221b\"", html, StringComparison.Ordinal); // girilen veri korunur
        Assert.DoesNotContain(" style=\"", html, StringComparison.OrdinalIgnoreCase);

        await using var scope = factory.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.AnyAsync(o => o.Email == "not-an-email"));
    }

    [Fact]
    public async Task Cart_with_unavailable_item_cannot_check_out()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/checkout");

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Products.SingleAsync(p => p.Id == seed.ProductId)).Unpublish();
            await db.SaveChangesAsync();
        }

        using var get = await client.GetAsync("/en/checkout");
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);

        var form = ValidForm("DE");
        using var post = await ShopClient.PostAsync(client, "/en/checkout", token, form);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/en/cart", post.Headers.Location?.OriginalString);
        Assert.Contains("not included in the total", await GetHtmlAsync(client, "/en/cart"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forged_totals_in_the_form_are_ignored()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await AddToCartAsync(client, seed);
        var form = ValidForm("US");
        form["Total"] = "1";
        form["Shipping"] = "0";
        form["Form.Email"] = "forged-" + Guid.NewGuid().ToString("N")[..6] + "@example.com";

        using var response = await PlaceAsync(client, form);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var order = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Orders.SingleAsync(o => o.Email == form["Form.Email"]);
        Assert.Equal(100m, order.Total); // 65 + 35
    }

    private static Dictionary<string, string> ValidForm(string country) => new()
    {
        ["Form.Email"] = "ada@example.com",
        ["Form.Phone"] = "+44 20 7946 0958",
        ["Form.CountryCode"] = country,
        ["Form.FullName"] = "Ada Lovelace",
        ["Form.Line1"] = "Baker Street 221b",
        ["Form.City"] = country == "TR" ? "İstanbul" : "Berlin",
        ["Form.Region"] = country switch { "TR" => "Kadıköy", "US" => "NY", "CA" => "ON", _ => "Mitte" },
        ["Form.PostalCode"] = "10115",
        ["Form.Note"] = "Gift wrap please",
        ["Form.AcceptTerms"] = "true",
    };

    private static async Task<HttpResponseMessage> PlaceAsync(HttpClient client, Dictionary<string, string> form, string culture = "en")
    {
        var token = await Forms.GetAntiforgeryTokenAsync(client, $"/{culture}/checkout");
        return await ShopClient.PostAsync(client, $"/{culture}/checkout", token, form);
    }

    // Testte ödeme sağlayıcısı ayarlı değil: sipariş kaydedilir, müşteri "ödeme şu an kullanılamıyor" notuyla sipariş sayfasına döner.
    [GeneratedRegex(@"^/en/orders/(?<number>CS-\d{4}-[2-9A-Z]{5})\?key=(?<key>[A-Za-z0-9_-]{43})&payment=unavailable$")]
    private static partial Regex OrderUrlRegex();
}
