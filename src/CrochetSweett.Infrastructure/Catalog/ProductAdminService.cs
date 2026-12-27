using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Common;
using CrochetSweett.Application.Images;
using CrochetSweett.Application.Pricing;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Catalog;

/// <summary>
/// Admin ürün yönetimi. Kalıp CategoryAdminService ile aynı; ek olarak her değiştiren metot
/// önce ürünü yükler, formdaki sürümü (<see cref="RowVersions"/>) doğrular, domain metodunu çağırır ve kaydeder.
/// İş kuralları domain'dedir; burada sadece yükleme, veritabanı gerektiren denetimler ve hata çevirisi vardır.
/// </summary>
internal sealed partial class ProductAdminService(AppDbContext db, IImageService images, IExchangeRateService exchangeRates, ILogger<ProductAdminService> logger) : IProductAdminService
{
    /// <summary>Fiyat alanlarının makul üst sınırı (veritabanı kolonunu taşırmasın).</summary>
    private const decimal MaxAmount = 99_999_999m;

    // ---- Okuma

    public async Task<IReadOnlyList<ProductListItem>> ListAsync(ProductListFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var query = db.Products.AsNoTracking();
        if (filter.CategoryId is { } categoryId)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(p => p.Status == status);
        }

        if (filter.FeaturedOnly)
        {
            query = query.Where(p => p.IsFeatured && p.Status == ProductStatus.Published); // sayaçla aynı kural
        }

        var text = filter.Query?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            if (text.Length > ProductListFilter.MaxQueryLength)
            {
                text = text[..ProductListFilter.MaxQueryLength];
            }

