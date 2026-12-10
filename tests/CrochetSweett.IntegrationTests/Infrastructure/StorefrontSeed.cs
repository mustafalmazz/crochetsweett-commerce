using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests.Infrastructure;

/// <summary>Vitrin testleri için örnek katalog verisi.</summary>
internal static class StorefrontSeed
{
    /// <summary>Kategori + iki zorunlu seçenek grubu (Renk: Berry/Sky, Beden: Small/Large +5$) olan, 60$/55€/₺2000 fiyatlı ürün.</summary>
    public static async Task<Seed> ProductAsync(SiteFactory factory, bool publish = true, bool featured = false, int? categoryId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        string categorySlugEn;
        int resolvedCategoryId;
        if (categoryId is { } existing)
        {
            resolvedCategoryId = existing;
            categorySlugEn = db.Categories.Single(c => c.Id == existing).Slug.En;
        }
        else
        {
            categorySlugEn = "bags-" + suffix;
            var category = Category.Create(
                new LocalizedText("Bags " + suffix, "Çanta " + suffix),
                new LocalizedText(categorySlugEn, "canta-" + suffix),
                0,
                true);
            db.Categories.Add(category);
            await db.SaveChangesAsync();
            resolvedCategoryId = category.Id;
        }

        var product = Product.CreateDraft(resolvedCategoryId, new LocalizedText("Sunburst Bag " + suffix, "Güneş Çanta " + suffix));
        product.UpdateDetails(
            resolvedCategoryId,
            product.Name,
            product.Slug,
            new LocalizedText("Roomy.\nLined inside.", "Geniş.\nİçi astarlı."),
            LocalizedText.Empty,
            5,
            7,
            featured,
            0);
        product.SetPrice(Currency.USD, 60m);
        product.SetPrice(Currency.EUR, 55m);
        product.SetPrice(Currency.TRY, 2000m);
        product.AddImage("products/first", 1200, 1500);
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var color = product.AddOptionGroup(new LocalizedText("Colour", "Renk"), OptionDisplay.Swatch, isRequired: true);
        var size = product.AddOptionGroup(new LocalizedText("Size", "Beden"), OptionDisplay.Buttons, isRequired: true);
        await db.SaveChangesAsync();

        var berry = product.AddOptionValue(color.Id, new LocalizedText("Berry", "Ahududu"), "#b8336a", []);
        product.AddOptionValue(color.Id, new LocalizedText("Sky", "Gökyüzü"), "#4a90d9", []);
        var small = product.AddOptionValue(size.Id, new LocalizedText("Small", "Küçük"), null, []);
        var large = product.AddOptionValue(
            size.Id,
            new LocalizedText("Large", "Büyük"),
            null,
            [new Money(5m, Currency.USD), new Money(4.5m, Currency.EUR), new Money(150m, Currency.TRY)]);
        if (publish)
        {
            product.Publish();
        }

        await db.SaveChangesAsync();

        return new Seed(
            product.Id,
            resolvedCategoryId,
            categorySlugEn,
            product.Name.En,
            product.Name.Tr,
            product.Slug.En,
            product.Slug.Tr,
            color.Id,
            size.Id,
            berry.Id,
            small.Id,
            large.Id);
    }

    public sealed record Seed(
        int ProductId,
        int CategoryId,
        string CategorySlugEn,
        string NameEn,
        string NameTr,
        string SlugEn,
        string SlugTr,
        int ColorGroupId,
        int SizeGroupId,
        int BerryId,
        int SmallId,
        int LargeId);
}
