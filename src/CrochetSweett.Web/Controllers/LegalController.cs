using System.Globalization;
using CrochetSweett.Application.Content;
using CrochetSweett.Web.Content;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Seo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>Yasal sayfa modeli: başlık, bu dildeki metin ve son güncelleme.</summary>
public sealed record LegalPageModel(string Title, string Body, DateTimeOffset? UpdatedAt);

/// <summary>Yasal sayfalar: /en/legal/cookie-policy, /tr/legal/cerez-politikasi. Metni satıcı admin'den girer.</summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}/legal")]
public sealed class LegalController(
    ILegalContentService legal,
    ISiteContentService content,
    IStringLocalizer<SharedResource> localizer) : Controller
{
    [HttpGet("{slug}")]
    public async Task<IActionResult> Show(string slug, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var page = LegalPages.Find(culture, slug);
        if (page is null)
        {
            // Başka dilin adresi: doğru adrese kalıcı yönlendirme; hiç tanınmıyorsa 404.
            var other = LegalPages.FindInAnyLanguage(slug);
            return other is null
                ? NotFound()
                : RedirectPermanent(Url.Action(nameof(Show), new { culture, slug = other.SlugIn(culture) })!);
        }

        var turkish = string.Equals(culture, SiteCultures.Turkish, StringComparison.Ordinal);
        var otherCulture = turkish ? SiteCultures.English : SiteCultures.Turkish;
        var document = await legal.GetAsync(page.Kind, cancellationToken);
        var site = await content.GetSiteInfoAsync(cancellationToken);
        var host = new Uri(PublicUrl.BaseUrl(HttpContext)).Authority;
        var body = LegalMarks.Fill(document.BodyIn(turkish), site.Business, site.ContactEmail, host, turkish);

        var title = localizer[page.TitleKey].Value;
        ViewData["Title"] = title;
        ViewData["HeaderRule"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Show), new { culture = otherCulture, slug = page.SlugIn(otherCulture) });
        if (body.Length == 0)
        {
            ViewData["NoIndex"] = true;
        }

        return View(new LegalPageModel(title, body, document.UpdatedAt));
    }
}
