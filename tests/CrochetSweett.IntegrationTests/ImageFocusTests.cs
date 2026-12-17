using System.Net;
using System.Net.Http.Headers;
using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Content;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CrochetSweett.IntegrationTests.Infrastructure.ShopClient;

namespace CrochetSweett.IntegrationTests;

/// <summary>
/// Vitrin ve Hakkımızda fotoğrafının odak noktası: admin formundan kaydedilir, vitrinde fx/fy sınıfı olarak çıkar.
/// Vitrin tablosu veritabanı çapında olduğu için her test kendi başında tabloyu temizler (testler sınıf içinde sıralı çalışır).
/// </summary>
public sealed class ImageFocusTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    private async Task ResetSlidesAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().HomeSlides.ExecuteDeleteAsync();
    }

    private async Task<HttpClient> LoggedInAsync()
    {
        var client = factory.CreateBrowser();
        var token = await Forms.GetAntiforgeryTokenAsync(client, "/admin/account/login");
        using var login = await PostAsync(client, "/admin/account/login", token, new()
        {
            ["Email"] = SiteFactory.AdminEmail,
            ["Password"] = SiteFactory.AdminPassword,
        });
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return client;
    }

    private async Task<string> VersionAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<ISiteContentService>().GetProfileAsync()).Version;
    }

    private async Task<SiteProfileAdminView> ProfileAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISiteContentService>().GetProfileAsync();
    }

    private async Task PrepareAboutAsync(bool withPhoto)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISiteContentService>();
        Assert.True((await service.SaveAboutAsync("Hikayemiz", "Our story", await VersionAsync())).Succeeded);
        if (withPhoto)
        {
            await using var png = new MemoryStream(MultipartForms.PixelPng());
            Assert.True((await service.SetAboutImageAsync(png, "pixel.png", await VersionAsync())).Succeeded);
        }
        else
        {
            Assert.True((await service.RemoveAboutImageAsync(await VersionAsync())).Succeeded);
        }
    }

    private static async Task<HttpResponseMessage> PostMultipartAsync(HttpClient client, string url, string token, Dictionary<string, string> fields, bool withFile)
    {
        using var content = new MultipartFormDataContent { { new StringContent(token), "__RequestVerificationToken" } };
        foreach (var (name, value) in fields)
        {
            content.Add(new StringContent(value), name);
        }

        if (withFile)
        {
            var file = new ByteArrayContent(MultipartForms.PixelPng());
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(file, "image", "pixel.png");
        }

        return await client.PostAsync(url, content);
    }

    private static Dictionary<string, string> SlideFields(string tag, string? focusX, string? focusY)
    {
        var fields = new Dictionary<string, string>
        {
            ["TitleEn"] = "Focus EN " + tag,
            ["TitleTr"] = "Odak TR " + tag,
            ["Link"] = nameof(SlideLink.AllProducts),
            ["IsActive"] = "true",
        };
        if (focusX is not null)
        {
            fields["FocusX"] = focusX;
        }

        if (focusY is not null)
        {
            fields["FocusY"] = focusY;
        }

        return fields;
    }

    // ---- Vitrin görseli

    [Fact]
    public async Task Slide_focus_posted_from_the_admin_form_is_saved_and_rendered_on_the_home_page()
    {
        await ResetSlidesAsync();
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/homeslides/create");

        using var save = await PostMultipartAsync(admin, "/admin/homeslides/save", token, SlideFields("a", "20", "80"), withFile: true);

        Assert.Equal(HttpStatusCode.Redirect, save.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var slide = Assert.Single(await scope.ServiceProvider.GetRequiredService<AppDbContext>().HomeSlides.AsNoTracking().ToListAsync());
        Assert.Equal(20, slide.FocusX);
        Assert.Equal(80, slide.FocusY);
        var home = await GetHtmlAsync(factory.CreateBrowser(), "/en");
        Assert.Matches(@"<img[^>]*class=""[^""]*has-focus fx-20 fy-80[^""]*""", home);
        Assert.DoesNotContain(" style=\"", home, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", home, StringComparison.Ordinal);
        await ResetSlidesAsync();
    }

    [Fact]
    public async Task Slide_focus_without_a_value_is_centered_and_out_of_range_values_are_clamped()
    {
        await ResetSlidesAsync();
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/homeslides/create");

        using var plain = await PostMultipartAsync(admin, "/admin/homeslides/save", token, SlideFields("plain", null, null), withFile: true);
        using var wild = await PostMultipartAsync(admin, "/admin/homeslides/save", token, SlideFields("wild", "-30", "500"), withFile: true);

        Assert.Equal(HttpStatusCode.Redirect, plain.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, wild.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var slides = await scope.ServiceProvider.GetRequiredService<AppDbContext>().HomeSlides.AsNoTracking().OrderBy(s => s.Id).ToListAsync();
        Assert.Equal((50, 50), (slides[0].FocusX, slides[0].FocusY));
        Assert.Equal((0, 100), (slides[1].FocusX, slides[1].FocusY));
        await ResetSlidesAsync();
    }

    [Fact]
    public async Task Slide_edit_page_shows_the_picker_with_the_saved_focus_in_hidden_fields()
    {
        await ResetSlidesAsync();
        var input = new HomeSlideInput { TitleEn = "Edit EN", TitleTr = "Düzenle TR", Link = SlideLink.AllProducts, FocusX = 20, FocusY = 80 };
        int id;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await using var png = new MemoryStream(MultipartForms.PixelPng());
            var created = await scope.ServiceProvider.GetRequiredService<IHomeSlideService>().CreateAsync(input, png, "pixel.png");
            Assert.True(created.Succeeded, string.Join(" | ", created.Errors.Values));
            id = created.Id!.Value;
        }

        var html = await GetHtmlAsync(await LoggedInAsync(), $"/admin/homeslides/edit/{id}");

        Assert.Contains("data-focus-picker", html, StringComparison.Ordinal);
        Assert.Matches(@"name=""FocusX"" value=""20""", html);
        Assert.Matches(@"name=""FocusY"" value=""80""", html);
        Assert.Contains("data-focus-file", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);
        await ResetSlidesAsync();
    }

    [Fact]
    public async Task Editing_a_slide_without_a_new_photo_changes_the_focus_but_a_new_photo_resets_it()
    {
        await ResetSlidesAsync();
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/homeslides/create");
        using (var created = await PostMultipartAsync(admin, "/admin/homeslides/save", token, SlideFields("e", "20", "80"), withFile: true))
        {
            Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        }

        int id;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            id = await scope.ServiceProvider.GetRequiredService<AppDbContext>().HomeSlides.Select(s => s.Id).SingleAsync();
        }

        using (var moved = await PostMultipartAsync(admin, $"/admin/homeslides/save?id={id}", token, SlideFields("e", "65", "35"), withFile: false))
        {
            Assert.Equal(HttpStatusCode.Redirect, moved.StatusCode);
        }

        var home = await GetHtmlAsync(factory.CreateBrowser(), "/en");
        Assert.Matches(@"<img[^>]*class=""[^""]*fx-65 fy-35", home);

        using (var replaced = await PostMultipartAsync(admin, $"/admin/homeslides/save?id={id}", token, SlideFields("e", null, null), withFile: true))
        {
            Assert.Equal(HttpStatusCode.Redirect, replaced.StatusCode);
        }

        var after = await GetHtmlAsync(factory.CreateBrowser(), "/en");
        Assert.Matches(@"<img[^>]*class=""[^""]*fx-50 fy-50", after);
        await ResetSlidesAsync();
    }

    [Fact]
    public async Task Slide_save_needs_a_login_and_an_antiforgery_token()
    {
        await ResetSlidesAsync();
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/homeslides/create");

        using var anonymous = await PostMultipartAsync(factory.CreateBrowser(), "/admin/homeslides/save", token, SlideFields("x", "20", "80"), withFile: true);
        using var noToken = await PostMultipartAsync(admin, "/admin/homeslides/save", string.Empty, SlideFields("y", "20", "80"), withFile: true);

        Assert.NotEqual(HttpStatusCode.OK, anonymous.StatusCode);
        Assert.NotEqual(HttpStatusCode.Redirect, noToken.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<AppDbContext>().HomeSlides.AsNoTracking().ToListAsync());
    }

    // ---- Hakkımızda fotoğrafı

    [Fact]
    public async Task About_focus_without_a_file_updates_the_existing_photo_and_the_page_renders_it()
    {
        await PrepareAboutAsync(withPhoto: true);
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/sitecontent");

        using var response = await PostMultipartAsync(admin, "/admin/sitecontent/uploadimage", token,
            new() { ["version"] = await VersionAsync(), ["focusX"] = "30", ["focusY"] = "70" }, withFile: false);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var profile = await ProfileAsync();
        Assert.Equal(30, profile.AboutFocusX);
        Assert.Equal(70, profile.AboutFocusY);
        Assert.NotNull(profile.AboutImageUrl);
        var about = await GetHtmlAsync(factory.CreateBrowser(), "/tr/hakkimizda");
        Assert.Matches(@"<img[^>]*class=""[^""]*has-focus fx-30 fy-70", about);
        Assert.DoesNotContain(" style=\"", about, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", about, StringComparison.Ordinal);
    }

    [Fact]
    public async Task About_upload_with_a_file_saves_the_posted_focus_and_without_focus_centers_it()
    {
        await PrepareAboutAsync(withPhoto: false);
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/sitecontent");

        using (var first = await PostMultipartAsync(admin, "/admin/sitecontent/uploadimage", token,
            new() { ["version"] = await VersionAsync(), ["focusX"] = "15", ["focusY"] = "85" }, withFile: true))
        {
            Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        }

        var profile = await ProfileAsync();
        Assert.Equal((15, 85), (profile.AboutFocusX, profile.AboutFocusY));
        var about = await GetHtmlAsync(factory.CreateBrowser(), "/tr/hakkimizda");
        Assert.Matches(@"<img[^>]*class=""[^""]*has-focus fx-15 fy-85", about);

        using (var second = await PostMultipartAsync(admin, "/admin/sitecontent/uploadimage", token,
            new() { ["version"] = profile.Version }, withFile: true))
        {
            Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);
        }

        var centered = await ProfileAsync();
        Assert.Equal((50, 50), (centered.AboutFocusX, centered.AboutFocusY));
        Assert.Matches(@"<img[^>]*class=""[^""]*fx-50 fy-50", await GetHtmlAsync(factory.CreateBrowser(), "/en/about"));
    }

    [Fact]
    public async Task About_post_without_a_file_and_without_focus_still_asks_for_an_image()
    {
        await PrepareAboutAsync(withPhoto: true);
        var before = await ProfileAsync();
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/sitecontent");

        using var none = await PostMultipartAsync(admin, "/admin/sitecontent/uploadimage", token, new() { ["version"] = before.Version }, withFile: false);
        using var half = await PostMultipartAsync(admin, "/admin/sitecontent/uploadimage", token, new() { ["version"] = before.Version, ["focusX"] = "10" }, withFile: false);

        foreach (var response in new[] { none, half })
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Bir görsel dosyası seçin.", await ReadHtmlAsync(response), StringComparison.Ordinal);
        }

        var after = await ProfileAsync();
        Assert.Equal((before.AboutFocusX, before.AboutFocusY), (after.AboutFocusX, after.AboutFocusY));
    }

    [Fact]
    public async Task About_focus_save_rejects_stale_forms_anonymous_users_and_missing_tokens()
    {
        await PrepareAboutAsync(withPhoto: true);
        var admin = await LoggedInAsync();
        var token = await Forms.GetAntiforgeryTokenAsync(admin, "/admin/sitecontent");
        var version = await VersionAsync();
        var fields = new Dictionary<string, string> { ["version"] = version, ["focusX"] = "5", ["focusY"] = "5" };

        using var anonymous = await PostMultipartAsync(factory.CreateBrowser(), "/admin/sitecontent/uploadimage", token, fields, withFile: false);
        using var noToken = await PostMultipartAsync(admin, "/admin/sitecontent/uploadimage", string.Empty, fields, withFile: false);
        using var stale = await PostMultipartAsync(admin, "/admin/sitecontent/uploadimage", token,
            new() { ["version"] = "AAAAAAAAAAA=", ["focusX"] = "5", ["focusY"] = "5" }, withFile: false);

        Assert.NotEqual(HttpStatusCode.OK, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.NotEqual(HttpStatusCode.Redirect, stale.StatusCode);
        var after = await ProfileAsync();
        Assert.NotEqual((5, 5), (after.AboutFocusX, after.AboutFocusY));
    }

    [Fact]
    public async Task About_admin_section_shows_the_picker_with_the_saved_focus()
    {
        await PrepareAboutAsync(withPhoto: true);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            Assert.True((await scope.ServiceProvider.GetRequiredService<ISiteContentService>().SetAboutFocusAsync(30, 70, await VersionAsync())).Succeeded);
        }

        var html = await GetHtmlAsync(await LoggedInAsync(), "/admin/sitecontent");

        Assert.Contains("data-focus-picker", html, StringComparison.Ordinal);
        Assert.Matches(@"name=""FocusX"" value=""30""", html);
        Assert.Matches(@"name=""FocusY"" value=""70""", html);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onclick=", html, StringComparison.Ordinal);
    }
}
