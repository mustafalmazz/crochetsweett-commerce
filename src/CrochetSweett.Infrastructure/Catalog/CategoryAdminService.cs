using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Common;
using CrochetSweett.Application.Images;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Catalog;

/// <summary>
/// ÖRNEK MODÜL. Yeni admin servisleri bu kalıbı izler:
///  1. Girdi normalize edilir (trim, boş slug → addan üret).
///  2. Veritabanı gerektiren kurallar (benzersizlik) burada, alan bazlı hata ile denetlenir.
///  3. İş kuralları domain metotlarında; DomainException form geneli hataya çevrilir.
///  4. Okumalarda AsNoTracking + projeksiyon; entity view'a taşınmaz.
/// </summary>
internal sealed class CategoryAdminService(AppDbContext db, IImageService images) : ICategoryAdminService
{
    public async Task<IReadOnlyList<CategoryListItem>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
            .Select(c => new CategoryListItem(
                c.Id,
                c.Name.Tr,
                c.Name.En,
                c.SortOrder,
                c.IsVisible,
                db.Products.Count(p => p.CategoryId == c.Id)))
            .ToListAsync(cancellationToken);

    public async Task<CategoryInput?> GetForEditAsync(int id, CancellationToken cancellationToken = default) =>
        await db.Categories
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CategoryInput
            {
                NameEn = c.Name.En,
                NameTr = c.Name.Tr,
                SlugEn = c.Slug.En,
                SlugTr = c.Slug.Tr,
                SortOrder = c.SortOrder,
                IsVisible = c.IsVisible,
                CoverProductId = c.CoverProductId,
            })
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CategoryCoverOption>> ListCoverOptionsAsync(int id, CancellationToken cancellationToken = default)
    {
        var rows = await db.Products
            .AsNoTracking()
            .Where(p => p.CategoryId == id && p.Status != ProductStatus.Archived && p.Images.Any())
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                Name = p.Name.Tr,
                Published = p.Status == ProductStatus.Published,
                Image = p.Images.OrderBy(i => i.SortOrder).Select(i => new { i.PublicId, i.CropX, i.CropY, i.CropWidth, i.CropHeight }).First(),
            })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => new CategoryCoverOption(
            r.Id,
            r.Name,
            images.GetUrl(r.Image.PublicId, ImageSize.Thumb, ImageCrop.From(r.Image.CropX, r.Image.CropY, r.Image.CropWidth, r.Image.CropHeight)),
            r.Published))];
    }

    public async Task<OperationResult> CreateAsync(CategoryInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var (name, slug) = Normalize(input);
        if (await FindSlugConflictAsync(slug, excludeId: null, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        try
        {
            var sortOrder = input.SortOrder ?? (await db.Categories.MaxAsync(c => (int?)c.SortOrder, cancellationToken) ?? -1) + 1;
            var category = Category.Create(name, slug, sortOrder, input.IsVisible);
            db.Categories.Add(category);
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(category.Id);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    public async Task<OperationResult> UpdateAsync(int id, CategoryInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null)
        {
            return OperationResult.NotFound();
        }

        var (name, slug) = Normalize(input);
        if (await FindSlugConflictAsync(slug, excludeId: id, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        try
        {
            category.Update(name, slug, input.SortOrder ?? category.SortOrder, input.IsVisible);
            category.SetCoverProduct(input.CoverProductId);
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(category.Id);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    public async Task<OperationResult> MoveAsync(int id, MoveDirection direction, CancellationToken cancellationToken = default)
    {
        var all = await db.Categories.OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToListAsync(cancellationToken);
        if (!SortOrdering.Move(all, c => c.Id == id, direction, c => c.SortOrder, (c, order) => c.SetSortOrder(order)))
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

    private static (LocalizedText Name, LocalizedText Slug) Normalize(CategoryInput input)
    {
        var name = new LocalizedText(input.NameEn, input.NameTr);
        var slug = new LocalizedText(
            string.IsNullOrWhiteSpace(input.SlugEn) ? Slug.From(name.En) : input.SlugEn.Trim(),
            string.IsNullOrWhiteSpace(input.SlugTr) ? Slug.From(name.Tr) : input.SlugTr.Trim());
        return (name, slug);
    }

    private async Task<OperationResult?> FindSlugConflictAsync(LocalizedText slug, int? excludeId, CancellationToken cancellationToken)
    {
        var others = db.Categories.Where(c => excludeId == null || c.Id != excludeId);

        if (slug.En.Length > 0 && await others.AnyAsync(c => c.Slug.En == slug.En, cancellationToken))
        {
            return OperationResult.Fail(nameof(CategoryInput.SlugEn), "Bu İngilizce adres başka bir kategoride kullanılıyor.");
        }

        if (slug.Tr.Length > 0 && await others.AnyAsync(c => c.Slug.Tr == slug.Tr, cancellationToken))
        {
            return OperationResult.Fail(nameof(CategoryInput.SlugTr), "Bu Türkçe adres başka bir kategoride kullanılıyor.");
        }

        return null;
    }
}
