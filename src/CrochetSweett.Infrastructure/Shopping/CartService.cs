using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Images;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Domain.Shopping;
using CrochetSweett.Infrastructure.Catalog;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Shopping;

/// <summary>
/// Sepet. Fiyatlar her gösterimde ürünün güncel haliyle domain'de (<see cref="Product.CalculateUnitPrice"/>) hesaplanır;
/// vitrindeki ürün sayfasıyla aynı kural: yayında + görünür kategoride + seçim geçerli.
/// </summary>
internal sealed class CartService(AppDbContext db, ICategoryCatalog categories, IImageService images) : ICartService
{
    public async Task<CartView> GetAsync(Guid? cartId, string culture, Currency currency, CancellationToken cancellationToken = default)
    {
        var turkish = CategoryCatalog.IsTurkish(culture);
        var priced = await PriceAsync(cartId, culture, currency, cancellationToken);

        var lines = new List<CartLineView>(priced.Count);
        var subtotal = Money.Zero(currency);
        var itemCount = 0;
        var productionDays = 0;
        foreach (var (item, product, unitPrice) in priced)
        {
            var cover = product.Images.Count > 0 ? product.Images[0] : null;
            lines.Add(new CartLineView(
                item.Id,
                product.Id,
                Pick(product.Name, turkish),
                Pick(product.Slug, turkish),
                DescribeOptions(product, item.SelectedValueIds, turkish),
                cover is null
                    ? null
                    : new ProductImageView(images.GetUrl(cover.PublicId, ImageSize.Card, cover.Crop), images.GetUrl(cover.PublicId, ImageSize.Thumb, cover.Crop), cover.Width, cover.Height, Pick(product.Name, turkish)),
                item.Quantity,
                unitPrice,
                unitPrice * item.Quantity,
                unitPrice is not null));

            if (unitPrice is { } price)
            {
                subtotal += price * item.Quantity;
                itemCount += item.Quantity;
                productionDays = Math.Max(productionDays, product.ProductionDaysMax);
            }
        }

        return new CartView(lines, subtotal, itemCount, productionDays, lines.Any(l => !l.IsAvailable));
    }

    /// <summary>
    /// Sepet satırları, güncel ürünleri ve o anki birim fiyatlarıyla (satılamıyorsa null). Sepet yoksa boş liste.
    /// Sepet sayfası ve sipariş oluşturma aynı hesabı kullanır.
    /// </summary>
    internal async Task<List<PricedCartLine>> PriceAsync(Guid? cartId, string culture, Currency currency, CancellationToken cancellationToken)
    {
        if (cartId is not { } id)
        {
            return [];
        }

        var cart = await db.Carts.AsNoTracking().Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (cart is null || cart.Items.Count == 0)
        {
            return [];
        }

        var products = await LoadProductsAsync(cart.Items.Select(i => i.ProductId), cancellationToken);
        var visibleCategories = (await categories.ListVisibleAsync(culture, cancellationToken)).Select(c => c.Id).ToHashSet();

        var lines = new List<PricedCartLine>(cart.Items.Count);
        foreach (var item in cart.Items.OrderBy(i => i.Id))
        {
            if (products.TryGetValue(item.ProductId, out var product)) // ürün tamamen silinmişse satır atlanır (normalde arşivlenir)
            {
                lines.Add(new PricedCartLine(item, product, PriceOrNull(product, item, currency, visibleCategories)));
            }
        }

        return lines;
    }

    public async Task<int> CountAsync(Guid? cartId, CancellationToken cancellationToken = default)
    {
        if (cartId is not { } id)
        {
            return 0;
        }

        return await db.Carts.Where(c => c.Id == id).SelectMany(c => c.Items).SumAsync(i => (int?)i.Quantity, cancellationToken) ?? 0;
    }

