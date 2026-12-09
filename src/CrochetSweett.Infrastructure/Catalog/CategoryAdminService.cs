using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Common;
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
internal sealed class CategoryAdminService(AppDbContext db) : ICategoryAdminService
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
            })
            .FirstOrDefaultAsync(cancellationToken);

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
            var category = Category.Create(name, slug, input.SortOrder, input.IsVisible);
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
            category.Update(name, slug, input.SortOrder, input.IsVisible);
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(category.Id);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(ex.Message);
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
