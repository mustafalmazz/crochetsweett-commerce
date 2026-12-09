using CrochetSweett.Domain.Common;

namespace CrochetSweett.Domain.Catalog;

internal static class CatalogRules
{
    public static void EnsureValidSlugs(LocalizedText slug)
    {
        if (!Common.Slug.IsValid(slug.En) || !Common.Slug.IsValid(slug.Tr))
        {
            throw new DomainException("Adres (slug) iki dilde de girilmeli; sadece küçük harf, rakam ve tire içerebilir.");
        }
    }

    /// <summary>Taslakta slug boş olabilir; doluysa geçerli olmalı.</summary>
    public static void EnsureValidOrEmptySlugs(LocalizedText slug)
    {
        if ((slug.En.Length > 0 && !Common.Slug.IsValid(slug.En)) || (slug.Tr.Length > 0 && !Common.Slug.IsValid(slug.Tr)))
        {
            throw new DomainException("Adres (slug) sadece küçük harf, rakam ve tire içerebilir.");
        }
    }
}
