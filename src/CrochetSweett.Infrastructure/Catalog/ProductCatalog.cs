using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.Infrastructure.Catalog;

// GÖREV: developer ajanı dolduracak. Kalıp: CategoryCatalog.
// Bağımlılıklar: (AppDbContext db, ICategoryCatalog categories, IImageService images) — birincil kurucuya eklenecek.
internal sealed class ProductCatalog : IProductCatalog
{
    public Task<IReadOnlyList<ProductCard>> ListByCategoryAsync(string culture, int categoryId, Currency currency, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<IReadOnlyList<ProductCard>> ListFeaturedAsync(string culture, Currency currency, int take, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<ProductDetail?> FindBySlugAsync(string culture, string slug, Currency currency, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<Money?> QuoteAsync(int productId, Currency currency, IReadOnlyCollection<int> selectedValueIds, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
