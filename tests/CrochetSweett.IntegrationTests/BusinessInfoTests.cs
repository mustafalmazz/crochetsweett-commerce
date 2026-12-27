using System.Net;
using System.Text.RegularExpressions;
using CrochetSweett.Application.Content;
using CrochetSweett.Domain.Content;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>İşletme bilgileri panelde bir kez yazılır; iletişim sayfası ve yasal metinler kendiliğinden dolar.</summary>
public sealed class BusinessInfoTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Written_once_in_the_panel_it_fills_the_contact_page_and_the_legal_texts()
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var legal = scope.ServiceProvider.GetRequiredService<ILegalContentService>();
            Assert.True((await legal.SaveAsync(LegalDocumentKind.DistanceSales, "Satıcı: {{SATICI_ADI}}, {{SITE_ADRESI}}", "Seller: {{SATICI_ADI}}. {{IADE_KARGO_KOSULU_EN}}", null)).Succeeded);
        }

        var admin = await NotificationProbe.AdminAsync(factory);
        var visitor = factory.CreateBrowser();
        Assert.Contains("Seller: (to be added)", await ShopClient.GetHtmlAsync(visitor, "/en/legal/distance-sales-agreement"), StringComparison.Ordinal);
        Assert.DoesNotContain("Business details", await ShopClient.GetHtmlAsync(visitor, "/en/contact"), StringComparison.Ordinal);
        Assert.Contains("Eksik: ad soyad ya da unvan, iade kargo firması, KEP adresi", await ShopClient.GetHtmlAsync(admin, "/admin"), StringComparison.Ordinal);

        // Hatalı numara: kaydedilmez, yazılanlar durur.
        using (var wrong = await SaveAsync(admin, "12"))
        {
            var html = await ShopClient.ReadHtmlAsync(wrong);
            Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
            Assert.Contains("Vergi numarası 10 haneli olmalı", html, StringComparison.Ordinal);
            Assert.Contains("value=\"Deniz Örnek\"", html, StringComparison.Ordinal);
        }

        using (var saved = await SaveAsync(admin, "1234567890"))
        {
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        }

        var contact = await ShopClient.GetHtmlAsync(visitor, "/en/contact");
        Assert.Contains("Business details", contact, StringComparison.Ordinal);
        Assert.Contains("Deneme / 1234567890", contact, StringComparison.Ordinal);
        Assert.DoesNotContain("MERSIS", contact, StringComparison.Ordinal);
        Assert.Contains("Satıcı: Deniz Örnek, localhost", await ShopClient.GetHtmlAsync(visitor, "/tr/legal/mesafeli-satis-sozlesmesi"), StringComparison.Ordinal);
        Assert.Contains("send the product with Örnek Kargo; the seller pays", await ShopClient.GetHtmlAsync(visitor, "/en/legal/distance-sales-agreement"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/favicon.ico")]
    [InlineData("/favicon.svg")]
    [InlineData("/apple-touch-icon.png")]
    [InlineData("/site.webmanifest")]
    public async Task Site_icon_files_are_served(string path)
    {
        using var response = await factory.CreateBrowser().GetAsync(path);
        Assert.Equal(path == "/" ? HttpStatusCode.Redirect : HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Home_page_title_describes_the_shop()
    {
        var html = await ShopClient.GetHtmlAsync(factory.CreateBrowser(), "/tr");
        var title = Regex.Match(html, "<title>(.*?)</title>", RegexOptions.Singleline, TimeSpan.FromSeconds(5)).Groups[1].Value.Trim();
        Assert.True(title.Length > "CrochetSweett".Length + 5, title);
    }

    [Theory]
    [InlineData("DE", "", HttpStatusCode.OK)]
    [InlineData("DE", "10117", HttpStatusCode.Redirect)]
    [InlineData("AE", "", HttpStatusCode.Redirect)] // posta kodu kullanmayan ülke
    public async Task Postal_code_is_required_only_where_the_carrier_needs_it(string country, string postalCode, HttpStatusCode expected)
    {
        var seed = await StorefrontSeed.ProductAsync(factory);
        var client = factory.CreateBrowser();
        await ShopClient.AddToCartAsync(client, seed);
        var form = new Dictionary<string, string>(PaymentFlowClient.GermanAddress) { ["Form.CountryCode"] = country, ["Form.PostalCode"] = postalCode };

        using var response = await ShopClient.PostAsync(client, "/en/checkout", await Forms.GetAntiforgeryTokenAsync(client, "/en/checkout"), form);

        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> SaveAsync(HttpClient admin, string taxNumber)
    {
        var page = await admin.GetStringAsync("/admin/sitecontent");
        var version = Regex.Match(page, "name=\"version\" value=\"([^\"]*)\"", RegexOptions.None, TimeSpan.FromSeconds(5)).Groups[1].Value;
        return await ShopClient.PostAsync(admin, "/admin/sitecontent/business", await Forms.GetAntiforgeryTokenAsync(admin, "/admin/sitecontent"), new()
        {
            ["version"] = WebUtility.HtmlDecode(version),
            ["LegalName"] = "Deniz Örnek",
            ["TaxOffice"] = "Deneme",
            ["TaxNumber"] = taxNumber,
            ["Address"] = "Örnek Mah. 1. Sokak No: 2",
            ["Phone"] = "0532 000 00 00",
            ["ReturnCarrier"] = "Örnek Kargo",
        });
    }
}
