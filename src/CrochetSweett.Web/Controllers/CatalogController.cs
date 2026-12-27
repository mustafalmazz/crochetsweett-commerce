using System.Globalization;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Content;
using CrochetSweett.Application.Engagement;
using CrochetSweett.Domain.Common;
using CrochetSweett.Web.Catalog;
using CrochetSweett.Web.Localization;
using CrochetSweett.Web.Pricing;
using CrochetSweett.Web.Seo;
using CrochetSweett.Web.Shopping;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace CrochetSweett.Web.Controllers;

/// <summary>Kategori sayfası modeli: kategori + o kategorideki yayındaki ürün kartları.</summary>
public sealed record CategoryPageModel(CategoryView Category, ListingModel Listing);

/// <summary>Arama sayfası ve öneri listesi modeli.</summary>
public sealed record SearchPageModel(string Query, IReadOnlyList<ProductCard> Products);

/// <summary>Fiyat parçası (_Price) modeli. CompareAt sadece seçim taban fiyatı değiştirmediğinde dolu gelir.</summary>
public sealed record PriceModel(Money Price, Money? CompareAt);

/// <summary>Vitrin kataloğu. Adresler dile göre: /en/c/bags, /tr/c/cantalar, /en/p/sunburst-bag, /tr/p/gunes-canta.</summary>
[Route("{" + SiteCultures.RouteKey + ":" + SiteCultures.RouteConstraint + "}")]
public sealed class CatalogController(
    ICategoryCatalog categories,
    IProductCatalog products,
    IMarketContext markets,
    IReviewService reviews,
    ISiteContentService content,
    IStringLocalizer<SharedResource> localizer) : Controller
{
    private const int DescriptionLength = 155;
    private const int RelatedCount = 4;
    private const int SearchPageSize = 48;
    private const int SuggestSize = 6;

    /// <summary>"Tüm ürünler": /en/shop, /tr/shop.</summary>
    [HttpGet("shop")]
    public async Task<IActionResult> All(string? sort, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        ViewData["Title"] = localizer["Shop.Title"].Value;
        ViewData["Description"] = localizer["Shop.Description"].Value;
        ViewData["NavShopAll"] = true;
        ViewData["HeaderRule"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(All), new { culture = OtherCulture(culture) });
        ViewData["Canonical"] = HttpContext.Absolute(Url.Action(nameof(All), new { culture }));

        var order = ProductListing.Parse(sort);
        var cards = await products.ListAllAsync(culture, (await markets.GetAsync(cancellationToken)).Market, cancellationToken);
        var visible = await categories.ListVisibleAsync(culture, cancellationToken);
        SetShareImage(cards);
        return View(new ListingModel(ProductListing.Apply(cards, order), order, visible, null));
    }

    /// <summary>Arama sonuçları: /en/search?q=, /tr/search?q= (dizine eklenmez).</summary>
    [HttpGet("search")]
    public async Task<IActionResult> Search(string? q, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var query = Clean(q);
        ViewData["Title"] = query.Length == 0 ? localizer["Search.Title"].Value : localizer["Search.ResultsFor", query].Value;
        ViewData["NoIndex"] = true;
        ViewData["HeaderRule"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Search), new { culture = OtherCulture(culture), q = query.Length == 0 ? null : query });

        var cards = await products.SearchAsync(culture, query, (await markets.GetAsync(cancellationToken)).Market, SearchPageSize, cancellationToken);
        return View(new SearchPageModel(query, cards));
    }

    /// <summary>Başlıktaki arama kutusunun anlık önerileri (htmx parçası).</summary>
    [HttpGet("search/suggest")]
    public async Task<IActionResult> Suggest(string? q, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var query = Clean(q);
        var cards = await products.SearchAsync(culture, query, (await markets.GetAsync(cancellationToken)).Market, SuggestSize, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return PartialView("_SearchSuggest", new SearchPageModel(query, cards));
    }

    [HttpGet("c/{slug}")]
    public async Task<IActionResult> Category(string slug, string? sort, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var category = await categories.FindBySlugAsync(culture, slug, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        var otherCulture = OtherCulture(culture);
        ViewData["Title"] = category.Name;
        ViewData["Description"] = localizer["Listing.CategoryDescription", category.Name].Value;
        ViewData["CategorySlug"] = category.Slug;
        ViewData["HeaderRule"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Category), new { culture = otherCulture, slug = category.AlternateSlug });
        ViewData["Canonical"] = HttpContext.Absolute(Url.Action(nameof(Category), new { culture, slug = category.Slug }));

        var order = ProductListing.Parse(sort);
        var cards = await products.ListByCategoryAsync(culture, category.Id, (await markets.GetAsync(cancellationToken)).Market, cancellationToken);
        var visible = await categories.ListVisibleAsync(culture, cancellationToken);
        SetShareImage(cards);
        return View(new CategoryPageModel(category, new ListingModel(ProductListing.Apply(cards, order), order, visible, category.Slug)));
    }

    /// <summary>Paylaşım önizlemesi (og:image): listedeki ilk fotoğraflı ürün (öne çıkanlar önde gelir).</summary>
    private void SetShareImage(IReadOnlyList<ProductCard> cards)
    {
        if (cards.FirstOrDefault(c => c.Cover is not null)?.Cover is { } cover)
        {
            ViewData["OgImage"] = HttpContext.Absolute(cover.Url);
        }
    }

    [HttpGet("p/{slug}")]
    public async Task<IActionResult> Product(string slug, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var market = (await markets.GetAsync(cancellationToken)).Market;
        var product = await products.FindBySlugAsync(culture, slug, market, cancellationToken);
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
        var quote = await products.QuoteAsync(product.Id, market, defaults, cancellationToken);
        ViewData["InitialPrice"] = BuildPriceModel(product, quote);
        ViewData["Reviews"] = await reviews.ListForProductAsync(product.Id, cancellationToken);
        ViewData["Related"] = await products.ListRelatedAsync(culture, product.Id, product.Category.Id, market, RelatedCount, cancellationToken);
        ViewData["Site"] = await content.GetSiteInfoAsync(cancellationToken);

        return View(product);
    }

    /// <summary>htmx: seçenekler değişince fiyat parçasını yeniler. Geçersiz/eksik seçimde taban fiyat.</summary>
    [HttpGet("p/{slug}/price")]
    public async Task<IActionResult> Price(string slug, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var market = (await markets.GetAsync(cancellationToken)).Market;
        var product = await products.FindBySlugAsync(culture, slug, market, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        var ids = OptionSelection.Parse(Request.Query);
        var quote = ids is not null ? await products.QuoteAsync(product.Id, market, ids, cancellationToken) : null;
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


    private static string Clean(string? query)
    {
        var text = (query ?? string.Empty).Trim();
        return text.Length > SearchText.MaxQueryLength ? text[..SearchText.MaxQueryLength] : text;
    }

    private static string OtherCulture(string culture) =>
        culture == SiteCultures.Turkish ? SiteCultures.English : SiteCultures.Turkish;

    private static string Summarize(string text)
    {
        var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= DescriptionLength ? flat : flat[..DescriptionLength].TrimEnd() + "…";
    }
}
