using CrochetSweett.Application.Catalog;

namespace CrochetSweett.Web.Catalog;

/// <summary>Ürün listesi sıralaması. Adreste ?sort= ile taşınır; varsayılan (öne çıkanlar) adreste görünmez.</summary>
public enum ProductSort
{
    Featured,
    Newest,
    PriceLow,
    PriceHigh,
}

/// <summary>"Tüm ürünler" ve kategori sayfalarının ortak listesi: kategori geçişi, sıralama ve kartlar.</summary>
public sealed record ListingModel(
    IReadOnlyList<ProductCard> Products,
    ProductSort Sort,
    IReadOnlyList<CategoryView> Categories,
    string? CurrentCategorySlug);

public static class ProductListing
{
    public static IReadOnlyList<ProductSort> All { get; } = [ProductSort.Featured, ProductSort.Newest, ProductSort.PriceLow, ProductSort.PriceHigh];

    public static ProductSort Parse(string? value) => value switch
    {
        "new" => ProductSort.Newest,
        "price-asc" => ProductSort.PriceLow,
        "price-desc" => ProductSort.PriceHigh,
        _ => ProductSort.Featured,
    };

    /// <summary>Adresteki değer; varsayılan için null (adres temiz kalsın).</summary>
    public static string? QueryValue(ProductSort sort) => sort switch
    {
        ProductSort.Newest => "new",
        ProductSort.PriceLow => "price-asc",
        ProductSort.PriceHigh => "price-desc",
        _ => null,
    };

    public static string LabelKey(ProductSort sort) => "Listing.Sort." + sort;

    /// <summary>
    /// Kartları sıralar. Gelen sıra "öne çıkanlar"dır (katalogdan). "En yeni" için ürün kimliği kullanılır (yeni ürün büyük
    /// kimlik alır); eşitlikte gelen sıra korunur (OrderBy kararlıdır).
    /// </summary>
    public static IReadOnlyList<ProductCard> Apply(IReadOnlyList<ProductCard> cards, ProductSort sort)
    {
        ArgumentNullException.ThrowIfNull(cards);
        return sort switch
        {
            ProductSort.Newest => [.. cards.OrderByDescending(c => c.Id)],
            ProductSort.PriceLow => [.. cards.OrderBy(c => c.Price.Amount)],
            ProductSort.PriceHigh => [.. cards.OrderByDescending(c => c.Price.Amount)],
            _ => cards,
        };
    }
}
