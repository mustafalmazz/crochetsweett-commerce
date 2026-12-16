using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Catalog;

public sealed class Category : Entity, IAuditable
{
    private Category()
    {
        Name = LocalizedText.Empty;
        Slug = LocalizedText.Empty;
    }

    public LocalizedText Name { get; private set; }

    public LocalizedText Slug { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsVisible { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static Category Create(LocalizedText name, LocalizedText slug, int sortOrder, bool isVisible)
    {
        var category = new Category();
        category.Update(name, slug, sortOrder, isVisible);
        return category;
    }

    /// <summary>Sıra numarasını değiştirir (yukarı/aşağı taşıma için).</summary>
    public void SetSortOrder(int sortOrder) => SortOrder = sortOrder;

    public void Update(LocalizedText name, LocalizedText slug, int sortOrder, bool isVisible)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(slug);

        if (!name.IsComplete)
        {
            throw new DomainException("Kategori adı iki dilde de girilmelidir.");
        }

        CatalogRules.EnsureValidSlugs(slug);

        Name = name;
        Slug = slug;
        SortOrder = sortOrder;
        IsVisible = isVisible;
    }
}
