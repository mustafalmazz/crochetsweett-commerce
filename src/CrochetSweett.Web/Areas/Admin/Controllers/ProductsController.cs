using System.Globalization;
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

    /// <summary>Sihirbazdan sonra düzenleme sayfasında sonuç kutusunu açar: <see cref="WizardPublished"/> ya da <see cref="WizardHidden"/> (TempData).</summary>
    public const string WizardResultKey = "WizardResult";

    public const string WizardPublished = "published";
    public const string WizardHidden = "hidden";

    /// <summary>Sihirbazda kaydedilemeyen adımların (ör. yüklenemeyen fotoğraf) özeti (TempData).</summary>
    public const string QuickWarningKey = "QuickWarning";

    private const string IntentPublish = "publish";

    [HttpGet]
    public async Task<IActionResult> Index(int? categoryId, ProductStatus? status, string? query, bool featured, CancellationToken cancellationToken)
    {
        var text = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        if (text is { Length: > ProductListFilter.MaxQueryLength })
        {
            text = text[..ProductListFilter.MaxQueryLength];
        }

        var items = await products.ListAsync(new ProductListFilter(categoryId, status, text, featured), cancellationToken);
        return View(new ProductIndexPage
        {
            Items = items,
            Categories = await categories.ListAsync(cancellationToken),
            CategoryId = categoryId,
            Status = status,
            Query = text,
            FeaturedOnly = featured,
            FeaturedCount = await products.CountFeaturedAsync(cancellationToken),
        });
    }

    /// <summary>
    /// Listedeki yıldız: ürünü "Seçtiklerimiz"e ekler/çıkarır. admin.js fetch ile çağırır (JSON, sayfa yenilenmez, satır yerinde kalır);
    /// JS yoksa form gönderilir ve liste aynı süzgeçle, aynı satırda yeniden açılır.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Feature(int id, bool on, int? categoryId, ProductStatus? status, string? query, bool featured, CancellationToken cancellationToken)
    {
        var result = await products.SetFeaturedAsync(id, on, cancellationToken);
        if (result.IsNotFound)
        {
            return NotFound();
        }

        var message = result.Succeeded
            ? (on ? "Seçtiklerimiz'e eklendi." : "Seçtiklerimiz'den çıkarıldı.")
            : string.Join(" ", result.Errors.Values);

        if (Request.Headers.XRequestedWith == "fetch")
        {
            return Json(new { ok = result.Succeeded, on = result.Succeeded == on, count = await products.CountFeaturedAsync(cancellationToken), message });
        }

        Flash(message);
        return RedirectToAction(nameof(Index), null, new { categoryId, status, query, featured = featured ? true : (bool?)null }, $"urun-{id}");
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

        Flash("Kopya oluşturuldu. Fotoğrafları ekleyip satışa açın.");
        return RedirectToAction(nameof(Edit), new { id = result.Id });
    }

    /// <summary>Eski "Yeni ürün" sayfası kalktı; ürün eklemenin tek yolu sihirbaz.</summary>
    [HttpGet]
    public IActionResult Create() => RedirectToAction(nameof(Quick));

    // ---- Ürün ekleme sihirbazı (fotoğraflar → ad/kategori/açıklama → dolar fiyatı → kontrol ve satışa aç)

    [HttpGet]
    public async Task<IActionResult> Quick(CancellationToken cancellationToken) =>
        View(new ProductQuickPage { Input = new ProductQuickInput(), Categories = await categories.ListAsync(cancellationToken) });

    /// <summary>
    /// Tek formdan ürünü oluşturur: ürün, açıklama, dolar fiyatı (TL/euro kurla), sonra fotoğraflar sırayla (mevcut AddImageAsync yolu).
    /// Metinler tek dilde girilir ve iki dile de aynen yazılır. "Satışa aç" seçildiyse ve eksik yoksa ürün satışa açılır;
    /// eksik varsa (ör. yüklenemeyen fotoğraf) ürün gizli kalır ve düzenleme sayfası eksikleri bağlantılı listeler.
    /// </summary>
    [HttpPost]
    [RequestSizeLimit(MaxQuickBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxQuickBytes)]
    public async Task<IActionResult> Quick(ProductQuickInput input, IFormFileCollection? photos, List<string>? crops, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var files = photos?.Where(f => f.Length > 0).ToList() ?? [];
        var name = input.Name?.Trim() ?? string.Empty;
        var description = input.Description?.Trim() ?? string.Empty;
        var wantsPublish = string.Equals(input.Intent, IntentPublish, StringComparison.Ordinal);

        if (ModelState.TryGetValue(nameof(ProductQuickInput.PriceUsd), out var priceEntry) && priceEntry.Errors.Count > 0)
        {
            priceEntry.Errors.Clear();
            ModelState.AddModelError(nameof(ProductQuickInput.PriceUsd), "Fiyatı rakamla yazın, örneğin 25 ya da 24,50.");
        }
        else if (input.PriceUsd is null)
        {
            ModelState.AddModelError(nameof(ProductQuickInput.PriceUsd), "Fiyatı yazın.");
        }
        else if (input.PriceUsd <= 0)
        {
            ModelState.AddModelError(nameof(ProductQuickInput.PriceUsd), "Fiyat sıfırdan büyük olmalı.");
        }

        if (ModelState.TryGetValue(nameof(ProductQuickInput.PriceTry), out var tryEntry) && tryEntry.Errors.Count > 0)
        {
            tryEntry.Errors.Clear();
            ModelState.AddModelError(nameof(ProductQuickInput.PriceTry), "Türkiye fiyatını rakamla yazın ya da boş bırakın.");
        }
        else if (input.PriceTry <= 0)
        {
            ModelState.AddModelError(nameof(ProductQuickInput.PriceTry), "Türkiye fiyatı sıfırdan büyük olmalı; istemiyorsanız boş bırakın.");
        }

        if (name.Length == 0)
        {
            ModelState.AddModelError(nameof(ProductQuickInput.Name), "Ürünün adını yazın.");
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

        // İngilizcesi yazılmayan metinde Türkçesi iki dilde de kullanılır.
        var created = await products.CreateDraftAsync(new ProductCreateInput { CategoryId = input.CategoryId!.Value, NameTr = name, NameEn = English(input.NameEn, name) }, cancellationToken);
        if (!created.Succeeded)
        {
            // Ad çakışması "NameEn"/"NameTr" alanlarında döner; sihirbazda tek "Name" alanı var.
            foreach (var (field, message) in created.Errors)
            {
                var isName = string.Equals(field, nameof(ProductCreateInput.NameTr), StringComparison.Ordinal)
                    || string.Equals(field, nameof(ProductCreateInput.NameEn), StringComparison.Ordinal);
                if (isName)
                {
                    if (!ModelState.TryGetValue(nameof(ProductQuickInput.Name), out var existing) || existing.Errors.Count == 0)
                    {
                        ModelState.AddModelError(nameof(ProductQuickInput.Name), message);
                    }
                }
                else
                {
                    ModelState.AddModelError(field.StartsWith('$') ? string.Empty : field, message);
                }
            }

            return await QuickPageAsync(input, files.Count > 0, cancellationToken);
        }

        var id = created.Id!.Value;
        var warnings = new List<string>();

        if (await products.GetAsync(id, cancellationToken) is { } forDescription)
        {
            var details = forDescription.Details;
            details.DescriptionTr = description;
            details.DescriptionEn = English(input.DescriptionEn, description);
            ClearRemovedFields(details);
            (details.ProductionDaysMin, details.ProductionDaysMax) = (1, 3); // varsayılan "1–3 gün"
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
                new ProductPricesInput
                {
                    Version = forPrice.Version,
                    Prices = [new PriceInput { Currency = Currency.USD, Amount = price }],
                    Regional = new RegionPricesInput { Turkey = input.PriceTry },
                },
                cancellationToken);
            if (!priced.Succeeded)
            {
                warnings.Add("Fiyat kaydedilemedi (" + FirstMessage(priced) + "). Fiyatlar bölümünden girebilirsiniz.");
            }
        }

        for (var index = 0; index < files.Count; index++)
        {
            var file = files[index];
            var current = await products.GetAsync(id, cancellationToken);
            if (current is null)
            {
                break;
            }

            OperationResult uploaded;
            try
            {
                await using var stream = file.OpenReadStream();
                uploaded = await products.AddImageAsync(id, stream, file.FileName, current.Version, CropText.Parse(crops?.ElementAtOrDefault(index)), cancellationToken);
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

        // "Satışa aç" seçildiyse ve eksik yoksa satışa açılır; eksik varsa ürün gizli kalır (düzenleme sayfası eksikleri listeler).
        var published = false;
        if (wantsPublish && await products.GetAsync(id, cancellationToken) is { PublishProblems.Count: 0 } ready)
        {
            var result = await products.ChangeStatusAsync(id, ProductStatusChange.Publish, ready.Version, cancellationToken);
            published = result.Succeeded;
            if (!published)
            {
                warnings.Add("Satışa açılamadı (" + FirstMessage(result) + ").");
            }
        }

        TempData[WizardResultKey] = published ? WizardPublished : WizardHidden;
        if (warnings.Count > 0)
        {
            TempData[QuickWarningKey] = string.Join(" ", warnings);
        }

        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Satıcıya gösterilmeyen alanlar boşaltılır: bakım notu, ölçüler/malzeme, el emeği (vitrinde boşsa görünmez).</summary>
    private static void ClearRemovedFields(ProductDetailsInput details)
    {
        details.CareNotesTr = string.Empty;
        details.CareNotesEn = string.Empty;
        details.SizeInfoTr = string.Empty;
        details.SizeInfoEn = string.Empty;
        details.CraftHours = null;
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

    /// <summary>
    /// Düzenleme sayfasının tek "Kaydet" düğmesi: bilgiler (tek dil, iki dile de yazılır) ve dolar fiyatı birlikte.
    /// Kaldırılan alanlar (bakım notu, ölçüler, el emeği) boşaltılır; adres mevcut değerini korur (bağlantılar bozulmasın).
    /// </summary>
    [HttpPost]
    public Task<IActionResult> Save(int id, ProductSaveInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var name = input.Name?.Trim() ?? string.Empty;
        var description = input.Description?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            ModelState.AddModelError(nameof(ProductSaveInput.Name), "Ürünün adını yazın.");
        }

        if (!ProductionChoices.TryParse(input.Production, out var minDays, out var maxDays))
        {
            ModelState.AddModelError(nameof(ProductSaveInput.Production), "Üretim süresini listeden seçin.");
            (minDays, maxDays) = (1, 3);
        }

        var details = new ProductDetailsInput
        {
            CategoryId = input.CategoryId,
            NameTr = name,
            NameEn = English(input.NameEn, name),
            DescriptionTr = description,
            DescriptionEn = English(input.DescriptionEn, description),
            ProductionDaysMin = minDays,
            ProductionDaysMax = maxDays,
            IsFeatured = input.IsFeatured,
            Version = input.Version ?? string.Empty,
        };
        ClearRemovedFields(details);

        return RunAsync(
            id,
            "Kaydedildi.",
            async () =>
            {
                var current = await products.GetAsync(id, cancellationToken);
                if (current is null)
                {
                    return OperationResult.NotFound();
                }

                details.SlugTr = current.Details.SlugTr;
                details.SlugEn = current.Details.SlugEn;
                var saved = await products.UpdateDetailsAsync(id, details, cancellationToken);
                if (!saved.Succeeded)
                {
                    return saved;
                }

                // Bilgiler kaydedilince sürüm ilerledi; fiyat için güncel sürüm alınır.
                var fresh = await products.GetAsync(id, cancellationToken);
                return await products.SetPricesAsync(
                    id,
                    new ProductPricesInput { Version = fresh?.Version ?? string.Empty, Prices = input.Prices, Regional = input.Regional },
                    cancellationToken);
            },
            cancellationToken,
            details: details,
            prices: input.Prices);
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
            ProductStatusChange.Publish => "Ürün satışa açıldı.",
            ProductStatusChange.Unpublish => "Ürün gizlendi.",
            _ => "Ürün kaldırıldı.",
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

    // Seçenek adı/etiketi "name"/"label" (Türkçe) ve isteğe bağlı NameEn/LabelEn alanlarıyla gelir; İngilizcesi boşsa Türkçesi yazılır.

    [HttpPost]
    public Task<IActionResult> AddGroup(int id, OptionGroupInput input, string? name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        TurkishFirst(name, v => (input.NameTr, input.NameEn) = (v, English(input.NameEn, v)));
        return RunAsync(id, "Seçenek grubu eklendi.", () => products.AddOptionGroupAsync(id, input, cancellationToken), cancellationToken);
    }

    [HttpPost]
    public Task<IActionResult> UpdateGroup(int id, int groupId, OptionGroupInput input, string? name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        TurkishFirst(name, v => (input.NameTr, input.NameEn) = (v, English(input.NameEn, v)));
        return RunAsync(id, "Seçenek grubu kaydedildi.", () => products.UpdateOptionGroupAsync(id, groupId, input, cancellationToken), cancellationToken);
    }

    [HttpPost]
    public Task<IActionResult> RemoveGroup(int id, int groupId, string? version, CancellationToken cancellationToken) =>
        RunAsync(id, "Seçenek grubu silindi.", () => products.RemoveOptionGroupAsync(id, groupId, version ?? string.Empty, cancellationToken), cancellationToken);

    [HttpPost]
    public Task<IActionResult> AddValue(int id, int groupId, OptionValueInput input, string? label, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        TurkishFirst(label, v => (input.LabelTr, input.LabelEn) = (v, English(input.LabelEn, v)));
        return RunAsync(id, "Seçenek değeri eklendi.", () => products.AddOptionValueAsync(id, groupId, input, cancellationToken), cancellationToken);
    }

    [HttpPost]
    public Task<IActionResult> UpdateValue(int id, int groupId, int valueId, OptionValueInput input, string? label, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        TurkishFirst(label, v => (input.LabelTr, input.LabelEn) = (v, English(input.LabelEn, v)));
        return RunAsync(id, "Seçenek değeri kaydedildi.", () => products.UpdateOptionValueAsync(id, groupId, valueId, input, cancellationToken), cancellationToken);
    }

    /// <summary>İngilizcesi yazılmamışsa Türkçe metin iki dilde de kullanılır.</summary>
    private static string English(string? english, string turkish) => string.IsNullOrWhiteSpace(english) ? turkish : english.Trim();

    private static void TurkishFirst(string? text, Action<string> apply)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            apply(text.Trim());
        }
    }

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
            var action = RouteData.Values["action"] as string;
            ViewData["ErrorSection"] = string.Equals(action, nameof(Save), StringComparison.OrdinalIgnoreCase)
                ? (ModelState.Keys.Any(k => (k.StartsWith("Prices", StringComparison.Ordinal) || k.StartsWith("Regional", StringComparison.Ordinal)) && ModelState[k]!.Errors.Count > 0) ? ProductSections.Prices : ProductSections.Details)
                : ProductSections.ForAction(action);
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

    public bool FeaturedOnly { get; init; }

    /// <summary>"Seçtiklerimiz"deki satışta ürün sayısı (süzgeçten bağımsız).</summary>
    public int FeaturedCount { get; init; }
}

/// <summary>"Sil" onay kutusu (JS'siz <c>details</c>). Sadece ilgili kimlikler dolu gönderilir.</summary>
public sealed record ConfirmDeleteModel(string Action, int ProductId, string Version, string Label, int? ImageId = null, int? GroupId = null, int? ValueId = null);

/// <summary>Ekleme sihirbazı formu. Alanlar nullable: boş alan için İngilizce "required" mesajı yerine kendi Türkçe mesajımız kullanılır.</summary>
public sealed class ProductQuickInput
{
    public int? CategoryId { get; set; }

    /// <summary>Türkçe ad.</summary>
    public string? Name { get; set; }

    /// <summary>İngilizce ad; boşsa Türkçesi kullanılır.</summary>
    public string? NameEn { get; set; }

    /// <summary>Dolar fiyatı; "25", "24,50", "24.50" gibi yazımlar kabul edilir. TL ve euro fiyatı kurla hesaplanır.</summary>
    public decimal? PriceUsd { get; set; }

    /// <summary>Türkiye fiyatı (TL); boşsa dolardan hesaplanır.</summary>
    public decimal? PriceTry { get; set; }

    /// <summary>Türkçe açıklama.</summary>
    public string? Description { get; set; }

    /// <summary>İngilizce açıklama; boşsa Türkçesi kullanılır.</summary>
    public string? DescriptionEn { get; set; }

    /// <summary>"publish" = ürünü satışa aç; başka/boş = gizli kaydet.</summary>
    public string? Intent { get; set; }
}

/// <summary>Düzenleme sayfasının birleşik "Kaydet" formu (bilgiler + dolar fiyatı).</summary>
public sealed class ProductSaveInput
{
    public int CategoryId { get; set; }

    public string? Name { get; set; }

    public string? NameEn { get; set; }

    public string? Description { get; set; }

    public string? DescriptionEn { get; set; }

    /// <summary>"1-3" gibi en az-en çok gün; <see cref="ProductionChoices"/>.</summary>
    public string? Production { get; set; }

    public bool IsFeatured { get; set; }

    public List<PriceInput> Prices { get; set; } = [];

    /// <summary>Türkiye (TL) ve bölge fiyatları; form göndermezse mevcutlar değişmez.</summary>
    public RegionPricesInput? Regional { get; set; }

    public string? Version { get; set; }
}

/// <summary>Üretim süresi için hazır seçimler. Değer "en az-en çok" gün olarak taşınır (ör. "3-7").</summary>
public static class ProductionChoices
{
    public const string DefaultValue = "1-3";

    private static readonly (int Min, int Max, string Label)[] Presets =
    [
        (1, 3, "1–3 gün"),
        (3, 7, "3–7 gün"),
        (7, 14, "1–2 hafta"),
    ];

    public static string ValueOf(int min, int max) =>
        string.Create(CultureInfo.InvariantCulture, $"{min}-{max}");

    /// <summary>Hazır seçimler; mevcut değer bunlardan biri değilse listenin sonuna eklenir (kayıtlı süre kaybolmasın).</summary>
    public static IReadOnlyList<(string Value, string Label)> For(int currentMin, int currentMax)
    {
        var list = Presets.Select(p => (ValueOf(p.Min, p.Max), p.Label)).ToList();
        if (!Presets.Any(p => p.Min == currentMin && p.Max == currentMax))
        {
            var label = currentMin == currentMax
                ? string.Create(CultureInfo.InvariantCulture, $"{currentMin} gün")
                : string.Create(CultureInfo.InvariantCulture, $"{currentMin}–{currentMax} gün");
            list.Add((ValueOf(currentMin, currentMax), label));
        }

        return list;
    }

    public static bool TryParse(string? value, out int min, out int max)
    {
        min = 0;
        max = 0;
        var parts = value?.Split('-');
        return parts is { Length: 2 }
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out min)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out max)
            && min >= 1 && max >= min && max <= Product.MaxProductionDays;
    }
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
        "DETAILS" or "SAVE" => Details,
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

    /// <summary>Alan modelindeki yayın eksiği cümlesini satıcının dilinde söyler (alan modeli iki dilli çalıştığı için eski ifadeler sadeleştirilir).</summary>
    public static string Describe(string problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        return problem switch
        {
            "Ürün adı iki dilde de girilmeli." => "Ürünün adını yazın.",
            "Adres (slug) iki dilde de girilmeli." => "Ürünün adını kaydedin; ürün adresi addan oluşur.",
            "Açıklama iki dilde de girilmeli." => "Ürünün açıklamasını yazın.",
            _ => problem
                .Replace("Zorunlu \"", "\"", StringComparison.Ordinal)
                .Replace("seçeneğinde en az bir aktif değer olmalı.", "seçeneğinde en az bir değer \"Var\" olmalı (müşteri seçmek zorunda).", StringComparison.Ordinal),
        };
    }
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
