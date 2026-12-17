using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Common;
using CrochetSweett.Application.Content;
using CrochetSweett.Application.Images;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Content;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Content;

internal sealed partial class HomeSlideService(AppDbContext db, IImageService images, ILogger<HomeSlideService> logger) : IHomeSlideService
{
    // ---- Vitrin

    public async Task<IReadOnlyList<HomeSlideView>> ListActiveAsync(string culture, CancellationToken cancellationToken = default)
    {
        var turkish = string.Equals(culture, "tr", StringComparison.OrdinalIgnoreCase);
        var slides = await db.HomeSlides.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
            .Take(HomeSlide.MaxSlides)
            .ToListAsync(cancellationToken);
        if (slides.Count == 0)
        {
            return [];
        }

        var categoryIds = slides.Where(s => s.Link == SlideLink.Category).Select(s => s.LinkTargetId!.Value).ToList();
        var productIds = slides.Where(s => s.Link == SlideLink.Product).Select(s => s.LinkTargetId!.Value).ToList();

        // Sadece görünen hedefler: gizli kategori / yayında olmayan ürün → "Tüm ürünler".
        var categorySlugs = await db.Categories.AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id) && c.IsVisible)
            .Select(c => new { c.Id, Slug = turkish ? c.Slug.Tr : c.Slug.En })
            .ToDictionaryAsync(c => c.Id, c => c.Slug, cancellationToken);
        var productSlugs = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && p.Status == ProductStatus.Published)
            .Select(p => new { p.Id, Slug = turkish ? p.Slug.Tr : p.Slug.En })
            .ToDictionaryAsync(p => p.Id, p => p.Slug, cancellationToken);

        return [.. slides.Select(s =>
        {
            var link = s.Link;
            string? slug = null;
            if (link == SlideLink.Category && !categorySlugs.TryGetValue(s.LinkTargetId!.Value, out slug))
            {
                link = SlideLink.AllProducts;
            }
            else if (link == SlideLink.Product && !productSlugs.TryGetValue(s.LinkTargetId!.Value, out slug))
            {
                link = SlideLink.AllProducts;
            }

            return new HomeSlideView(
                s.Id,
                images.GetUrl(s.ImagePublicId, ImageSize.Detail),
                s.ImageWidth,
                s.ImageHeight,
                s.Title.Get(culture),
                s.Text.Get(culture),
                s.ButtonLabel.Get(culture),
                link,
                string.IsNullOrEmpty(slug) ? null : slug)
            {
                FocusX = s.FocusX,
                FocusY = s.FocusY,
            };
        })];
    }

    // ---- Admin

    public async Task<IReadOnlyList<HomeSlideAdminItem>> ListForAdminAsync(CancellationToken cancellationToken = default)
    {
        var slides = await db.HomeSlides.AsNoTracking().OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync(cancellationToken);
        var names = await TargetNamesAsync(slides, cancellationToken);
        return [.. slides.Select(s => ToAdmin(s, names))];
    }

    public async Task<HomeSlideAdminItem?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var slide = await db.HomeSlides.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (slide is null)
        {
            return null;
        }

        return ToAdmin(slide, await TargetNamesAsync([slide], cancellationToken));
    }

    public async Task<OperationResult> CreateAsync(HomeSlideInput input, Stream? image, string? fileName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (await db.HomeSlides.CountAsync(cancellationToken) >= HomeSlide.MaxSlides)
        {
            return OperationResult.Fail($"Vitrinde en fazla {HomeSlide.MaxSlides} görsel olabilir. Yenisini eklemek için birini silin.");
        }

        var check = await ValidateAsync(input, cancellationToken);
        if (check is not null)
        {
            return check;
        }

        // Metin kuralları fotoğraf yüklenmeden denetlenir (hatalı formda depoya boşuna dosya gitmesin).
        var rules = CheckRules(input);
        if (rules is not null)
        {
            return rules;
        }

        if (image is null || string.IsNullOrEmpty(fileName))
        {
            return OperationResult.Fail("Image", "Vitrin için bir fotoğraf seçin.");
        }

        var uploaded = await UploadAsync(image, fileName, cancellationToken);
        if (uploaded.Error is not null)
        {
            return uploaded.Error;
        }

        try
        {
            var slide = HomeSlide.Create(uploaded.Image!.PublicId, uploaded.Image.Width, uploaded.Image.Height);
            Apply(slide, input, input.SortOrder ?? (await db.HomeSlides.MaxAsync(s => (int?)s.SortOrder, cancellationToken) ?? -1) + 1);
            db.HomeSlides.Add(slide);
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(slide.Id);
        }
        catch (DomainException ex)
        {
            await TryDeleteAsync(uploaded.Image!.PublicId);
            return OperationResult.Fail(ex.Message);
        }
    }

    public async Task<OperationResult> UpdateAsync(int id, HomeSlideInput input, Stream? image, string? fileName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var slide = await db.HomeSlides.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (slide is null)
        {
            return OperationResult.NotFound();
        }

        var check = await ValidateAsync(input, cancellationToken);
        if (check is not null)
        {
            return check;
        }

        var rules = CheckRules(input);
        if (rules is not null)
        {
            return rules;
        }

        string? uploadedId = null;
        string? previous = null;
        if (image is not null && !string.IsNullOrEmpty(fileName))
        {
            var uploaded = await UploadAsync(image, fileName, cancellationToken);
            if (uploaded.Error is not null)
            {
                return uploaded.Error;
            }

            uploadedId = uploaded.Image!.PublicId;
            previous = slide.ReplaceImage(uploaded.Image.PublicId, uploaded.Image.Width, uploaded.Image.Height);
        }

        try
        {
            Apply(slide, input, input.SortOrder ?? slide.SortOrder);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DomainException ex)
        {
            await TryDeleteAsync(uploadedId);
            return OperationResult.Fail(ex.Message);
        }

        await TryDeleteAsync(previous);
        return OperationResult.Success(slide.Id);
    }

    public async Task<OperationResult> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var slide = await db.HomeSlides.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (slide is null)
        {
            return OperationResult.NotFound();
        }

        db.HomeSlides.Remove(slide);
        await db.SaveChangesAsync(cancellationToken);
        await TryDeleteAsync(slide.ImagePublicId);
        return OperationResult.Success(id);
    }

    public async Task<OperationResult> MoveAsync(int id, MoveDirection direction, CancellationToken cancellationToken = default)
    {
        var all = await db.HomeSlides.OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync(cancellationToken);
        if (!SortOrdering.Move(all, s => s.Id == id, direction, s => s.SortOrder, (s, order) => s.SetSortOrder(order)))
        {
            return OperationResult.NotFound();
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(id);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult.Conflict();
        }
    }

    // ---- Yardımcılar

    private static void Apply(HomeSlide slide, HomeSlideInput input, int sortOrder)
    {
        if (input.FocusX is { } fx && input.FocusY is { } fy)
        {
            slide.SetFocus(fx, fy);
        }

        slide.Update(
            new LocalizedText(input.TitleEn ?? string.Empty, input.TitleTr ?? string.Empty),
            new LocalizedText(input.TextEn ?? string.Empty, input.TextTr ?? string.Empty),
            new LocalizedText(input.ButtonEn ?? string.Empty, input.ButtonTr ?? string.Empty),
            input.Link,
            input.Link switch
            {
                SlideLink.Category => input.CategoryId,
                SlideLink.Product => input.ProductId,
                _ => null,
            },
            sortOrder,
            input.IsActive);
    }

    /// <summary>Domain kurallarını kayıt dışı bir kopya üzerinde dener; hata mesajını döner.</summary>
    private static OperationResult? CheckRules(HomeSlideInput input)
    {
        try
        {
            Apply(HomeSlide.Create("probe", 1, 1), input, 0);
            return null;
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    /// <summary>Seçilen kategori/ürün var mı (silinmiş kimlik gönderilmesin).</summary>
    private async Task<OperationResult?> ValidateAsync(HomeSlideInput input, CancellationToken cancellationToken)
    {
        if (input.Link == SlideLink.Category && input.CategoryId is { } categoryId
            && !await db.Categories.AnyAsync(c => c.Id == categoryId, cancellationToken))
        {
            return OperationResult.Fail(nameof(HomeSlideInput.CategoryId), "Seçilen kategori bulunamadı.");
        }

        if (input.Link == SlideLink.Product && input.ProductId is { } productId
            && !await db.Products.AnyAsync(p => p.Id == productId, cancellationToken))
        {
            return OperationResult.Fail(nameof(HomeSlideInput.ProductId), "Seçilen ürün bulunamadı.");
        }

        return null;
    }

    private async Task<(UploadedImage? Image, OperationResult? Error)> UploadAsync(Stream content, string fileName, CancellationToken cancellationToken)
    {
        try
        {
            await using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            buffer.Position = 0;
            return (await images.UploadAsync(buffer, fileName, cancellationToken), null);
        }
        catch (InvalidImageException ex)
        {
            return (null, OperationResult.Fail("Image", ex.Message));
        }
    }

    private async Task<Dictionary<(SlideLink, int), string>> TargetNamesAsync(IReadOnlyList<HomeSlide> slides, CancellationToken cancellationToken)
    {
        var categoryIds = slides.Where(s => s.Link == SlideLink.Category && s.LinkTargetId is not null).Select(s => s.LinkTargetId!.Value).ToList();
        var productIds = slides.Where(s => s.Link == SlideLink.Product && s.LinkTargetId is not null).Select(s => s.LinkTargetId!.Value).ToList();
        var names = new Dictionary<(SlideLink, int), string>();
        foreach (var c in await db.Categories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).Select(c => new { c.Id, c.Name.Tr }).ToListAsync(cancellationToken))
        {
            names[(SlideLink.Category, c.Id)] = c.Tr;
        }

        foreach (var p in await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).Select(p => new { p.Id, p.Name.Tr }).ToListAsync(cancellationToken))
        {
            names[(SlideLink.Product, p.Id)] = p.Tr;
        }

        return names;
    }

    private HomeSlideAdminItem ToAdmin(HomeSlide s, Dictionary<(SlideLink, int), string> names)
    {
        var target = s.Link switch
        {
            SlideLink.AllProducts => "Tüm ürünler",
            SlideLink.CustomOrder => "Özel sipariş",
            _ when s.LinkTargetId is { } id && names.TryGetValue((s.Link, id), out var name) => name,
            _ => "(silinmiş)",
        };

        return new HomeSlideAdminItem(
            s.Id,
            images.GetUrl(s.ImagePublicId, ImageSize.Thumb),
            new HomeSlideInput
            {
                FocusX = s.FocusX,
                FocusY = s.FocusY,
                TitleTr = s.Title.Tr,
                TitleEn = s.Title.En,
                TextTr = s.Text.Tr,
                TextEn = s.Text.En,
                ButtonTr = s.ButtonLabel.Tr,
                ButtonEn = s.ButtonLabel.En,
                Link = s.Link,
                CategoryId = s.Link == SlideLink.Category ? s.LinkTargetId : null,
                ProductId = s.Link == SlideLink.Product ? s.LinkTargetId : null,
                SortOrder = s.SortOrder,
                IsActive = s.IsActive,
            },
            target)
        {
            EditorUrl = images.GetUrl(s.ImagePublicId, ImageSize.Detail),
        };
    }

    private async Task TryDeleteAsync(string? publicId)
    {
        if (publicId is null)
        {
            return;
        }

        try
        {
            await images.DeleteAsync(publicId, CancellationToken.None);
        }
#pragma warning disable CA1031 // Depo temizliği ana işlemin sonucunu bozmamalı.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogImageDeleteFailed(ex, publicId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Vitrin görseli depodan silinemedi: {PublicId}")]
    private partial void LogImageDeleteFailed(Exception exception, string publicId);
}
