using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Common;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Web.Controllers;
using CrochetSweett.Web.Localization;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Areas.Admin.Controllers;

/// <summary>
/// Ürün yönetimi. Kalıp CategoriesController ile aynı (servis → Apply → Flash + PRG), fark: düzenleme sayfası tek sayfada
/// birden çok formdur ve her form ürünün güncel Version'ını gönderir. Başarısız POST'ta sayfa yeniden yüklenir;
/// Bilgiler/Fiyatlar formlarında kullanıcının girdiği değerler korunur (çakışma hariç: güncel veri gösterilir).
/// </summary>
public sealed class ProductsController(IProductAdminService products, ICategoryAdminService categories) : AdminControllerBase
{
    private const int MaxImageBytes = 16 * 1024 * 1024;

    [HttpGet]
    public async Task<IActionResult> Index(int? categoryId, ProductStatus? status, string? query, CancellationToken cancellationToken)
    {
        var text = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        if (text is { Length: > ProductListFilter.MaxQueryLength })
        {
            text = text[..ProductListFilter.MaxQueryLength];
        }

        var items = await products.ListAsync(new ProductListFilter(categoryId, status, text), cancellationToken);
        return View(new ProductIndexPage
        {
            Items = items,
            Categories = await categories.ListAsync(cancellationToken),
            CategoryId = categoryId,
            Status = status,
            Query = text,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Duplicate(int id, CancellationToken cancellationToken)
    {
        var result = await products.DuplicateAsync(id, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            return await EditPageAsync(id, null, null, cancellationToken); // hata kaynak ürünün sayfasında gösterilir
        }

        Flash("Kopya oluşturuldu. Fotoğrafları ekleyip yayınlayın.");
        return RedirectToAction(nameof(Edit), new { id = result.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken cancellationToken) =>
        View(new ProductCreatePage { Input = new ProductCreateInput(), Categories = await categories.ListAsync(cancellationToken) });

    [HttpPost]
    public async Task<IActionResult> Create(ProductCreateInput input, CancellationToken cancellationToken)
    {
        var result = ModelState.IsValid ? await products.CreateDraftAsync(input, cancellationToken) : null;
        if (result is null || !Apply(result))
        {
            return View(new ProductCreatePage { Input = input, Categories = await categories.ListAsync(cancellationToken) });
        }

        Flash("Taslak oluşturuldu. Şimdi fiyat, görsel ve açıklamayı tamamlayın.");
        return RedirectToAction(nameof(Edit), new { id = result.Id });
    }

    [HttpGet]
    public Task<IActionResult> Edit(int id, CancellationToken cancellationToken) => EditPageAsync(id, null, null, cancellationToken);

    /// <summary>
    /// Ürünü (taslak da olsa) vitrin görünümüyle gösterir: /admin/products/preview/5?lang=en.
    /// View'ın dili <see cref="PreviewCultureAttribute"/> ile ayarlanır.
    /// </summary>
    [HttpGet]
    [PreviewCulture]
    public async Task<IActionResult> Preview(int id, string? lang, [FromServices] IProductCatalog catalog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var english = PreviewCultureAttribute.IsEnglish(lang);
        var culture = english ? SiteCultures.English : SiteCultures.Turkish;
        var preview = await catalog.FindForPreviewAsync(id, culture, english ? Currency.USD : Currency.TRY, cancellationToken);
        if (preview is null)
        {
            return NotFound();
        }

        var detail = preview.Detail;
        ViewData["Title"] = string.IsNullOrWhiteSpace(detail.Name) ? "Önizleme" : detail.Name;
        ViewData["Preview"] = true;
        ViewData["PreviewNoPrice"] = !preview.HasPrice;
        ViewData["NoIndex"] = true;
        ViewData["HeaderRule"] = true;
        ViewData["AlternateUrl"] = Url.Action(nameof(Preview), new { id, lang = english ? SiteCultures.Turkish : SiteCultures.English });
        ViewData["InitialPrice"] = new PriceModel(detail.Price, detail.CompareAtPrice);
        Response.Headers.CacheControl = "no-store";
        return View("~/Views/Catalog/Product.cshtml", detail);
    }

    [HttpPost]
    public Task<IActionResult> Details(int id, ProductDetailsInput input, CancellationToken cancellationToken) =>
        RunAsync(id, "Bilgiler kaydedildi.", () => products.UpdateDetailsAsync(id, input, cancellationToken), cancellationToken, details: input);

    [HttpPost]
    public Task<IActionResult> Prices(int id, ProductPricesInput input, CancellationToken cancellationToken) =>
        RunAsync(id, "Fiyatlar kaydedildi.", () => products.SetPricesAsync(id, input, cancellationToken), cancellationToken, prices: input.Prices);

    [HttpPost]
    public Task<IActionResult> Status(int id, ProductStatusChange change, string? version, CancellationToken cancellationToken)
    {
        var message = change switch
        {
            ProductStatusChange.Publish => "Ürün yayınlandı.",
            ProductStatusChange.Unpublish => "Ürün yayından kaldırıldı (taslak).",
            _ => "Ürün arşivlendi.",
        };
        return RunAsync(id, message, () => products.ChangeStatusAsync(id, change, version ?? string.Empty, cancellationToken), cancellationToken);
    }

    // ---- Görseller

    [HttpPost]
    [RequestSizeLimit(MaxImageBytes)]
    public async Task<IActionResult> UploadImage(int id, string? version, IFormFile? image, CancellationToken cancellationToken)
    {
        if (image is null || image.Length == 0)
        {
            ModelState.AddModelError("Image", "Bir görsel dosyası seçin.");
            return await EditPageAsync(id, null, null, cancellationToken);
        }

        return await RunAsync(
            id,
            "Görsel eklendi.",
            async () =>
            {
                await using var stream = image.OpenReadStream();
                return await products.AddImageAsync(id, stream, image.FileName, version ?? string.Empty, cancellationToken);
            },
            cancellationToken);
    }

    [HttpPost]
    public Task<IActionResult> ImageAlt(int id, int imageId, ImageAltInput input, CancellationToken cancellationToken) =>
        RunAsync(id, "Alt metin kaydedildi.", () => products.UpdateImageAltAsync(id, imageId, input, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> RemoveImage(int id, int imageId, string? version, CancellationToken cancellationToken) =>
        RunAsync(id, "Görsel silindi.", () => products.RemoveImageAsync(id, imageId, version ?? string.Empty, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> MoveImage(int id, int imageId, MoveDirection direction, string? version, CancellationToken cancellationToken) =>
        RunAsync(id, "Görsel sırası değişti.", () => products.MoveImageAsync(id, imageId, direction, version ?? string.Empty, cancellationToken), cancellationToken);

    // ---- Seçenekler

    [HttpPost]
    public Task<IActionResult> AddGroup(int id, OptionGroupInput input, CancellationToken cancellationToken) =>
        RunAsync(id, "Seçenek grubu eklendi.", () => products.AddOptionGroupAsync(id, input, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> UpdateGroup(int id, int groupId, OptionGroupInput input, CancellationToken cancellationToken) =>
        RunAsync(id, "Seçenek grubu kaydedildi.", () => products.UpdateOptionGroupAsync(id, groupId, input, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> RemoveGroup(int id, int groupId, string? version, CancellationToken cancellationToken) =>
        RunAsync(id, "Seçenek grubu silindi.", () => products.RemoveOptionGroupAsync(id, groupId, version ?? string.Empty, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> AddValue(int id, int groupId, OptionValueInput input, CancellationToken cancellationToken) =>
        RunAsync(id, "Seçenek değeri eklendi.", () => products.AddOptionValueAsync(id, groupId, input, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> UpdateValue(int id, int groupId, int valueId, OptionValueInput input, CancellationToken cancellationToken) =>
        RunAsync(id, "Seçenek değeri kaydedildi.", () => products.UpdateOptionValueAsync(id, groupId, valueId, input, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> RemoveValue(int id, int groupId, int valueId, string? version, CancellationToken cancellationToken) =>
        RunAsync(id, "Seçenek değeri silindi.", () => products.RemoveOptionValueAsync(id, groupId, valueId, version ?? string.Empty, cancellationToken), cancellationToken);

    // ---- Yardımcılar

    /// <summary>
    /// Ortak POST akışı: bağlama hatası varsa sayfayı yeniden gösterir; yoksa servisi çağırır, başarılıysa Flash + PRG.
    /// Çakışmada kullanıcının girdisi değil güncel veri gösterilir (başkasının değişikliği sessizce ezilmesin).
    /// </summary>
    private async Task<IActionResult> RunAsync(
        int id,
        string successMessage,
        Func<Task<OperationResult>> operation,
        CancellationToken cancellationToken,
        ProductDetailsInput? details = null,
        IReadOnlyList<PriceInput>? prices = null)
    {
        if (!ModelState.IsValid)
        {
            return await EditPageAsync(id, details, prices, cancellationToken);
        }

        var result = await operation();
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (Apply(result))
        {
            Flash(successMessage);
            return RedirectToAction(nameof(Edit), new { id });
        }

        if (result.IsConcurrencyConflict)
        {
            // Güncel veri gösterilir; eski girdiyi geri yazan ModelState değerleri temizlenir (form geneli hata kalır).
            foreach (var key in ModelState.Keys.Where(k => k.Length > 0).ToList())
            {
                ModelState.Remove(key);
            }

            return await EditPageAsync(id, null, null, cancellationToken);
        }

        return await EditPageAsync(id, details, prices, cancellationToken);
    }

    private async Task<IActionResult> EditPageAsync(int id, ProductDetailsInput? details, IReadOnlyList<PriceInput>? prices, CancellationToken cancellationToken)
    {
        var product = await products.GetAsync(id, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        return View("Edit", new ProductEditPage
        {
            Product = product,
            Categories = await categories.ListAsync(cancellationToken),
            Details = details ?? product.Details,
            Prices = prices ?? [.. product.Prices.Select(p => new PriceInput { Currency = p.Currency, Amount = p.Amount, CompareAtAmount = p.CompareAtAmount })],
        });
    }
}

public sealed class ProductIndexPage
{
    public required IReadOnlyList<ProductListItem> Items { get; init; }

    public required IReadOnlyList<CategoryListItem> Categories { get; init; }

    public int? CategoryId { get; init; }

    public ProductStatus? Status { get; init; }

    public string? Query { get; init; }
}

/// <summary>"Sil" onay kutusu (JS'siz <c>details</c>). Sadece ilgili kimlikler dolu gönderilir.</summary>
public sealed record ConfirmDeleteModel(string Action, int ProductId, string Version, string Label, int? ImageId = null, int? GroupId = null, int? ValueId = null);

public sealed class ProductCreatePage
{
    public required ProductCreateInput Input { get; init; }

    public required IReadOnlyList<CategoryListItem> Categories { get; init; }
}

public sealed class ProductEditPage
{
    public required ProductEditView Product { get; init; }

    public required IReadOnlyList<CategoryListItem> Categories { get; init; }

    /// <summary>Bilgiler formunda gösterilecek değerler (başarısız POST'ta kullanıcının girdisi).</summary>
    public required ProductDetailsInput Details { get; init; }

    /// <summary>Fiyatlar formunda gösterilecek değerler (başarısız POST'ta kullanıcının girdisi).</summary>
    public required IReadOnlyList<PriceInput> Prices { get; init; }
}
