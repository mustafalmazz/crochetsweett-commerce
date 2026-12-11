using System.Net;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>İletişim ve özel sipariş formları: doğrulama, bot tuzağı, antiforgery, fotoğraf yükleme.</summary>
public sealed class ContactAndCustomOrderTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private static string Unique() => Guid.NewGuid().ToString("N")[..10];

    // ---- İletişim

    [Fact]
    public async Task Contact_page_renders_a_form_with_antiforgery_token_and_honeypot()
    {
        var html = await GetHtmlAsync(factory.CreateBrowser(), "/en/contact");

        Assert.Contains("name=\"__RequestVerificationToken\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"Form.Email\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"website\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Valid_contact_message_is_saved_and_redirects_to_the_sent_page()
    {
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/contact");

        using var response = await PostAsync(client, "/en/contact", token, new()
        {
            ["Form.Name"] = "Ada " + id,
            ["Form.Email"] = id + "@example.com",
            ["Form.OrderNumber"] = "cs-2612-abcde",
            ["Form.Message"] = "Where is my order?",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/en/contact?sent=true", response.Headers.Location?.OriginalString);
        var saved = await MessagesByEmailAsync(id + "@example.com");
        var message = Assert.Single(saved);
        Assert.Equal("CS-2612-ABCDE", message.OrderNumber);
        Assert.Equal("en", message.Culture);
        Assert.False(message.IsHandled);

        Assert.Contains("Your message is on its way", await GetHtmlAsync(client, "/en/contact?sent=true"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Turkish_contact_message_is_saved_with_its_language()
    {
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/tr/iletisim");

        using var response = await PostAsync(client, "/tr/iletisim", token, new()
        {
            ["Form.Name"] = "Ayşe",
            ["Form.Email"] = id + "@example.com",
            ["Form.Message"] = "Merhaba",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/tr/iletisim?sent=true", response.Headers.Location?.OriginalString);
        Assert.Equal("tr", Assert.Single(await MessagesByEmailAsync(id + "@example.com")).Culture);
    }

    [Fact]
    public async Task Missing_or_invalid_email_shows_the_error_and_saves_nothing()
    {
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/contact");

        using var response = await PostAsync(client, "/en/contact", token, new()
        {
            ["Form.Name"] = "Ada " + id,
            ["Form.Email"] = string.Empty,
            ["Form.Message"] = "Hello " + id,
        });
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Please enter a valid email address.", html, StringComparison.Ordinal);
        Assert.Contains("Hello " + id, html, StringComparison.Ordinal); // girilen metin korunur
        Assert.Empty(await MessagesByNameAsync("Ada " + id));

        using var invalid = await PostAsync(client, "/en/contact", token, new()
        {
            ["Form.Name"] = "Ada " + id,
            ["Form.Email"] = "not-an-email",
            ["Form.Message"] = "Hello",
        });
        Assert.Contains("Please enter a valid email address.", await ReadHtmlAsync(invalid), StringComparison.Ordinal);
        Assert.Empty(await MessagesByNameAsync("Ada " + id));
    }

    [Fact]
    public async Task Turkish_contact_errors_are_shown_in_turkish()
    {
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/tr/iletisim");

        using var response = await PostAsync(client, "/tr/iletisim", token, new()
        {
            ["Form.Name"] = string.Empty,
            ["Form.Email"] = "a@example.com",
            ["Form.Message"] = "x",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await ReadHtmlAsync(response);
        Assert.Contains("Lütfen adınızı yazın (en fazla 100 karakter).", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Please enter your name", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Filled_honeypot_looks_successful_but_saves_nothing()
    {
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/contact");

        using var response = await PostAsync(client, "/en/contact", token, new()
        {
            ["Form.Name"] = "Bot " + id,
            ["Form.Email"] = id + "@example.com",
            ["Form.Message"] = "Buy cheap watches",
            ["website"] = "https://spam.example",
        });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/en/contact?sent=true", response.Headers.Location?.OriginalString);
        Assert.Empty(await MessagesByEmailAsync(id + "@example.com"));
    }

    [Fact]
    public async Task Contact_post_without_antiforgery_token_is_rejected()
    {
        var id = Unique();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/en/contact")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Form.Name"] = "Ada " + id,
                ["Form.Email"] = id + "@example.com",
                ["Form.Message"] = "hi",
            }),
        };

        using var response = await factory.CreateBrowser().SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await MessagesByEmailAsync(id + "@example.com"));
    }

    // ---- Özel sipariş

    [Fact]
    public async Task Custom_order_page_renders_a_multipart_form_with_antiforgery_token()
    {
        var html = await GetHtmlAsync(factory.CreateBrowser(), "/en/custom-order");

        Assert.Contains("enctype=\"multipart/form-data\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"__RequestVerificationToken\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"photos\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"website\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Inspired by", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Inspiration_product_is_shown_only_when_published()
    {
        var published = await StorefrontSeed.ProductAsync(factory);
        var draft = await StorefrontSeed.ProductAsync(factory, publish: false);
        var client = factory.CreateBrowser();

        var withProduct = await GetHtmlAsync(client, $"/en/custom-order?product={published.SlugEn}");
        Assert.Contains("Inspired by", withProduct, StringComparison.Ordinal);
        Assert.Contains(published.NameEn, withProduct, StringComparison.Ordinal);
        Assert.Contains($"name=\"Form.ProductId\" value=\"{published.ProductId}\"", withProduct, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"robots\" content=\"noindex", withProduct, StringComparison.Ordinal);

        var withDraft = await GetHtmlAsync(client, $"/en/custom-order?product={draft.SlugEn}");
        Assert.DoesNotContain(draft.NameEn, withDraft, StringComparison.Ordinal);
        Assert.DoesNotContain("Inspired by", withDraft, StringComparison.Ordinal);

        var unknown = await GetHtmlAsync(client, "/en/custom-order?product=no-such-product");
        Assert.DoesNotContain("Inspired by", unknown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Custom_request_without_photos_is_saved_and_the_number_is_shown()
    {
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/custom-order");

        using var response = await MultipartForms.PostAsync(client, "/en/custom-order", token, BaseForm(id));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.OriginalString ?? string.Empty;
        Assert.StartsWith("/en/custom-order?number=OS-", location, StringComparison.Ordinal);
        var request = Assert.Single(await RequestsByEmailAsync(id + "@example.com"));
        Assert.Equal("/en/custom-order?number=" + request.Number, location);
        Assert.Equal(CustomRequestStatus.New, request.Status);
        Assert.Empty(request.Photos);
        Assert.Equal("DE", request.CountryCode);

        var sent = await GetHtmlAsync(client, location);
        Assert.Contains("We've received your request", sent, StringComparison.Ordinal);
        Assert.Contains(request.Number, sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Custom_request_with_a_photo_stores_it()
    {
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/custom-order");

        using var response = await MultipartForms.PostAsync(client, "/en/custom-order", token, BaseForm(id), photoCount: 1);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var request = Assert.Single(await RequestsByEmailAsync(id + "@example.com"));
        var photo = Assert.Single(request.Photos);
        Assert.Equal(1, photo.Width);
        Assert.Equal(1, photo.Height);
        Assert.False(string.IsNullOrWhiteSpace(photo.PublicId));
    }

    [Fact]
    public async Task Three_photos_are_accepted_but_four_are_rejected_without_saving()
    {
        var okId = Unique();
        var badId = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/custom-order");

        using var three = await MultipartForms.PostAsync(client, "/en/custom-order", token, BaseForm(okId), photoCount: 3);
        Assert.Equal(HttpStatusCode.Redirect, three.StatusCode);
        Assert.Equal(3, Assert.Single(await RequestsByEmailAsync(okId + "@example.com")).Photos.Count);

        using var four = await MultipartForms.PostAsync(client, "/en/custom-order", token, BaseForm(badId), photoCount: 4);
        var html = await ReadHtmlAsync(four);

        Assert.Equal(HttpStatusCode.OK, four.StatusCode);
        Assert.Contains("We couldn't upload the photos. Up to 3 photos", html, StringComparison.Ordinal);
        Assert.Empty(await RequestsByEmailAsync(badId + "@example.com"));
    }

    [Fact]
    public async Task A_file_that_is_not_an_image_is_rejected_without_saving()
    {
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/custom-order");

        using var response = await MultipartForms.PostAsync(
            client, "/en/custom-order", token, BaseForm(id), photoCount: 1, photoBytes: "<script>alert(1)</script>"u8.ToArray(), photoFileName: "evil.png");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("We couldn't upload the photos", await ReadHtmlAsync(response), StringComparison.Ordinal);
        Assert.Empty(await RequestsByEmailAsync(id + "@example.com"));
    }

    [Fact]
    public async Task Missing_description_shows_the_error_keeps_the_input_and_saves_nothing()
    {
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/custom-order");
        var form = BaseForm(id);
        form["Form.Description"] = "  ";

        using var response = await MultipartForms.PostAsync(client, "/en/custom-order", token, form);
        var html = await ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Please describe your idea", html, StringComparison.Ordinal);
        Assert.Contains(id + "@example.com", html, StringComparison.Ordinal);
        Assert.Empty(await RequestsByEmailAsync(id + "@example.com"));
    }

    [Fact]
    public async Task Request_from_a_product_page_remembers_the_published_inspiration_product()
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, $"/en/custom-order?product={seed.SlugEn}");
        var form = BaseForm(id);
        form["Form.ProductId"] = seed.ProductId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        using var response = await MultipartForms.PostAsync(client, "/en/custom-order", token, form);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var request = Assert.Single(await RequestsByEmailAsync(id + "@example.com"));
        Assert.Equal(seed.ProductId, request.ProductId);
        Assert.Equal(seed.NameEn, request.ProductName);
    }

    [Fact]
    public async Task Draft_product_cannot_be_used_as_inspiration_by_posting_its_id()
    {
        var draft = await StorefrontSeed.ProductAsync(factory, publish: false);
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/en/custom-order");
        var form = BaseForm(id);
        form["Form.ProductId"] = draft.ProductId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        using var response = await MultipartForms.PostAsync(client, "/en/custom-order", token, form);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var request = Assert.Single(await RequestsByEmailAsync(id + "@example.com"));
        Assert.Null(request.ProductId);
        Assert.Null(request.ProductName);
    }

    [Fact]
    public async Task Filled_honeypot_saves_no_custom_request()
    {
        var id = Unique();
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/tr/ozel-siparis");
        var form = BaseForm(id);
        form["website"] = "https://spam.example";

        using var response = await MultipartForms.PostAsync(client, "/tr/ozel-siparis", token, form);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(await RequestsByEmailAsync(id + "@example.com"));
    }

    [Fact]
    public async Task Custom_order_post_without_antiforgery_token_is_rejected()
    {
        var id = Unique();
        using var content = new MultipartFormDataContent();
        foreach (var (name, value) in BaseForm(id))
        {
            content.Add(new StringContent(value), name);
        }

        using var response = await factory.CreateBrowser().PostAsync("/en/custom-order", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await RequestsByEmailAsync(id + "@example.com"));
    }

    // ---- Yardımcılar

    private static Dictionary<string, string> BaseForm(string id) => new()
    {
        ["Form.Name"] = "Can " + id,
        ["Form.Email"] = id + "@example.com",
        ["Form.Description"] = "A blue baby blanket please.",
        ["Form.CountryCode"] = "DE",
    };

    private async Task<List<ContactMessage>> MessagesByEmailAsync(string email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ContactMessages.AsNoTracking().Where(m => m.Email == email).ToListAsync();
    }

    private async Task<List<ContactMessage>> MessagesByNameAsync(string name)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ContactMessages.AsNoTracking().Where(m => m.Name == name).ToListAsync();
    }

    private async Task<List<CustomRequest>> RequestsByEmailAsync(string email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().CustomRequests.AsNoTracking().Include(r => r.Photos).Where(r => r.Email == email).ToListAsync();
    }
}