    public async Task<CartAddResult> AddAsync(Guid? cartId, int productId, IReadOnlyCollection<int> optionValueIds, int quantity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(optionValueIds);
        quantity = Math.Clamp(quantity, 1, Cart.MaxQuantityPerLine);

        var product = (await LoadProductsAsync([productId], cancellationToken)).GetValueOrDefault(productId);
        if (product is null || product.Status != ProductStatus.Published
            || !(await categories.ListVisibleAsync("en", cancellationToken)).Any(c => c.Id == product.CategoryId))
        {
            return new CartAddResult(cartId, CartProblem.ProductUnavailable);
        }

        // Seçim kuralları domain'de: geçerli bir seçim her para biriminde fiyatlanabilir (yayın kuralı 3 para birimini garanti eder).
        try
        {
            product.CalculateUnitPrice(Currency.USD, optionValueIds);
        }
        catch (DomainException)
        {
            return new CartAddResult(cartId, CartProblem.OptionsInvalid);
        }

        var cart = cartId is { } id
            ? await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            : null;
        if (cart is null)
        {
            cart = Cart.Create();
            db.Carts.Add(cart);
        }

        bool withinLimit;
        try
        {
            withinLimit = cart.Add(productId, optionValueIds, quantity);
        }
        catch (CartFullException)
        {
            return new CartAddResult(cart.Id, CartProblem.CartFull);
        }

        // Satır eklenmese/adet değişmese bile UpdatedAt ilerlesin (sepet "kullanımda" sayılır, temizlikte silinmez).
        db.Entry(cart).Property(c => c.UpdatedAt).IsModified = true;
        await db.SaveChangesAsync(cancellationToken);
        return new CartAddResult(cart.Id, withinLimit ? CartProblem.None : CartProblem.QuantityCapped);
    }

    public async Task<bool> SetQuantityAsync(Guid? cartId, int itemId, int quantity, CancellationToken cancellationToken = default)
    {
        if (cartId is not { } id)
        {
            return false;
        }

        var cart = await db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (cart is null || !cart.SetQuantity(itemId, quantity))
        {
            return false;
        }

        db.Entry(cart).Property(c => c.UpdatedAt).IsModified = true;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task<int> PurgeAbandonedAsync(DateTimeOffset notUpdatedSince, CancellationToken cancellationToken = default) =>
        db.Carts.Where(c => c.UpdatedAt < notUpdatedSince).ExecuteDeleteAsync(cancellationToken);

    private async Task<Dictionary<int, Product>> LoadProductsAsync(IEnumerable<int> productIds, CancellationToken cancellationToken)
    {
        var ids = productIds.Distinct().ToList();
        var products = await db.Products
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Include(p => p.Images)
            .Include(p => p.OptionGroups).ThenInclude(g => g.Values)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        return products.ToDictionary(p => p.Id);
    }

    private static Money? PriceOrNull(Product product, CartItem item, Currency currency, HashSet<int> visibleCategories)
    {
        if (product.Status != ProductStatus.Published || !visibleCategories.Contains(product.CategoryId))
        {
            return null;
        }

        try
        {
            return product.CalculateUnitPrice(currency, item.SelectedValueIds);
        }
        catch (DomainException)
        {
            return null; // seçenek artık sunulmuyor / yeni zorunlu grup eklendi / fiyat yok
        }
    }

    /// <summary>"Renk: Böğürtlen" biçiminde, grup sırasıyla. Silinmiş değerler atlanır.</summary>
    internal static List<string> DescribeOptions(Product product, IReadOnlyList<int> selected, bool turkish)
    {
        var chosen = selected.ToHashSet();
        return [.. product.OptionGroups
            .SelectMany(g => g.Values.Where(v => chosen.Contains(v.Id)).Select(v => $"{Pick(g.Name, turkish)}: {Pick(v.Label, turkish)}"))];
    }

    internal static string Pick(LocalizedText text, bool turkish) => turkish ? text.Tr : text.En;
}

internal sealed record PricedCartLine(CartItem Item, Product Product, Money? UnitPrice);
