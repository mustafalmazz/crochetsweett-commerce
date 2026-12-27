using System.Globalization;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Content;
using CrochetSweett.Application.Engagement;
using CrochetSweett.Web.Content;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Pricing;
using CrochetSweett.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

public sealed record AboutPageModel(AboutPageView About, SiteInfo Site);

public sealed record FaqPageModel(IReadOnlyList<FaqEntry> Items, SiteInfo Site);

public sealed class ContactPageModel
{
    public ContactInput Form { get; init; } = new();

    public SiteInfo Site { get; init; } = SiteInfo.Empty;

    public bool Sent { get; init; }
}

public sealed class CustomOrderPageModel
{
    public CustomRequestInput Form { get; init; } = new();

    public ProductCard? Inspiration { get; init; }

    public string? InspirationSlug { get; init; }

    public SiteInfo Site { get; init; } = SiteInfo.Empty;

    /// <summary>Gönderildiyse talep numarası.</summary>
    public string? SentNumber { get; init; }
}

/// <summary>
/// Bilgi sayfaları: Hakkımızda, SSS, İletişim, Özel sipariş. Her sayfanın iki dilde ayrı adresi var (bkz. SitePages);
/// yanlış dildeki adres doğru adrese kalıcı yönlenir. Formlar: antiforgery, IP başına istek sınırı ve bot tuzağı (gizli alan).
/// </summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}")]
public sealed class PagesController(
    ISiteContentService content,
    IContactService contact,
    ICustomRequestService customRequests,
    IProductCatalog products,
    IMarketContext markets,
    IStringLocalizer<SharedResource> localizer) : Controller
{
    /// <summary>Gerçek kullanıcının göremediği alan; doluysa gönderen bottur.</summary>
    public const string HoneypotField = "website";

    /// <summary>Favoriler: çerezdeki ürünler, en son eklenen önde. Yayından kalkan ürün listede görünmez.</summary>
    [HttpGet(SitePages.FavoritesEn)]
    [HttpGet(SitePages.FavoritesTr)]
    public async Task<IActionResult> Favorites(CancellationToken cancellationToken)
    {
        if (WrongSlug(SitePage.Favorites) is { } redirect)
        {
            return redirect;
        }

        Prepare(SitePage.Favorites, "Fav.Title", "Fav.Description");
        ViewData["NoIndex"] = true;
        var ids = Catalog.Favorites.Parse(Request.Cookies[Catalog.Favorites.CookieName]);
        if (ids.Count == 0)
        {
            return View(Array.Empty<ProductCard>());
        }

        var all = await products.ListAllAsync(Culture, (await markets.GetAsync(cancellationToken)).Market, cancellationToken);
        var byId = all.ToDictionary(p => p.Id);
        return View(ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList());
    }

    [HttpGet(SitePages.AboutEn)]
    [HttpGet(SitePages.AboutTr)]
    public async Task<IActionResult> About(CancellationToken cancellationToken)
    {
        if (WrongSlug(SitePage.About) is { } redirect)
        {
            return redirect;
        }

        var about = await content.GetAboutAsync(Culture, cancellationToken);
        if (about is null)
        {
            return NotFound();
        }

        Prepare(SitePage.About, "About.Title", "About.Description");
        if (about.ImageUrl is not null)
        {
            ViewData["OgImage"] = Seo.PublicUrl.Absolute(HttpContext, about.ImageUrl);
        }

        return View(new AboutPageModel(about, await content.GetSiteInfoAsync(cancellationToken)));
    }

    [HttpGet(SitePages.FaqEn)]
    [HttpGet(SitePages.FaqTr)]
    public async Task<IActionResult> Faq(CancellationToken cancellationToken)
    {
        if (WrongSlug(SitePage.Faq) is { } redirect)
        {
            return redirect;
        }

        var items = await content.ListFaqAsync(Culture, cancellationToken);
        if (items.Count == 0)
        {
            return NotFound();
        }

        Prepare(SitePage.Faq, "Faq.Title", "Faq.Description");
        return View(new FaqPageModel(items, await content.GetSiteInfoAsync(cancellationToken)));
    }

    [HttpGet(SitePages.ContactEn)]
    [HttpGet(SitePages.ContactTr)]
    public async Task<IActionResult> Contact(bool sent, CancellationToken cancellationToken)
    {
        if (WrongSlug(SitePage.Contact) is { } redirect)
        {
            return redirect;
        }

        Prepare(SitePage.Contact, "Contact.Title", "Contact.Description");
        return View(new ContactPageModel { Site = await content.GetSiteInfoAsync(cancellationToken), Sent = sent });
    }

    [HttpPost(SitePages.ContactEn)]
    [HttpPost(SitePages.ContactTr)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(FormRateLimits.Contact)]
    public async Task<IActionResult> Contact([Bind(Prefix = "Form")] ContactInput form, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        ModelState.Clear();

        if (!IsBot())
        {
            var result = await contact.SubmitAsync(form, Culture, cancellationToken);
            if (!result.Succeeded)
            {
                AddErrors(result);
                Prepare(SitePage.Contact, "Contact.Title", "Contact.Description");
                return View(new ContactPageModel { Form = form, Site = await content.GetSiteInfoAsync(cancellationToken) });
            }
        }

        return Redirect(SitePages.Path(SitePage.Contact, Culture) + "?sent=true");
    }

    [HttpGet(SitePages.CustomOrderEn)]
    [HttpGet(SitePages.CustomOrderTr)]
    public async Task<IActionResult> CustomOrder(string? product, string? number, CancellationToken cancellationToken)
    {
        if (WrongSlug(SitePage.CustomOrder) is { } redirect)
        {
            return redirect;
        }

        Prepare(SitePage.CustomOrder, "Custom.Title", "Custom.Description");
        var inspiration = await FindInspirationAsync(product, cancellationToken);
        var sent = number is not null && number.StartsWith("OS-", StringComparison.Ordinal) && number.Length <= 20 ? number : null;
        if (sent is not null || inspiration is not null)
        {
            ViewData["NoIndex"] = true;
        }

        return View(new CustomOrderPageModel
        {
            Form = new CustomRequestInput { ProductId = inspiration?.Id },
            Inspiration = inspiration,
            InspirationSlug = inspiration is null ? null : product,
            Site = await content.GetSiteInfoAsync(cancellationToken),
            SentNumber = sent,
        });
    }

    [HttpPost(SitePages.CustomOrderEn)]
    [HttpPost(SitePages.CustomOrderTr)]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(FormRateLimits.CustomRequest)]
    [RequestSizeLimit(UploadLimits.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadLimits.MaxRequestBytes)]
    public async Task<IActionResult> CustomOrder(
        [Bind(Prefix = "Form")] CustomRequestInput form,
        string? inspiration,
        List<IFormFile>? photos,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        ModelState.Clear();

        if (IsBot())
        {
            return Redirect(SitePages.Path(SitePage.CustomOrder, Culture) + "?number=OS-0000-00000");
        }

        var files = (photos ?? []).Where(f => f.Length > 0).ToList();
        var uploads = files.Select(f => new UploadFile(f.OpenReadStream(), f.FileName, f.Length)).ToList();
        try
        {
            var result = await customRequests.SubmitAsync(form, uploads, Culture, cancellationToken);
            if (result.Succeeded)
            {
                return Redirect(SitePages.Path(SitePage.CustomOrder, Culture) + "?number=" + Uri.EscapeDataString(result.Number ?? string.Empty));
            }

            AddErrors(result);
        }
        finally
        {
            foreach (var upload in uploads)
            {
                await upload.Content.DisposeAsync();
            }
        }

        Prepare(SitePage.CustomOrder, "Custom.Title", "Custom.Description");
        var product = await FindInspirationAsync(inspiration, cancellationToken);
        return View(new CustomOrderPageModel
        {
            Form = form,
            Inspiration = product,
            InspirationSlug = product is null ? null : inspiration,
            Site = await content.GetSiteInfoAsync(cancellationToken),
        });
    }

    private static string Culture => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    private static string OtherCulture => Culture == SiteCultures.Turkish ? SiteCultures.English : SiteCultures.Turkish;

    private async Task<ProductCard?> FindInspirationAsync(string? slug, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(slug) || slug.Length > 200)
        {
            return null;
        }

        var detail = await products.FindBySlugAsync(Culture, slug, (await markets.GetAsync(cancellationToken)).Market, cancellationToken);
        return detail is null
            ? null
            : new ProductCard(detail.Id, detail.Name, detail.Slug, detail.Price, detail.CompareAtPrice, detail.Images.Count > 0 ? detail.Images[0] : null, detail.ProductionDaysMax);
    }

    private RedirectResult? WrongSlug(SitePage page)
    {
        var expected = SitePages.Path(page, Culture);
        return string.Equals(Request.Path.Value?.TrimEnd('/'), expected, StringComparison.OrdinalIgnoreCase)
            ? null
            : RedirectPermanent(expected + Request.QueryString);
    }

    private void Prepare(SitePage page, string titleKey, string descriptionKey)
    {
        ViewData["Title"] = localizer[titleKey].Value;
        ViewData["Description"] = localizer[descriptionKey].Value;
        ViewData["AlternateUrl"] = SitePages.Path(page, OtherCulture);
        ViewData["Canonical"] = Seo.PublicUrl.Absolute(HttpContext, SitePages.Path(page, Culture));
        ViewData["SitePage"] = page;
    }

    private bool IsBot() => Request.HasFormContentType && !string.IsNullOrEmpty(Request.Form[HoneypotField]);

    private void AddErrors(SubmitResult result)
    {
        foreach (var (field, key) in result.Errors)
        {
            var name = field.Length == 0 ? string.Empty : field == "Photos" ? "photos" : "Form." + field;
            ModelState.AddModelError(name, localizer[key].Value);
        }
    }
}
