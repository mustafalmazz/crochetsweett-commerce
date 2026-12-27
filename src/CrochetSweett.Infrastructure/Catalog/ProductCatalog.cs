using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Images;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Catalog;

/// <summary>Vitrin ürün okuma. Sadece yayındaki ürünler ve görünür kategoriler; tüm okumalar izlemesiz.</summary>
internal sealed class ProductCatalog(AppDbContext db, ICategoryCatalog categories, IImageService images, TimeProvider time) : IProductCatalog
{
    public async Task<IReadOnlyList<ProductCard>> ListByCategoryAsync(string culture, int categoryId, Market market, CancellationToken cancellationToken = default)
    {
        var visible = await categories.ListVisibleAsync(culture, cancellationToken);
        if (!visible.Any(c => c.Id == categoryId))
        {
            return [];
        }

        var turkish = CategoryCatalog.IsTurkish(culture);
        var rows = await Project(
                Published(market).Where(p => p.CategoryId == categoryId).OrderBy(p => p.SortOrder).ThenBy(p => p.Id),
                turkish,
                market)
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => ToCard(r, market))];
    }

    public async Task<IReadOnlyList<ProductCard>> ListFeaturedAsync(string culture, Market market, int take, CancellationToken cancellationToken = default)
    {
        if (take <= 0)
        {
            return [];
        }

        var visible = await categories.ListVisibleAsync(culture, cancellationToken);
        var visibleIds = visible.Select(c => c.Id).ToList();
        if (visibleIds.Count == 0)
        {
            return [];
        }

        var turkish = CategoryCatalog.IsTurkish(culture);
        var baseQuery = Published(market).Where(p => visibleIds.Contains(p.CategoryId));

        var featured = await Project(
                baseQuery.Where(p => p.IsFeatured).OrderBy(p => p.SortOrder).ThenBy(p => p.Id).Take(take),
                turkish,
                market)
            .ToListAsync(cancellationToken);

        var rows = featured;
        if (rows.Count < take)
        {
            var remaining = take - rows.Count;
            var newest = await Project(
                    baseQuery.Where(p => !p.IsFeatured).OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(remaining),
                    turkish,
                    market)
                .ToListAsync(cancellationToken);
            rows = [.. rows, .. newest];
        }

        return [.. rows.Select(r => ToCard(r, market))];
    }

    /// <summary>En çok satanlarda bakılan en fazla ürün (küçük katalog; hepsi bellekte süzülür).</summary>
    private const int BestsellerScan = 60;

    public async Task<HomeShelf> GetHomeShelfAsync(string culture, Market market, IReadOnlyCollection<int> excludeIds, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(excludeIds);
        if (take <= 0)
        {
            return HomeShelf.Empty;
        }

        var visible = await categories.ListVisibleAsync(culture, cancellationToken);
        var visibleIds = visible.Select(c => c.Id).ToList();
        if (visibleIds.Count == 0)
        {
            return HomeShelf.Empty;
        }

        var turkish = CategoryCatalog.IsTurkish(culture);
        var candidates = Published(market).Where(p => visibleIds.Contains(p.CategoryId));
        var excluded = excludeIds.ToList();

        // En çok satanlar: ödenmiş (iptal/iade edilmemiş) siparişlerdeki adet. "Satılan ürün" sayısı ilk sıradakiler dahil sayılır.
        var since = time.GetUtcNow().AddDays(-HomeShelf.BestsellerDays);
        OrderStatus[] sold = [OrderStatus.Paid, OrderStatus.InProduction, OrderStatus.Shipped, OrderStatus.Delivered];
        var ranking = await db.Orders.AsNoTracking()
            .Where(o => sold.Contains(o.Status) && o.CreatedAt >= since)
            .SelectMany(o => o.Lines)
            .Where(l => l.ProductId != null)
            .GroupBy(l => l.ProductId!.Value)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(l => l.Quantity) })
            .OrderByDescending(r => r.Quantity).ThenBy(r => r.ProductId)
            .Take(BestsellerScan)
            .ToListAsync(cancellationToken);

        // Satılmış ama artık yayında olmayan (ya da bu para biriminde fiyatı olmayan) ürünler sayılmaz.
        var rankedIds = ranking.Select(r => r.ProductId).ToList();
        var sellable = await candidates.Where(p => rankedIds.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        rankedIds = [.. rankedIds.Where(sellable.Contains)];

        if (rankedIds.Count >= HomeShelf.MinBestsellers)
        {
            var ids = rankedIds.Where(id => !excluded.Contains(id)).Take(take).ToList();
            var rows = await Project(candidates.Where(p => ids.Contains(p.Id)), turkish, market).ToListAsync(cancellationToken);
            var ordered = rows.OrderBy(r => ids.IndexOf(r.Id)).Select(r => ToCard(r, market)).ToList();
            return ordered.Count >= HomeShelf.MinProducts ? new HomeShelf(HomeShelfKind.Bestsellers, ordered) : HomeShelf.Empty;
        }

        var newest = await Project(
                candidates.Where(p => !excluded.Contains(p.Id)).OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(take),
                turkish,
                market)
            .ToListAsync(cancellationToken);
        return newest.Count >= HomeShelf.MinProducts
            ? new HomeShelf(HomeShelfKind.NewArrivals, [.. newest.Select(r => ToCard(r, market))])
            : HomeShelf.Empty;
    }

    public async Task<IReadOnlyList<ProductCard>> ListRelatedAsync(string culture, int productId, int categoryId, Market market, int take, CancellationToken cancellationToken = default)
    {
        if (take <= 0)
        {
            return [];
        }

        var visible = await categories.ListVisibleAsync(culture, cancellationToken);
        var visibleIds = visible.Select(c => c.Id).ToList();
        if (visibleIds.Count == 0)
        {
            return [];
        }

        var turkish = CategoryCatalog.IsTurkish(culture);
        var others = Published(market).Where(p => p.Id != productId && visibleIds.Contains(p.CategoryId));
        var rows = await Project(
                others.Where(p => p.CategoryId == categoryId).OrderByDescending(p => p.IsFeatured).ThenBy(p => p.SortOrder).ThenBy(p => p.Id).Take(take),
                turkish,
                market)
            .ToListAsync(cancellationToken);

        if (rows.Count < take)
        {
            var more = await Project(
                    others.Where(p => p.CategoryId != categoryId).OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.CreatedAt).ThenBy(p => p.Id).Take(take - rows.Count),
                    turkish,
                    market)
                .ToListAsync(cancellationToken);
            rows = [.. rows, .. more];
        }

        return [.. rows.Select(r => ToCard(r, market))];
    }

    public async Task<ProductDetail?> FindBySlugAsync(string culture, string slug, Market market, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }

        var turkish = CategoryCatalog.IsTurkish(culture);
        var query = Published(market);
        query = turkish ? query.Where(p => p.Slug.Tr == slug) : query.Where(p => p.Slug.En == slug);

        var product = await query
            .Include(p => p.Images)
            .Include(p => p.OptionGroups).ThenInclude(g => g.Values)
            .AsSplitQuery()
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);
        if (product is null)
        {
            return null;
        }

        var visible = await categories.ListVisibleAsync(culture, cancellationToken);
        var category = visible.FirstOrDefault(c => c.Id == product.CategoryId);
        if (category is null || product.PriceIn(market) is not { } price)
        {
            return null;
        }

        return BuildDetail(product, turkish, market, category, price.Price, price.CompareAt);
    }

    private ProductDetail BuildDetail(Product product, bool turkish, Market market, CategoryView category, Money price, Money? compareAt)
    {
        var name = Pick(product.Name, turkish);
        var imageViews = product.Images
            .Select(i => new ProductImageView(
                images.GetUrl(i.PublicId, ImageSize.Gallery, i.Crop),
                images.GetUrl(i.PublicId, ImageSize.Thumb, i.Crop),
                i.Width,
                i.Height,
                AltOrName(Pick(i.Alt, turkish), name))
            {
                ZoomUrl = images.GetUrl(i.PublicId, ImageSize.Zoom, i.Crop),
                PlaceholderUrl = images.GetPlaceholderUrl(i.PublicId, i.Crop),
            })
            .ToList();

        var options = product.OptionGroups
            .Where(g => g.Values.Any(v => v.IsAvailable))
            .Select(g => new OptionGroupView(
                g.Id,
                Pick(g.Name, turkish),
                g.Display,
                g.IsRequired,
                [.. g.Values.Select(v => new OptionValueView(v.Id, Pick(v.Label, turkish), v.SwatchHex, v.IsAvailable, market.Adjust(v.AdjustmentIn(market.Currency))))]))
            .ToList();

        return new ProductDetail(
            product.Id,
            name,
            Pick(product.Slug, turkish),
            Pick(product.Slug, !turkish),
            Pick(product.Description, turkish),
            Pick(product.CareNotes, turkish),
            category,
            price,
            compareAt,
            product.ProductionDaysMin,
            product.ProductionDaysMax,
            imageViews,
            options)
        {
            SizeInfo = Pick(product.SizeInfo, turkish),
            CraftHours = product.CraftHours,
        };
    }

    public async Task<Money?> QuoteAsync(int productId, Market market, IReadOnlyCollection<int> selectedValueIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selectedValueIds);

        var product = await db.Products
            .Include(p => p.OptionGroups).ThenInclude(g => g.Values)
            .AsSplitQuery()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == productId && p.Status == ProductStatus.Published, cancellationToken);
        if (product is null)
        {
            return null;
        }

        try
        {
            return product.CalculateUnitPrice(market, selectedValueIds);
        }
        catch (DomainException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<ProductCard>> ListAllAsync(string culture, Market market, CancellationToken cancellationToken = default)
    {
        var visible = await categories.ListVisibleAsync(culture, cancellationToken);
        var visibleIds = visible.Select(c => c.Id).ToList();
        if (visibleIds.Count == 0)
        {
            return [];
        }

        var categoryOrder = visible.Select((c, index) => (c.Id, index)).ToDictionary(x => x.Id, x => x.index);
        var keys = await Published(market)
            .Where(p => visibleIds.Contains(p.CategoryId))
            .Select(p => new { p.Id, p.CategoryId, p.IsFeatured, p.SortOrder })
            .ToListAsync(cancellationToken);
        var orderedIds = keys
            .OrderByDescending(k => k.IsFeatured)
            .ThenBy(k => categoryOrder[k.CategoryId])
            .ThenBy(k => k.SortOrder)
            .ThenBy(k => k.Id)
            .Select(k => k.Id)
            .ToList();
        if (orderedIds.Count == 0)
        {
            return [];
        }

        var turkish = CategoryCatalog.IsTurkish(culture);
        var rows = await Project(Published(market).Where(p => orderedIds.Contains(p.Id)), turkish, market)
            .ToListAsync(cancellationToken);
        var byId = rows.ToDictionary(r => r.Id);

        return [.. orderedIds.Where(byId.ContainsKey).Select(id => ToCard(byId[id], market))];
    }

    public async Task<IReadOnlyList<ProductCard>> SearchAsync(string culture, string? query, Market market, int take, CancellationToken cancellationToken = default)
    {
        var tokens = SearchText.Tokens(query);
        if (tokens.Count == 0 || take <= 0)
        {
            return [];
        }

        var visible = await categories.ListVisibleAsync(culture, cancellationToken);
        if (visible.Count == 0)
        {
            return [];
        }

        // El yapımı bir dükkânın ürün sayısı küçük: adlar belleğe alınıp sadeleştirilerek eşleştirilir (SQL collation'ına
        // bağlı kalmadan "canta" → "Çanta", "isik" → "Işık").
        var categoryNames = visible.ToDictionary(c => c.Id, c => SearchText.Fold(c.Name));
        var visibleIds = categoryNames.Keys.ToList();
        var turkish = CategoryCatalog.IsTurkish(culture);
        var candidates = await Published(market)
            .Where(p => visibleIds.Contains(p.CategoryId))
            .Select(p => new { p.Id, p.CategoryId, p.IsFeatured, p.SortOrder, Primary = turkish ? p.Name.Tr : p.Name.En, Other = turkish ? p.Name.En : p.Name.Tr })
            .ToListAsync(cancellationToken);

        var ranked = candidates
            .Select(c => new
            {
                c.Id,
                c.IsFeatured,
                c.SortOrder,
                Score = Math.Max(
                    SearchText.Score(tokens, SearchText.Fold(c.Primary), categoryNames[c.CategoryId]),
                    SearchText.Score(tokens, SearchText.Fold(c.Other), categoryNames[c.CategoryId])),
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.IsFeatured)
            .ThenBy(x => x.SortOrder)
            .ThenBy(x => x.Id)
            .Take(take)
            .Select(x => x.Id)
            .ToList();
        if (ranked.Count == 0)
        {
            return [];
        }

        var rows = await Project(Published(market).Where(p => ranked.Contains(p.Id)), turkish, market).ToListAsync(cancellationToken);
        var byId = rows.ToDictionary(r => r.Id);
        return [.. ranked.Where(byId.ContainsKey).Select(id => ToCard(byId[id], market))];
    }

    public async Task<IReadOnlyList<ProductSitemapEntry>> ListForSitemapAsync(CancellationToken cancellationToken = default)
    {
        var visible = await categories.ListVisibleAsync("en", cancellationToken);
        var visibleIds = visible.Select(c => c.Id).ToList();
        if (visibleIds.Count == 0)
        {
            return [];
        }

        var rows = await db.Products
            .AsNoTracking()
            .Where(p => p.Status == ProductStatus.Published && visibleIds.Contains(p.CategoryId))
            .OrderBy(p => p.Id)
            .Select(p => new ProductSitemapEntry(p.Slug.En, p.Slug.Tr, p.UpdatedAt))
            .ToListAsync(cancellationToken);
        return rows;
    }

    public async Task<ProductPreview?> FindForPreviewAsync(int productId, string culture, Market market, CancellationToken cancellationToken = default)
    {
        var turkish = CategoryCatalog.IsTurkish(culture);
        var product = await db.Products
            .AsNoTracking()
            .Include(p => p.Images)
            .Include(p => p.OptionGroups).ThenInclude(g => g.Values)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            return null;
        }

        var categoryRow = await db.Categories
            .AsNoTracking()
            .Where(c => c.Id == product.CategoryId)
            .Select(c => new CategoryView(
                c.Id,
                turkish ? c.Name.Tr : c.Name.En,
                turkish ? c.Slug.Tr : c.Slug.En,
                turkish ? c.Slug.En : c.Slug.Tr))
            .FirstOrDefaultAsync(cancellationToken);
        if (categoryRow is null)
        {
            return null;
        }

        var price = product.PriceIn(market);
        return new ProductPreview(BuildDetail(product, turkish, market, categoryRow, price?.Price ?? Money.Zero(market.Currency), price?.CompareAt), price is not null);
    }

    private IQueryable<Product> Published(Market market)
    {
        var currency = market.Currency;
        return db.Products.AsNoTracking().Where(p => p.Status == ProductStatus.Published && p.Prices.Any(x => x.Currency == currency));
    }

    private IQueryable<CardRow> Project(IQueryable<Product> query, bool turkish, Market market)
    {
        var currency = market.Currency;
        var zoneId = market.ZoneId ?? 0; // 0: bölge yok, özel fiyat aranmaz
        return query.Select(p => new CardRow(
            p.Id,
            turkish ? p.Name.Tr : p.Name.En,
            turkish ? p.Slug.Tr : p.Slug.En,
            p.Prices.Where(x => x.Currency == currency).Select(x => x.Amount).FirstOrDefault(),
            p.Prices.Where(x => x.Currency == currency).Select(x => x.CompareAtAmount).FirstOrDefault(),
            p.RegionPrices.Where(x => x.ShippingZoneId == zoneId && x.Currency == currency).Select(x => (decimal?)x.Amount).FirstOrDefault(),
            p.Images.OrderBy(i => i.SortOrder)
                .Select(i => new CardImageRow(i.PublicId, i.Width, i.Height, turkish ? i.Alt.Tr : i.Alt.En, i.CropX, i.CropY, i.CropWidth, i.CropHeight))
                .FirstOrDefault(),
            p.Images.OrderBy(i => i.SortOrder).Skip(1)
                .Select(i => new CardImageRow(i.PublicId, i.Width, i.Height, string.Empty, i.CropX, i.CropY, i.CropWidth, i.CropHeight))
                .FirstOrDefault(),
            p.ProductionDaysMax,
            db.ProductReviews.Where(r => r.ProductId == p.Id && r.Status == ReviewStatus.Approved).Average(r => (double?)r.Rating),
            db.ProductReviews.Count(r => r.ProductId == p.Id && r.Status == ReviewStatus.Approved)));
    }

    private ProductCard ToCard(CardRow row, Market market)
    {
        ProductImageView? cover = null;
        if (row.Cover is { } first)
        {
            var crop = first.Crop;
            cover = new ProductImageView(
                images.GetUrl(first.PublicId, ImageSize.Card, crop),
                images.GetUrl(first.PublicId, ImageSize.Thumb, crop),
                first.Width,
                first.Height,
                AltOrName(first.Alt, row.Name))
            {
                PlaceholderUrl = images.GetPlaceholderUrl(first.PublicId, crop),
            };
        }

        var hover = row.Hover is not { } second || cover is null
            ? null
            : new ProductImageView(images.GetUrl(second.PublicId, ImageSize.Card, second.Crop), images.GetUrl(second.PublicId, ImageSize.Thumb, second.Crop), cover.Width, cover.Height, string.Empty);

        var (price, compareAt) = Product.ResolvePrice(market, row.Amount, row.CompareAtAmount, row.RegionAmount);
        return new ProductCard(
            row.Id,
            row.Name,
            row.Slug,
            price,
            compareAt,
            cover,
            row.ProductionDaysMax)
        {
            HoverImage = hover,
            RatingAverage = row.RatingAverage ?? 0,
            RatingCount = row.RatingCount,
        };
    }

    private static string Pick(LocalizedText text, bool turkish) => turkish ? text.Tr : text.En;

    private static string AltOrName(string? alt, string name) => string.IsNullOrWhiteSpace(alt) ? name : alt;

    private sealed record CardRow(
        int Id,
        string Name,
        string Slug,
        decimal Amount,
        decimal? CompareAtAmount,
        decimal? RegionAmount,
        CardImageRow? Cover,
        CardImageRow? Hover,
        int ProductionDaysMax,
        double? RatingAverage,
        int RatingCount);

    private sealed record CardImageRow(string PublicId, int Width, int Height, string? Alt, decimal? CropX, decimal? CropY, decimal? CropWidth, decimal? CropHeight)
    {
        public ImageCrop? Crop => ImageCrop.From(CropX, CropY, CropWidth, CropHeight);
    }
}
