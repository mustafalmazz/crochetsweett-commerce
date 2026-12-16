using CrochetSweett.Domain.Catalog;

namespace CrochetSweett.Web.Areas.Admin;

/// <summary>Ürün durumunun satıcıya gösterilen sade adları (tek yerde): Gizli, Satışta, Kaldırıldı.</summary>
public static class ProductStatusLabels
{
    public const string Hidden = "Gizli";

    public const string OnSale = "Satışta";

    public const string Removed = "Kaldırıldı";

    public static string For(ProductStatus status) => status switch
    {
        ProductStatus.Published => OnSale,
        ProductStatus.Archived => Removed,
        _ => Hidden,
    };

    /// <summary>Durum süzgecindeki seçeneklerde kısa açıklamalı ad.</summary>
    public static string WithHint(ProductStatus status) => status switch
    {
        ProductStatus.Draft => "Gizli (vitrinde görünmez)",
        _ => For(status),
    };
}
