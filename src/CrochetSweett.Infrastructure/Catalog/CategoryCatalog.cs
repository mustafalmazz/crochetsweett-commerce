using CrochetSweett.Application.Catalog;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Catalog;

/// <summary>Scoped: görünür kategori listesi istek boyunca bir kez okunur (düzen + sayfa aynı listeyi kullanır).</summary>
internal sealed class CategoryCatalog(AppDbContext db) : ICategoryCatalog
{
    private readonly Dictionary<bool, IReadOnlyList<CategoryView>> _visibleCache = [];

    public async Task<IReadOnlyList<CategoryView>> ListVisibleAsync(string culture, CancellationToken cancellationToken = default)
    {
        var turkish = IsTurkish(culture);
        if (_visibleCache.TryGetValue(turkish, out var cached))
        {
            return cached;
        }

        var list = await db.Categories
            .AsNoTracking()
            .Where(c => c.IsVisible)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
            .Select(c => new CategoryView(
                c.Id,
                turkish ? c.Name.Tr : c.Name.En,
                turkish ? c.Slug.Tr : c.Slug.En,
                turkish ? c.Slug.En : c.Slug.Tr))
            .ToListAsync(cancellationToken);

        _visibleCache[turkish] = list;
        return list;
    }

    public async Task<CategoryView?> FindBySlugAsync(string culture, string slug, CancellationToken cancellationToken = default)
    {
        var visible = await ListVisibleAsync(culture, cancellationToken);
        return visible.FirstOrDefault(c => string.Equals(c.Slug, slug, StringComparison.Ordinal));
    }

    internal static bool IsTurkish(string culture) => culture.StartsWith("tr", StringComparison.OrdinalIgnoreCase);
}
