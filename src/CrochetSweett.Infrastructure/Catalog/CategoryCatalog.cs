using CrochetSweett.Application.Catalog;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Catalog;

internal sealed class CategoryCatalog(AppDbContext db) : ICategoryCatalog
{
    public async Task<IReadOnlyList<CategoryView>> ListVisibleAsync(string culture, CancellationToken cancellationToken = default)
    {
        var turkish = IsTurkish(culture);
        return await db.Categories
            .AsNoTracking()
            .Where(c => c.IsVisible)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
            .Select(c => new CategoryView(
                c.Id,
                turkish ? c.Name.Tr : c.Name.En,
                turkish ? c.Slug.Tr : c.Slug.En,
                turkish ? c.Slug.En : c.Slug.Tr))
            .ToListAsync(cancellationToken);
    }

    public async Task<CategoryView?> FindBySlugAsync(string culture, string slug, CancellationToken cancellationToken = default)
    {
        var turkish = IsTurkish(culture);
        return await db.Categories
            .AsNoTracking()
            .Where(c => c.IsVisible && (turkish ? c.Slug.Tr == slug : c.Slug.En == slug))
            .Select(c => new CategoryView(
                c.Id,
                turkish ? c.Name.Tr : c.Name.En,
                turkish ? c.Slug.Tr : c.Slug.En,
                turkish ? c.Slug.En : c.Slug.Tr))
            .FirstOrDefaultAsync(cancellationToken);
    }

    internal static bool IsTurkish(string culture) => culture.StartsWith("tr", StringComparison.OrdinalIgnoreCase);
}
