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
public sealed partial class ProductsController(IProductAdminService products, ICategoryAdminService categories) : AdminControllerBase
{
    private const int MaxImageBytes = 16 * 1024 * 1024;
    private const int MaxQuickBytes = 120 * 1024 * 1024; // hızlı ekleme: birden çok fotoğraf tek istekte

    /// <summary>Hızlı eklemeden sonra düzenleme sayfasında "Taslak kaydedildi" kutusunu açar (TempData).</summary>
    public const string QuickDraftKey = "QuickDraft";

    /// <summary>Hızlı eklemede kaydedilemeyen adımların (ör. yüklenemeyen fotoğraf) özeti (TempData).</summary>
    public const string QuickWarningKey = "QuickWarning";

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

    /// <summary>Ürünü kategorisindeki sırada bir yukarı/aşağı taşır; liste aynı kategori filtresiyle yeniden açılır.</summary>
    [HttpPost]
    public async Task<IActionResult> Move(int id, MoveDirection direction, int? categoryId, CancellationToken cancellationToken)
    {
        var result = await products.MoveProductAsync(id, direction, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        if (!Apply(result))
        {
            TempData[FlashKey] = string.Join(" ", result.Errors.Values);
        }

        return RedirectToAction(nameof(Index), new { categoryId });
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

    // ---- Hızlı ekleme (telefondan: fotoğraf + ad + kategori + dolar fiyatı → taslak; TL/euro kurla hesaplanır)

    [HttpGet]
    public async Task<IActionResult> Quick(CancellationToken cancellationToken) =>
        View(new ProductQuickPage { Input = new ProductQuickInput(), Categories = await categories.ListAsync(cancellationToken) });

    /// <summary>
    /// Tek formdan taslak oluşturur: ürün, açıklama, dolar fiyatı (TL/euro kurla), sonra fotoğraflar sırayla (mevcut AddImageAsync yolu).
    /// Ürün oluştuktan sonraki adımlardan biri başarısız olursa ürün yine kalır; sorun düzenleme sayfasında uyarı olarak gösterilir.
    /// </summary>
    [HttpPost]
    [RequestSizeLimit(MaxQuickBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxQuickBytes)]
    public async Task<IActionResult> Quick(ProductQuickInput input, IFormFileCollection? photos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var files = photos?.Where(f => f.Length > 0).ToList() ?? [];
        var name = input.NameTr?.Trim() ?? string.Empty;

        if (ModelState.TryGetValue(nameof(ProductQuickInput.PriceUsd), out var priceEntry) && priceEntry.Errors.Count > 0)
        {
            priceEntry.Errors.Clear();
            ModelState.AddModelError(nameof(ProductQuickInput.PriceUsd), "Fiyatı rakamla yazın, örneğin 25 ya da 24,50.");
        }
        else if (input.PriceUsd is <= 0)
        {
            ModelState.AddModelError(nameof(ProductQuickInput.PriceUsd), "Fiyat sıfırdan büyük olmalı.");
        }

        if (name.Length == 0)
        {
            ModelState.AddModelError(nameof(ProductQuickInput.NameTr), "Ürünün adını yazın.");
        }

        if (input.CategoryId is not > 0)
        {
            ModelState.Remove(nameof(ProductQuickInput.CategoryId)); // bağlama hatası varsa kendi mesajımız gösterilsin
            ModelState.AddModelError(nameof(ProductQuickInput.CategoryId), "Kategori seçin.");
        }

        if (!ModelState.IsValid)
        {
            return await QuickPageAsync(input, files.Count > 0, cancellationToken);
        }

        var created = await products.CreateDraftAsync(new ProductCreateInput { CategoryId = input.CategoryId!.Value, NameTr = name, NameEn = string.Empty }, cancellationToken);
        if (!Apply(created))
        {
            return await QuickPageAsync(input, files.Count > 0, cancellationToken);
        }

        var id = created.Id!.Value;
        var warnings = new List<string>();

        if (!string.IsNullOrWhiteSpace(input.DescriptionTr) && await products.GetAsync(id, cancellationToken) is { } forDescription)
        {
            var details = forDescription.Details;
            details.DescriptionTr = input.DescriptionTr.Trim();
            var described = await products.UpdateDetailsAsync(id, details, cancellationToken);
            if (!described.Succeeded)
            {
                warnings.Add("Açıklama kaydedilemedi (" + FirstMessage(described) + "). Bilgiler bölümünden yazabilirsiniz.");
            }
        }

        if (input.PriceUsd is { } price && await products.GetAsync(id, cancellationToken) is { } forPrice)
        {
            var priced = await products.SetPricesAsync(
                id,
                new ProductPricesInput { Version = forPrice.Version, Prices = [new PriceInput { Currency = Currency.USD, Amount = price }] },
                cancellationToken);
            if (!priced.Succeeded)
            {
                warnings.Add("Fiyat kaydedilemedi (" + FirstMessage(priced) + "). Fiyatlar bölümünden girebilirsiniz.");
            }
        }

        foreach (var file in files)
        {
            var current = await products.GetAsync(id, cancellationToken);
            if (current is null)
            {
                break;
            }

            OperationResult uploaded;
            try
            {
                await using var stream = file.OpenReadStream();
                uploaded = await products.AddImageAsync(id, stream, file.FileName, current.Version, cancellationToken);
            }
            catch (IOException)
            {
                uploaded = OperationResult.Fail("Image", "Dosya okunamadı.");
            }

            if (!uploaded.Succeeded)
            {
                warnings.Add($"Fotoğraf yüklenemedi: {file.FileName} ({FirstMessage(uploaded)})");
            }
        }

        TempData[QuickDraftKey] = true;
        if (warnings.Count > 0)
        {
            TempData[QuickWarningKey] = string.Join(" ", warnings);
        }

        return RedirectToAction(nameof(Edit), new { id });
    }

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
    public Task<IActionResult> ImageAlt(int id, int imageId, ImageAltInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Metinler tek dil girilir: tek açıklama iki dile de yazılır.
        if (string.IsNullOrWhiteSpace(input.AltEn))
        {
            input.AltEn = input.AltTr;
        }

        return RunAsync(id, "Fotoğraf açıklaması kaydedildi.", () => products.UpdateImageAltAsync(id, imageId, input, cancellationToken), cancellationToken);
    }

    [HttpPost]
    public Task<IActionResult> RemoveImage(int id, int imageId, string? version, CancellationToken cancellationToken) =>
        RunAsync(id, "Görsel silindi.", () => products.RemoveImageAsync(id, imageId, version ?? string.Empty, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> MoveImage(int id, int imageId, MoveDirection direction, string? version, CancellationToken cancellationToken) =>
        RunAsync(id, "Görsel sırası değişti.", () => products.MoveImageAsync(id, imageId, direction, version ?? string.Empty, cancellationToken), cancellationToken);

    // ---- Seçenekler

    [HttpPost]
    public Task<IActionResult> MoveGroup(int id, int groupId, MoveDirection direction, string? version, CancellationToken cancellationToken) =>
        RunAsync(id, "Seçenek grubu sırası değişti.", () => products.MoveOptionGroupAsync(id, groupId, direction, version ?? string.Empty, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> MoveValue(int id, int groupId, int valueId, MoveDirection direction, string? version, CancellationToken cancellationToken) =>
        RunAsync(id, "Seçenek değeri sırası değişti.", () => products.MoveOptionValueAsync(id, groupId, valueId, direction, version ?? string.Empty, cancellationToken), cancellationToken);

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

    private async Task<IActionResult> QuickPageAsync(ProductQuickInput input, bool photosLost, CancellationToken cancellationToken) =>
        View("Quick", new ProductQuickPage { Input = input, Categories = await categories.ListAsync(cancellationToken), PhotosLost = photosLost });

    private static string FirstMessage(OperationResult result) => result.Errors.Values.FirstOrDefault() ?? "bilinmeyen hata";

    private async Task<IActionResult> EditPageAsync(int id, ProductDetailsInput? details, IReadOnlyList<PriceInput>? prices, CancellationToken cancellationToken)
    {
        var product = await products.GetAsync(id, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        // Hata varsa telefonda o bölüm sekmesi kendiliğinden açılır (admin.js).
        if (!ModelState.IsValid)
        {
            ViewData["ErrorSection"] = ProductSections.ForAction(RouteData.Values["action"] as string);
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

/// <summary>Hızlı ekleme formu. Alanlar nullable: boş alan için İngilizce "required" mesajı yerine kendi Türkçe mesajımız kullanılır.</summary>
public sealed class ProductQuickInput
{
    public int? CategoryId { get; set; }

    public string? NameTr { get; set; }

    /// <summary>Dolar fiyatı; "25", "24,50", "24.50" gibi yazımlar kabul edilir. TL ve euro fiyatı kurla hesaplanır.</summary>
    public decimal? PriceUsd { get; set; }

    public string? DescriptionTr { get; set; }
}

public sealed class ProductQuickPage
{
    public required ProductQuickInput Input { get; init; }

    public required IReadOnlyList<CategoryListItem> Categories { get; init; }

    /// <summary>Hata yüzünden form yeniden çizildi ve fotoğraf seçilmişti: tarayıcı dosyaları saklamaz, yeniden seçilmeli.</summary>
    public bool PhotosLost { get; init; }
}

/// <summary>Düzenleme sayfasının bölüm kimlikleri (sekmeler) ve bunların hata/eksik eşlemesi.</summary>
public static class ProductSections
{
    public const string Status = "status";
    public const string Details = "details";
    public const string Prices = "prices";
    public const string Images = "images";
    public const string Options = "options";

    /// <summary>Başarısız POST'un hangi bölümde gösterileceği; bilinmiyorsa null.</summary>
    public static string? ForAction(string? action) => action?.ToUpperInvariant() switch
    {
        "DETAILS" => Details,
        "PRICES" => Prices,
        "UPLOADIMAGE" or "IMAGEALT" or "REMOVEIMAGE" or "MOVEIMAGE" => Images,
        "ADDGROUP" or "UPDATEGROUP" or "REMOVEGROUP" or "MOVEGROUP" or "ADDVALUE" or "UPDATEVALUE" or "REMOVEVALUE" or "MOVEVALUE" => Options,
        "STATUS" or "DUPLICATE" => Status,
        _ => null,
    };

    /// <summary>Yayın eksiği cümlesini (Product.GetPublishProblems) ilgili bölüme bağlar.</summary>
    public static string ForProblem(string problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        if (problem.Contains("görsel", StringComparison.Ordinal))
        {
            return Images;
        }

        if (problem.StartsWith("Dolar fiyatı", StringComparison.Ordinal) || problem.StartsWith("TL ve euro fiyatı", StringComparison.Ordinal))
        {
            return Prices;
        }

        if (problem.StartsWith("Ürün adı", StringComparison.Ordinal)
            || problem.StartsWith("Adres", StringComparison.Ordinal)
            || problem.StartsWith("Açıklama", StringComparison.Ordinal))
        {
            return Details;
        }

        return Options;
    }
}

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