            // SQL Server varsayılan collation'ı büyük/küçük harfe duyarsızdır; Contains LIKE'a çevrilir (özel karakterler kaçırılır).
            query = query.Where(p => p.Name.Tr.Contains(text) || p.Name.En.Contains(text) || p.Slug.Tr.Contains(text) || p.Slug.En.Contains(text));
        }

        // Kategori seçiliyken vitrindeki sırayla (ok düğmeleriyle değiştirilir); aksi halde en son değişen önce.
        var ordered = filter.CategoryId is null
            ? query.OrderByDescending(p => p.UpdatedAt).ThenByDescending(p => p.Id)
            : query.OrderBy(p => p.SortOrder).ThenBy(p => p.Id);

        var rows = await ordered
            .Select(p => new
            {
                p.Id,
                NameTr = p.Name.Tr,
                NameEn = p.Name.En,
                CategoryNameTr = db.Categories.Where(c => c.Id == p.CategoryId).Select(c => c.Name.Tr).FirstOrDefault(),
                p.Status,
                Cover = p.Images.OrderBy(i => i.SortOrder).Select(i => new { i.PublicId, i.CropX, i.CropY, i.CropWidth, i.CropHeight }).FirstOrDefault(),
                PriceTry = p.Prices.Where(x => x.Currency == Currency.TRY).Select(x => (decimal?)x.Amount).FirstOrDefault(),
                p.IsFeatured,
                p.UpdatedAt,
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => new ProductListItem(
            r.Id,
            string.IsNullOrEmpty(r.NameTr) ? r.NameEn : r.NameTr,
            r.CategoryNameTr ?? string.Empty,
            r.Status,
            r.Cover is null ? null : images.GetUrl(r.Cover.PublicId, ImageSize.Thumb, ImageCrop.From(r.Cover.CropX, r.Cover.CropY, r.Cover.CropWidth, r.Cover.CropHeight)),
            r.PriceTry,
            r.IsFeatured,
            r.UpdatedAt))];
    }

    public async Task<ProductEditView?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        // Başarısız bir işlemden sonra aynı istekte çağrılabilir (form hatasıyla sayfa yeniden çizilir).
        // Takip edilen nesne kaydedilmemiş değişiklik taşıyabilir; ekranda veritabanındaki hali görünsün.
        db.ChangeTracker.Clear();

        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return null;
        }

        var version = RowVersions.Encode(db.Entry(product));

        var details = new ProductDetailsInput
        {
            CategoryId = product.CategoryId,
            NameTr = product.Name.Tr,
            NameEn = product.Name.En,
            SlugTr = product.Slug.Tr,
            SlugEn = product.Slug.En,
            DescriptionTr = product.Description.Tr,
            DescriptionEn = product.Description.En,
            CareNotesTr = product.CareNotes.Tr,
            CareNotesEn = product.CareNotes.En,
            SizeInfoTr = product.SizeInfo.Tr,
            SizeInfoEn = product.SizeInfo.En,
            ProductionDaysMin = product.ProductionDaysMin,
            ProductionDaysMax = product.ProductionDaysMax,
            CraftHours = product.CraftHours,
            IsFeatured = product.IsFeatured,
            SortOrder = product.SortOrder,
            Version = version,
        };

        var prices = Enum.GetValues<Currency>()
            .Select(currency =>
            {
                var price = product.Prices.FirstOrDefault(p => p.Currency == currency);
                return new PriceRow(currency, price?.Amount, price?.CompareAtAmount);
            })
            .ToList();

        var imageRows = product.Images
            .Select(i => new ImageRow(i.Id, images.GetUrl(i.PublicId, ImageSize.Thumb, i.Crop), i.Width, i.Height, i.Alt.Tr, i.Alt.En)
            {
                EditorUrl = images.GetUrl(i.PublicId, ImageSize.Detail),
                Crop = i.Crop,
            })
            .ToList();

        var groups = product.OptionGroups
            .Select(g => new OptionGroupRow(
                g.Id,
                g.Name.Tr,
                g.Name.En,
                g.Display,
                g.IsRequired,
                g.SortOrder,
                [.. g.Values.Select(v => new OptionValueRow(
                    v.Id,
                    v.Label.Tr,
                    v.Label.En,
                    v.SwatchHex,
                    v.SortOrder,
                    v.IsAvailable,
                    [.. v.Prices.Select(p => new AdjustmentInput { Currency = p.Currency, Amount = p.Amount })]))]))
            .ToList();

        var zones = await db.ShippingZones.AsNoTracking().OrderBy(z => z.SortOrder).ToListAsync(cancellationToken);
        return new ProductEditView(product.Id, version, product.Status, details, prices, imageRows, groups, product.GetPublishProblems())
        {
            TurkeyPrice = product.Prices.FirstOrDefault(p => p is { Currency: Currency.TRY, IsManual: true })?.Amount,
            Regions = [.. zones.Where(z => z.Currency != Currency.TRY).Select(z => new RegionPriceRow(
                z.Id,
                z.Name,
                z.PricePercent,
                z.Currency,
                product.PriceIn(z.Market)?.Price,
                product.RegionPrices.FirstOrDefault(p => p.ShippingZoneId == z.Id && p.Currency == z.Currency)?.Amount))],
        };
    }

    // ---- Oluşturma ve bilgiler

    public async Task<OperationResult> CreateDraftAsync(ProductCreateInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (!await db.Categories.AnyAsync(c => c.Id == input.CategoryId, cancellationToken))
        {
            return OperationResult.Fail(nameof(ProductCreateInput.CategoryId), "Bir kategori seçin.");
        }

        try
        {
            var product = Product.CreateDraft(input.CategoryId, new LocalizedText(input.NameEn, input.NameTr));
            product.SetSortOrder(await NextSortOrderAsync(input.CategoryId, cancellationToken)); // yeni ürün kategorisinin sonuna

            // Adres addan üretildiği için çakışma ad alanında bildirilir.
            if (await FindSlugConflictAsync(product.Slug, excludeId: null, fromName: true, cancellationToken) is { } conflict)
            {
                return conflict;
            }

            db.Products.Add(product);
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(product.Id);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    public async Task<OperationResult> DuplicateAsync(int id, CancellationToken cancellationToken = default)
    {
        var source = await LoadAsync(id, cancellationToken);
        if (source is null)
        {
            return OperationResult.NotFound();
        }

        var name = new LocalizedText(
            WithSuffix(source.Name.En, " (copy)", LocalizedTextMapping.NameLength),
            WithSuffix(source.Name.Tr, " (kopya)", LocalizedTextMapping.NameLength));
        var slug = new LocalizedText(
            await UniqueSlugAsync(source.Slug.En, "-copy", english: true, cancellationToken),
            await UniqueSlugAsync(source.Slug.Tr, "-kopya", english: false, cancellationToken));

        try
        {
            var copy = Product.CopyAsDraft(source, name, slug);
            copy.SetSortOrder(await NextSortOrderAsync(copy.CategoryId, cancellationToken));
            db.Products.Add(copy);
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(copy.Id);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    /// <summary>Boş metne ek getirmez; sınırı aşarsa asıl metin sondan kırpılır (ek korunur).</summary>
    private static string WithSuffix(string text, string suffix, int maxLength)
    {
        if (text.Length == 0)
        {
            return text;
        }

        var room = maxLength - suffix.Length;
        return (text.Length > room ? text[..room].TrimEnd() : text) + suffix;
    }

    /// <summary>"slug-kopya", çakışırsa "slug-kopya-2", "-3"… Boş slug boş kalır. Uzunluk sınırı için kök kırpılır.</summary>
    private async Task<string> UniqueSlugAsync(string slug, string suffix, bool english, CancellationToken cancellationToken)
    {
        if (slug.Length == 0)
        {
            return slug;
        }

        for (var n = 1; ; n++)
        {
            var tail = n == 1 ? suffix : suffix + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var room = Slug.MaxLength - tail.Length;
            var root = slug.Length > room ? slug[..room].TrimEnd('-') : slug;
            var candidate = root + tail;

            var taken = english
                ? await db.Products.AnyAsync(p => p.Slug.En == candidate, cancellationToken)
                : await db.Products.AnyAsync(p => p.Slug.Tr == candidate, cancellationToken);
            if (!taken)
            {
                return candidate;
            }
        }
    }

    public async Task<OperationResult> UpdateDetailsAsync(int id, ProductDetailsInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), input.Version))
        {
            return OperationResult.Conflict();
        }

        if (!await db.Categories.AnyAsync(c => c.Id == input.CategoryId, cancellationToken))
        {
            return OperationResult.Fail(nameof(ProductDetailsInput.CategoryId), "Bir kategori seçin.");
        }

        if (input.IsFeatured && !product.IsFeatured && await FeaturedIsFullAsync(cancellationToken))
        {
            return OperationResult.Fail(nameof(ProductDetailsInput.IsFeatured), FeaturedFullMessage);
        }

        var name = new LocalizedText(input.NameEn, input.NameTr);
        var slug = new LocalizedText(
            string.IsNullOrWhiteSpace(input.SlugEn) ? Slug.From(name.En) : input.SlugEn.Trim(),
            string.IsNullOrWhiteSpace(input.SlugTr) ? Slug.From(name.Tr) : input.SlugTr.Trim());

        if (await FindSlugConflictAsync(slug, excludeId: id, fromName: false, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        // Sıra formda yok: gönderilmezse korunur; kategori değiştiyse ürün yeni kategorinin sonuna düşer.
        var sortOrder = input.SortOrder
            ?? (product.CategoryId == input.CategoryId ? product.SortOrder : await NextSortOrderAsync(input.CategoryId, cancellationToken));

        return await ApplyAsync(
            product,
            () => product.UpdateDetails(
                input.CategoryId,
                name,
                slug,
                new LocalizedText(input.DescriptionEn, input.DescriptionTr),
                new LocalizedText(input.CareNotesEn, input.CareNotesTr),
                input.ProductionDaysMin,
                input.ProductionDaysMax,
                input.IsFeatured,
                sortOrder,
                new LocalizedText(input.SizeInfoEn, input.SizeInfoTr),
                input.CraftHours),
            cancellationToken);
    }

    public async Task<OperationResult> SetPricesAsync(int id, ProductPricesInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Kur, değişiklikten ÖNCE alınır: ilk alımda kur servisi aynı DbContext ile (işlem kaydı susturulmuş) kaydeder.
        var rates = await exchangeRates.EnsureAsync(cancellationToken);
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), input.Version))
        {
            return OperationResult.Conflict();
        }

        // Satıcı sadece dolar girer; TL ve euro kurla hesaplanır (başka para birimi gönderilse de dikkate alınmaz).
        for (var i = 0; i < input.Prices.Count; i++)
        {
            var row = input.Prices[i];
            var amountField = $"Prices[{i}].Amount";
            if (row.Currency != Currency.USD)
            {
                continue;
            }

            if (row.Amount is null)
            {
                try
                {
                    product.RemovePrice(row.Currency);
                }
                catch (DomainException ex)
                {
                    return OperationResult.Fail(amountField, ex.Message);
                }

                continue;
            }

            if (AmountProblem(row.Amount.Value, row.Currency) is { } amountProblem)
            {
                return OperationResult.Fail(amountField, amountProblem);
            }

            if (row.CompareAtAmount is { } compare && AmountProblem(compare, row.Currency) is { } compareProblem)
            {
                return OperationResult.Fail($"Prices[{i}].CompareAtAmount", compareProblem);
            }

            try
            {
                product.SetPrice(row.Currency, row.Amount.Value, row.CompareAtAmount);
            }
            catch (DomainException ex)
            {
                return OperationResult.Fail(amountField, ex.Message);
            }
        }

        if (input.Regional is { } regional && await ApplyRegionalAsync(product, regional, cancellationToken) is { } problem)
        {
            return problem;
        }

        if (rates is not null)
        {
            try
            {
                product.ApplyUsdPricing(rates);
            }
            catch (DomainException ex)
            {
                return OperationResult.Fail("Prices[0].Amount", ex.Message);
            }
        }

        return await SaveAsync(product, cancellationToken);
    }

    // ---- Görseller

    public Task<OperationResult> AddImageAsync(int id, Stream content, string fileName, string version, CancellationToken cancellationToken = default) =>
        AddImageAsync(id, content, fileName, version, null, cancellationToken);

    public async Task<OperationResult> SetImageCropAsync(int id, int imageId, ImageCrop? crop, string version, CancellationToken cancellationToken = default)
    {
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        return await ApplyAsync(product, () => product.SetImageCrop(imageId, crop), cancellationToken);
    }

    public async Task<OperationResult> AddImageAsync(int id, Stream content, string fileName, string version, ImageCrop? crop, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        // Gereksiz yükleme olmasın: sınır aşıldıysa depoya hiç gidilmez.
        if (product.Images.Count >= ProductImage.MaxPerProduct)
        {
            return OperationResult.Fail("Image", $"Bir ürüne en fazla {ProductImage.MaxPerProduct} görsel eklenebilir.");
        }

        UploadedImage uploaded;
        try
        {
            uploaded = await UploadSeekableAsync(content, fileName, cancellationToken);
        }
        catch (InvalidImageException ex)
        {
            return OperationResult.Fail("Image", ex.Message);
        }

        try
        {
            product.AddImage(uploaded.PublicId, uploaded.Width, uploaded.Height, crop: crop);
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(product.Id);
        }
        catch (DomainException ex)
        {
            await TryDeleteImageAsync(uploaded.PublicId);
            return OperationResult.Fail("Image", ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            await TryDeleteImageAsync(uploaded.PublicId);
            return OperationResult.Conflict();
        }
        catch
        {
            // Kayıt başarısız oldu; yüklenen dosya sahipsiz kalmasın.
            await TryDeleteImageAsync(uploaded.PublicId);
            throw;
        }
    }

    public async Task<OperationResult> UpdateImageAltAsync(int id, int imageId, ImageAltInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), input.Version))
        {
            return OperationResult.Conflict();
        }

        return await ApplyAsync(product, () => product.SetImageAlt(imageId, new LocalizedText(input.AltEn, input.AltTr)), cancellationToken);
    }

    public async Task<OperationResult> RemoveImageAsync(int id, int imageId, string version, CancellationToken cancellationToken = default)
    {
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        var publicId = product.Images.FirstOrDefault(i => i.Id == imageId)?.PublicId;

        var result = await ApplyAsync(product, () => product.RemoveImage(imageId), cancellationToken);
        if (result.Succeeded && publicId is not null)
        {
            await TryDeleteImageAsync(publicId);
        }

        return result;
    }

    public async Task<OperationResult> ReorderImagesAsync(int id, IReadOnlyList<int> imageIdsInOrder, string version, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(imageIdsInOrder);
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        var current = product.Images.Select(i => i.Id).ToList();
        if (imageIdsInOrder.Count != current.Count || !imageIdsInOrder.Order().SequenceEqual(current.Order()))
        {
            // Sayfa açıkken fotoğraf eklenmiş ya da silinmiş: eski listeyle sıralama yapılmaz.
            return OperationResult.Fail("Fotoğraf listesi değişmiş. Sayfayı yenileyip tekrar deneyin.");
        }

        if (current.SequenceEqual(imageIdsInOrder))
        {
            return OperationResult.Success(product.Id);
        }

        return await ApplyAsync(product, () => product.ReorderImages(imageIdsInOrder), cancellationToken);
    }

    public async Task<OperationResult> MoveImageAsync(int id, int imageId, MoveDirection direction, string version, CancellationToken cancellationToken = default)
    {
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        var order = product.Images.Select(i => i.Id).ToList();
        var index = order.IndexOf(imageId);
        if (index < 0)
        {
            return OperationResult.Fail("Görsel bulunamadı.");
        }

        var target = direction == MoveDirection.Up ? index - 1 : index + 1;
        if (target < 0 || target >= order.Count)
        {
            return OperationResult.Success(product.Id); // zaten ilk/son
        }

        (order[index], order[target]) = (order[target], order[index]);
        return await ApplyAsync(product, () => product.ReorderImages(order), cancellationToken);
    }

    // ---- Seçenek grupları ve değerleri

    public async Task<OperationResult> AddOptionGroupAsync(int id, OptionGroupInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), input.Version))
        {
            return OperationResult.Conflict();
        }

        // Sıra domain tarafından sona eklenerek verilir. Görünüm formda yok: düğmeler; değerlere renk girilince renk kutucuklarına döner.
        return await ApplyAsync(product, () => product.AddOptionGroup(new LocalizedText(input.NameEn, input.NameTr), input.Display ?? OptionDisplay.Buttons, input.IsRequired), cancellationToken);
    }

    public async Task<OperationResult> UpdateOptionGroupAsync(int id, int groupId, OptionGroupInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), input.Version))
        {
            return OperationResult.Conflict();
        }

        // Görünüm ve sıra formda yok: gönderilmezse mevcut değerler korunur.
        var current = product.OptionGroups.FirstOrDefault(g => g.Id == groupId);
        return await ApplyAsync(
            product,
            () => product.UpdateOptionGroup(
                groupId,
                new LocalizedText(input.NameEn, input.NameTr),
                input.Display ?? current?.Display ?? OptionDisplay.Buttons,
                input.IsRequired,
                input.SortOrder ?? current?.SortOrder ?? 0),
            cancellationToken);
    }

    public async Task<OperationResult> RemoveOptionGroupAsync(int id, int groupId, string version, CancellationToken cancellationToken = default)
    {
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        return await ApplyAsync(product, () => product.RemoveOptionGroup(groupId), cancellationToken);
    }

    public async Task<OperationResult> AddOptionValueAsync(int id, int groupId, OptionValueInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Kur, değişiklikten ÖNCE alınır: ilk alımda kur servisi aynı DbContext ile (işlem kaydı susturulmuş) kaydeder.
        var rates = await exchangeRates.EnsureAsync(cancellationToken);
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), input.Version))
        {
            return OperationResult.Conflict();
        }

        if (!TryBuildAdjustments(input, rates, out var adjustments, out var error))
        {
            return error!;
        }

        var swatch = NormalizeSwatch(input.SwatchHex);
        return await ApplyAsync(
            product,
            () =>
            {
                product.AddOptionValue(groupId, new LocalizedText(input.LabelEn, input.LabelTr), swatch, adjustments);
                ApplyRates(product, rates);
            },
            cancellationToken);
    }

    public async Task<OperationResult> UpdateOptionValueAsync(int id, int groupId, int valueId, OptionValueInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Kur, değişiklikten ÖNCE alınır: ilk alımda kur servisi aynı DbContext ile (işlem kaydı susturulmuş) kaydeder.
        var rates = await exchangeRates.EnsureAsync(cancellationToken);
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), input.Version))
        {
            return OperationResult.Conflict();
        }

        if (!TryBuildAdjustments(input, rates, out var adjustments, out var error))
        {
            return error!;
        }

        var swatch = NormalizeSwatch(input.SwatchHex);
        var currentOrder = product.OptionGroups.FirstOrDefault(g => g.Id == groupId)?.Values.FirstOrDefault(v => v.Id == valueId)?.SortOrder ?? 0;
        return await ApplyAsync(
            product,
            () =>
            {
                product.UpdateOptionValue(groupId, valueId, new LocalizedText(input.LabelEn, input.LabelTr), swatch, input.SortOrder ?? currentOrder, input.IsAvailable, adjustments);
                ApplyRates(product, rates);
            },
            cancellationToken);
    }

    /// <summary>Türkiye'nin TL fiyatı ve bölgeye özel fiyatlar. Hata varsa alanıyla döner; yoksa null.</summary>
    private async Task<OperationResult?> ApplyRegionalAsync(Product product, RegionPricesInput input, CancellationToken cancellationToken)
    {
        if (input.Turkey is not { } turkey)
        {
            product.UseConvertedPrice(Currency.TRY);
        }
        else if (PriceProblem(turkey, Currency.TRY) is { } turkeyProblem)
        {
            return OperationResult.Fail("Regional.Turkey", turkeyProblem);
        }
        else
        {
            product.SetPrice(Currency.TRY, turkey, null, isManual: true); // eski fiyat kurla ApplyUsdPricing'de eklenir
        }

        var zones = await db.ShippingZones.AsNoTracking().ToDictionaryAsync(z => z.Id, cancellationToken);
        for (var i = 0; i < input.Zones.Count; i++)
        {
            var row = input.Zones[i];
            if (!zones.TryGetValue(row.ZoneId, out var zone) || zone.Currency == Currency.TRY)
            {
                return OperationResult.Fail("Bölge bulunamadı; sayfayı yenileyip tekrar deneyin.");
            }

            if (row.Amount is { } amount && PriceProblem(amount, zone.Currency) is { } amountProblem)
            {
                return OperationResult.Fail($"Regional.Zones[{i}].Amount", amountProblem);
            }

            product.SetRegionPrice(zone.Id, row.Amount is { } own ? new Money(own, zone.Currency) : null);
        }

        return null;
    }

    // ---- Seçtiklerimiz (ana sayfa)

    private static readonly string FeaturedFullMessage =
        $"Seçtiklerimiz dolu ({FeaturedProducts.Max} ürün). Önce listeden bir ürünün yıldızını kaldırın.";

    public Task<int> CountFeaturedAsync(CancellationToken cancellationToken = default) =>
        db.Products.CountAsync(p => p.IsFeatured && p.Status == ProductStatus.Published, cancellationToken);

    public async Task<OperationResult> SetFeaturedAsync(int id, bool featured, CancellationToken cancellationToken = default)
    {
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (product.IsFeatured == featured)
        {
            return OperationResult.Success(id); // çift dokunuş ya da eski sekme: istenen durum zaten var
        }

        if (featured && product.Status != ProductStatus.Published)
        {
            return OperationResult.Fail("Sadece satıştaki ürünler Seçtiklerimiz'e eklenebilir.");
        }

        if (featured && await FeaturedIsFullAsync(cancellationToken))
        {
            return OperationResult.Fail(FeaturedFullMessage);
        }

        return await ApplyAsync(product, () => product.SetFeatured(featured), cancellationToken);
    }

    private async Task<bool> FeaturedIsFullAsync(CancellationToken cancellationToken) =>
        await CountFeaturedAsync(cancellationToken) >= FeaturedProducts.Max;

    // ---- Sıra (yukarı/aşağı)

    public async Task<OperationResult> MoveProductAsync(int id, MoveDirection direction, CancellationToken cancellationToken = default)
    {
        var categoryId = await db.Products.Where(p => p.Id == id).Select(p => (int?)p.CategoryId).FirstOrDefaultAsync(cancellationToken);
        if (categoryId is null)
        {
            return OperationResult.NotFound();
        }

        var siblings = await db.Products
            .Where(p => p.CategoryId == categoryId)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);

        SortOrdering.Move(siblings, p => p.Id == id, direction, p => p.SortOrder, (p, order) => p.SetSortOrder(order));
        return await SaveAsync(siblings.First(p => p.Id == id), cancellationToken);
    }

    public async Task<OperationResult> MoveOptionGroupAsync(int id, int groupId, MoveDirection direction, string version, CancellationToken cancellationToken = default)
    {
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        var order = product.OptionGroups.Select(g => g.Id).ToList();
        if (!MoveId(order, groupId, direction))
        {
            return OperationResult.Fail("Seçenek grubu bulunamadı.");
        }

        return await ApplyAsync(product, () => product.ReorderOptionGroups(order), cancellationToken);
    }

    public async Task<OperationResult> MoveOptionValueAsync(int id, int groupId, int valueId, MoveDirection direction, string version, CancellationToken cancellationToken = default)
    {
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        var group = product.OptionGroups.FirstOrDefault(g => g.Id == groupId);
        if (group is null)
        {
            return OperationResult.Fail("Seçenek grubu bulunamadı.");
        }

        var order = group.Values.Select(v => v.Id).ToList();
        if (!MoveId(order, valueId, direction))
        {
            return OperationResult.Fail("Seçenek değeri bulunamadı.");
        }

        return await ApplyAsync(product, () => product.ReorderOptionValues(groupId, order), cancellationToken);
    }

    /// <summary>Kimliği komşusuyla değiştirir; uçtaysa liste aynı kalır. Kimlik yoksa false.</summary>
    private static bool MoveId(List<int> order, int itemId, MoveDirection direction)
    {
        var index = order.IndexOf(itemId);
        if (index < 0)
        {
            return false;
        }

        var target = direction == MoveDirection.Up ? index - 1 : index + 1;
        if (target >= 0 && target < order.Count)
        {
            (order[index], order[target]) = (order[target], order[index]);
        }

        return true;
    }

    private async Task<int> NextSortOrderAsync(int categoryId, CancellationToken cancellationToken) =>
        (await db.Products.Where(p => p.CategoryId == categoryId).MaxAsync(p => (int?)p.SortOrder, cancellationToken) ?? -1) + 1;

    public async Task<OperationResult> RemoveOptionValueAsync(int id, int groupId, int valueId, string version, CancellationToken cancellationToken = default)
    {
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        return await ApplyAsync(product, () => product.RemoveOptionValue(groupId, valueId), cancellationToken);
    }

    // ---- Durum

    public async Task<OperationResult> ChangeStatusAsync(int id, ProductStatusChange change, string version, CancellationToken cancellationToken = default)
    {
        var product = await LoadAsync(id, cancellationToken);
        if (product is null)
        {
            return OperationResult.NotFound();
        }

        if (!RowVersions.TryExpect(db.Entry(product), version))
        {
            return OperationResult.Conflict();
        }

        return await ApplyAsync(
            product,
            () =>
            {
                switch (change)
                {
                    case ProductStatusChange.Publish:
                        product.Publish();
                        break;
                    case ProductStatusChange.Unpublish:
                        product.Unpublish();
                        break;
                    case ProductStatusChange.Archive:
                        product.Archive();
                        break;
                    default:
                        throw new DomainException("Bilinmeyen durum değişikliği.");
                }
            },
            cancellationToken);
    }

    // ---- Yardımcılar

    private Task<Product?> LoadAsync(int id, CancellationToken cancellationToken) =>
        db.Products
            .Include(p => p.Images)
            .Include(p => p.OptionGroups).ThenInclude(g => g.Values)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    /// <summary>Domain işlemini çalıştırır (DomainException → form hatası), sonra kaydeder.</summary>
    private async Task<OperationResult> ApplyAsync(Product product, Action mutation, CancellationToken cancellationToken)
    {
        try
        {
            mutation();
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }

        return await SaveAsync(product, cancellationToken);
    }

    private async Task<OperationResult> SaveAsync(Product product, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(product.Id);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult.Conflict();
        }
    }

    private async Task<OperationResult?> FindSlugConflictAsync(LocalizedText slug, int? excludeId, bool fromName, CancellationToken cancellationToken)
    {
        var others = db.Products.Where(p => excludeId == null || p.Id != excludeId);

        if (slug.En.Length > 0 && await others.AnyAsync(p => p.Slug.En == slug.En, cancellationToken))
        {
            return fromName
                ? OperationResult.Fail(nameof(ProductCreateInput.NameEn), "Bu adla bir ürün zaten var.")
                : OperationResult.Fail(nameof(ProductDetailsInput.SlugEn), "Bu İngilizce adres başka bir üründe kullanılıyor.");
        }

        if (slug.Tr.Length > 0 && await others.AnyAsync(p => p.Slug.Tr == slug.Tr, cancellationToken))
        {
            return fromName
                ? OperationResult.Fail(nameof(ProductCreateInput.NameTr), "Bu adla bir ürün zaten var.")
                : OperationResult.Fail(nameof(ProductDetailsInput.SlugTr), "Bu Türkçe adres başka bir üründe kullanılıyor.");
        }

        return null;
    }

    private async Task<UploadedImage> UploadSeekableAsync(Stream content, string fileName, CancellationToken cancellationToken)
    {
        if (content.CanSeek)
        {
            return await images.UploadAsync(content, fileName, cancellationToken);
        }

        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;
        return await images.UploadAsync(buffer, fileName, cancellationToken);
    }

    private async Task TryDeleteImageAsync(string publicId)
    {
        try
        {
            await images.DeleteAsync(publicId, CancellationToken.None);
        }
#pragma warning disable CA1031 // Depo temizliği ana işlemin sonucunu bozmamalı; hata sadece loglanır.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogImageDeleteFailed(ex, publicId);
        }
    }

    private static string? PriceProblem(decimal amount, Currency currency) =>
        amount <= 0 ? "Fiyat sıfırdan büyük olmalı; kullanmıyorsanız boş bırakın." : AmountProblem(amount, currency);

    private static string? AmountProblem(decimal amount, Currency currency)
    {
        if (decimal.Round(amount, Money.Decimals) != amount)
        {
            return $"{currency} tutarı en fazla {Money.Decimals} ondalık basamak içerebilir.";
        }

        return amount is < -MaxAmount or > MaxAmount ? $"{currency} tutarı çok büyük." : null;
    }

    private static string? NormalizeSwatch(string? swatchHex) =>
        string.IsNullOrWhiteSpace(swatchHex) ? null : swatchHex.Trim();

    /// <summary>Kur alınabildiyse TL/euro fiyatlarını ve seçenek farklarını dolardan hesaplar.</summary>
    private static void ApplyRates(Product product, ExchangeRates? rates)
    {
        if (rates is not null)
        {
            product.ApplyUsdPricing(rates);
        }
    }

    /// <summary>Seçenek fiyat farkı sadece dolar olarak alınır; kur varsa TL/euro karşılığı da hesaplanıp eklenir.</summary>
    private static bool TryBuildAdjustments(OptionValueInput input, ExchangeRates? rates, out List<Money> adjustments, out OperationResult? error)
    {
        adjustments = [];
        error = null;

        for (var i = 0; i < input.Adjustments.Count; i++)
        {
            var row = input.Adjustments[i];
            if (row.Currency != Currency.USD || row.Amount is not { } amount)
            {
                continue;
            }

            if (AmountProblem(amount, row.Currency) is { } problem)
            {
                error = OperationResult.Fail($"Adjustments[{i}].Amount", problem);
                return false;
            }

            adjustments.Add(new Money(amount, row.Currency));
            if (rates is not null)
            {
                adjustments.AddRange(UsdPricing.Derived.Select(c => new Money(UsdPricing.Convert(amount, c, rates), c)));
            }
        }

        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Görsel depodan silinemedi (kayıt yine de güncellendi): {PublicId}")]
    private partial void LogImageDeleteFailed(Exception exception, string publicId);
}
