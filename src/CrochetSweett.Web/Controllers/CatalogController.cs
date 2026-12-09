using System.Globalization;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Web.Localization;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Controllers;

/// <summary>Vitrin kataloğu. Adresler dile göre: /en/c/bags, /tr/c/cantalar.</summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}")]
public sealed class CatalogController(ICategoryCatalog categories) : Controller
{
    [HttpGet("c/{slug}")]
    public async Task<IActionResult> Category(string slug, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var category = await categories.FindBySlugAsync(culture, slug, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        var otherCulture = culture == SiteCultures.Turkish ? SiteCultures.English : SiteCultures.Turkish;
        ViewData["Title"] = category.Name;
        ViewData["CategorySlug"] = category.Slug;
        ViewData["HeaderRule"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Category), new { culture = otherCulture, slug = category.AlternateSlug });

        // Ürün listesi sonraki adımda (vitrin ürün servisi) eklenecek.
        return View(category);
    }
}
