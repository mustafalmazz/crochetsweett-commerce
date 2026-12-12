using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Adı, durumu ve fiyat para birimleri serbestçe seçilebilen yalın katalog verisi (arama, görsel testleri için).</summary>
internal static class CatalogSeed
{
    public static async Task<int> CategoryAsync(SiteFactory factory, string nameEn, string nameTr, bool visible = true)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var key = Guid.NewGuid().ToString("N")[..8];
        var category = Category.Create(
            new LocalizedText(nameEn, nameTr),
            new LocalizedText("cat-en-" + key, "cat-tr-" + key),
            0,
            visible);
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return category.Id;
    }

    /// <summary>Tek görselli (isteğe bağlı ikinci görselli) ürün. Yayında ama bir para biriminde fiyatsız ürün için <paramref name="withoutPrice"/>.</summary>
    public static async Task<Item> ProductAsync(
        SiteFactory factory,
        int categoryId,
        string nameEn,
        string nameTr,
        ProductStatus status = ProductStatus.Published,
        bool featured = false,
        bool secondImage = false,
        Currency? withoutPrice = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var product = Product.CreateDraft(categoryId, new LocalizedText(nameEn, nameTr));
        product.UpdateDetails(categoryId, product.Name, product.Slug, new LocalizedText("Nice.", "Güzel."), LocalizedText.Empty, 3, 5, featured, 0);
        product.SetPrice(Currency.USD, 40m);
        product.SetPrice(Currency.EUR, 36m);
        product.SetPrice(Currency.TRY, 1400m);
        product.AddImage("products/first", 1200, 1500);
        if (secondImage)
        {
            product.AddImage("products/second", 1200, 1500);
        }

        product.Publish();
        db.Products.Add(product);
        await db.SaveChangesAsync();

        if (withoutPrice is { } missing)
        {
            // Yayındaki ürün fiyatı silinemez (domain engeller); taslakken silinir, yayın durumu doğrudan geri yazılır.
            product.Unpublish();
            product.RemovePrice(missing);
            await db.SaveChangesAsync();
            await db.Products.Where(p => p.Id == product.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, ProductStatus.Published));
        }
        else if (status == ProductStatus.Draft)
        {
            product.Unpublish();
            await db.SaveChangesAsync();
        }
        else if (status == ProductStatus.Archived)
        {
            product.Archive();
            await db.SaveChangesAsync();
        }

        return new Item(product.Id, product.Slug.En, product.Slug.Tr, nameEn, nameTr);
    }

    public sealed record Item(int Id, string SlugEn, string SlugTr, string NameEn, string NameTr);
}
