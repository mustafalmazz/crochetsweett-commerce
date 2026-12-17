using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Images;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Catalog;

/// <summary>Scoped: görünür kategori listesi istek boyunca bir kez okunur (düzen + sayfa aynı listeyi kullanır).</summary>
internal sealed class CategoryCatalog(AppDbContext db, IImageService images) : ICategoryCatalog
{
    private readonly Dictionary<bool, IReadOnlyList<CategoryView>> _visibleCache = [];
    private readonly Dictionary<bool, IReadOnlyList<CategoryTile>> _tileCache = [];

    public async Task<IReadOnlyList<CategoryTile>> ListWithProductsAsync(string culture, CancellationToken cancellationToken = default)
    {
        var turkish = IsTurkish(culture);
        if (_tileCache.TryGetValue(turkish, out var cached))
        {
            return cached;
        }

        var visible = await ListVisibleAsync(culture, cancellationToken);
        var ids = visible.Select(c => c.Id).ToList();
        var chosen = await db.Categories.AsNoTracking()
            .Where(c => ids.Contains(c.Id) && c.CoverProductId != null)
            .ToDictionaryAsync(c => c.Id, c => c.CoverProductId!.Value, cancellationToken);

        // Kategori sayfasındaki sırayla (SortOrder, Id); kapak için ilk fotoğrafı yeter.
        var products = await db.Products.AsNoTracking()
            .Where(p => p.Status == ProductStatus.Published && ids.Contains(p.CategoryId))
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.CategoryId,
                Image = p.Images.OrderBy(i => i.SortOrder).Select(i => new { i.PublicId, i.CropX, i.CropY, i.CropWidth, i.CropHeight }).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var tiles = new List<CategoryTile>();
        foreach (var category in visible)
        {
            var inCategory = products.Where(p => p.CategoryId == category.Id).ToList();
            if (inCategory.Count == 0)
            {
                continue;
            }

            var cover = (chosen.TryGetValue(category.Id, out var coverId) ? inCategory.FirstOrDefault(p => p.Id == coverId && p.Image is not null) : null)
                ?? inCategory.FirstOrDefault(p => p.Image is not null);
            var crop = cover?.Image is { } i ? ImageCrop.From(i.CropX, i.CropY, i.CropWidth, i.CropHeight) : null;
            tiles.Add(new CategoryTile(
                category.Id,
                category.Name,
                category.Slug,
                category.AlternateSlug,
                cover?.Image is null ? null : images.GetUrl(cover.Image.PublicId, ImageSize.Card, crop),
                cover?.Image is null ? null : images.GetPlaceholderUrl(cover.Image.PublicId, crop)));
        }

        _tileCache[turkish] = tiles;
        return tiles;
    }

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
