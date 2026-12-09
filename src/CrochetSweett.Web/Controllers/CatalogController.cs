using System.Globalization;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Pricing;
using CrochetSweett.Web.Seo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>Kategori sayfası modeli: kategori + o kategorideki yayındaki ürün kartları.</summary>
public sealed record CategoryPageModel(CategoryView Category, IReadOnlyList<ProductCard> Products);

/// <summary>Fiyat parçası (_Price) modeli. CompareAt sadece seçim taban fiyatı değiştirmediğinde dolu gelir.</summary>
public sealed record PriceModel(Money Price, Money? CompareAt);

/// <summary>Vitrin kataloğu. Adresler dile göre: /en/c/bags, /tr/c/cantalar, /en/p/sunburst-bag, /tr/p/gunes-canta.</summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}")]
public sealed class CatalogController(
    ICategoryCatalog categories,
    IProductCatalog products,
    ICurrencyContext currencies,
    IStringLocalizer<SharedResource> localizer) : Controller
{
    private const int DescriptionLength = 155;

    /// <summary>"Tüm ürünler": /en/shop, /tr/shop.</summary>
    [HttpGet("shop")]
    public async Task<IActionResult> All(CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        ViewData["Title"] = localizer["Shop.Title"].Value;
        ViewData["Description"] = localizer["Shop.Lead"].Value;
        ViewData["NavShopAll"] = true;
        ViewData["HeaderRule"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(All), new { culture = OtherCulture(culture) });
        ViewData["Canonical"] = HttpContext.Absolute(Url.Action(nameof(All), new { culture }));

        var cards = await products.ListAllAsync(culture, currencies.Current, cancellationToken);
        return View(cards);
    }

    [HttpGet("c/{slug}")]
    public async Task<IActionResult> Category(string slug, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var category = await categories.FindBySlugAsync(culture, slug, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        var otherCulture = OtherCulture(culture);
        ViewData["Title"] = category.Name;
        ViewData["CategorySlug"] = category.Slug;
        ViewData["HeaderRule"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Category), new { culture = otherCulture, slug = category.AlternateSlug });
        ViewData["Canonical"] = HttpContext.Absolute(Url.Action(nameof(Category), new { culture, slug = category.Slug }));

        var cards = await products.ListByCategoryAsync(culture, category.Id, currencies.Current, cancellationToken);
        return View(new CategoryPageModel(category, cards));
    }

    [HttpGet("p/{slug}")]
    public async Task<IActionResult> Product(string slug, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var currency = currencies.Current;
        var product = await products.FindBySlugAsync(culture, slug, currency, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        ViewData["Title"] = product.Name;
        ViewData["Description"] = Summarize(product.Description);
        ViewData["CategorySlug"] = product.Category.Slug;
        ViewData["HeaderRule"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Product), new { culture = OtherCulture(culture), slug = product.AlternateSlug });
        ViewData["Canonical"] = HttpContext.Absolute(Url.Action(nameof(Product), new { culture, slug = product.Slug }));
        ViewData["OgType"] = "product";
        if (product.Images.Count > 0)
        {
            ViewData["OgImage"] = HttpContext.Absolute(product.Images[0].Url);
        }

        // Sayfa, zorunlu gruplarda ilk aktif değer seçili açılır; fiyat da buna göre başlar.
        var defaults = product.Options
            .Where(g => g.IsRequired)
            .Select(g => g.Values.FirstOrDefault(v => v.IsAvailable)?.Id)
            .OfType<int>()
            .ToList();
        var quote = await products.QuoteAsync(product.Id, currency, defaults, cancellationToken);
        ViewData["InitialPrice"] = BuildPriceModel(product, quote);

        return View(product);
    }

    /// <summary>htmx: seçenekler değişince fiyat parçasını yeniler. Geçersiz/eksik seçimde taban fiyat.</summary>
    [HttpGet("p/{slug}/price")]
    public async Task<IActionResult> Price(string slug, string[]? v, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var currency = currencies.Current;
        var product = await products.FindBySlugAsync(culture, slug, currency, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        // Boş değer ("Yok" seçeneği) atlanır; sayı olmayan değer seçimi geçersiz kılar.
        var ids = new List<int>();
        var valid = true;
        // Sayfadaki radyo düğmeleri grup başına ayrı ad taşır (g{grupId}); aksi halde tarayıcı farklı gruplardaki
        // radyoları tek grup sayıp birbirinin seçimini siler. Doğrudan ?v=..&v=.. de kabul edilir.
        var grouped = Request.Query
            .Where(q => IsGroupKey(q.Key))
            .SelectMany(q => q.Value.Select(x => x ?? string.Empty));
        foreach (var raw in (v ?? []).Concat(grouped))
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                ids.Add(id);
            }
            else
            {
                valid = false;
            }
        }

        var quote = valid ? await products.QuoteAsync(product.Id, currency, ids, cancellationToken) : null;
        return PartialView("_Price", BuildPriceModel(product, quote));
    }

    private static PriceModel BuildPriceModel(ProductDetail product, Money? quote)
    {
        if (quote is not { } price || price == product.Price)
        {
            return new PriceModel(product.Price, product.CompareAtPrice);
        }

        return new PriceModel(price, null);
    }

    private static bool IsGroupKey(string key) =>
        key.Length > 1 && key[0] == 'g' && key.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;

    private static string OtherCulture(string culture) =>
        culture == SiteCultures.Turkish ? SiteCultures.English : SiteCultures.Turkish;

    private static string Summarize(string text)
    {
        var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= DescriptionLength ? flat : flat[..DescriptionLength].TrimEnd() + "…";
    }
}
