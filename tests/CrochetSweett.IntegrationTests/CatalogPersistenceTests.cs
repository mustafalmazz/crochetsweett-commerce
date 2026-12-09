using CrochetSweett.Application.Catalog;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using CrochetSweett.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CrochetSweett.IntegrationTests;

/// <summary>Katalog eşlemesinin gerçek SQL Server'da doğrulanması (migration, index'ler, aggregate kaydı, denetim alanları).</summary>
public sealed class CatalogPersistenceTests(SiteFactory factory) : IClassFixture<SiteFactory>
{
    [Fact]
    public async Task Category_service_creates_with_generated_slugs_and_reports_conflicts()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ICategoryAdminService>();

        var created = await service.CreateAsync(new CategoryInput { NameEn = "Tote Bags", NameTr = "Çanta Çeşitleri" });
        Assert.True(created.Succeeded);

        var edit = await service.GetForEditAsync(created.Id!.Value);
        Assert.Equal("tote-bags", edit!.SlugEn);
        Assert.Equal("canta-cesitleri", edit.SlugTr);

        var duplicate = await service.CreateAsync(new CategoryInput { NameEn = "Tote Bags", NameTr = "Başka" });
        Assert.False(duplicate.Succeeded);
        Assert.True(duplicate.Errors.ContainsKey(nameof(CategoryInput.SlugEn)));

        var incomplete = await service.CreateAsync(new CategoryInput { NameEn = "Only English" });
        Assert.False(incomplete.Succeeded);

        var missing = await service.UpdateAsync(999_999, new CategoryInput { NameEn = "X", NameTr = "X" });
        Assert.True(missing.IsNotFound);
    }

    [Fact]
    public async Task Category_slugs_are_unique_in_the_database()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        db.Categories.Add(Category.Create(new LocalizedText("Hats", "Şapka"), new LocalizedText("hats-db", "sapka-db"), 0, true));
        await db.SaveChangesAsync();

        db.Categories.Add(Category.Create(new LocalizedText("Hats 2", "Şapka 2"), new LocalizedText("hats-db", "sapka-db-2"), 0, true));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Product_slug_index_ignores_empty_draft_slugs()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var categoryId = await NewCategoryAsync(db);

        // İki taslak: Türkçe ad yok → Türkçe slug boş. Boş slug'lar çakışmamalı.
        db.Products.Add(Product.CreateDraft(categoryId, new LocalizedText("Draft One", "")));
        db.Products.Add(Product.CreateDraft(categoryId, new LocalizedText("Draft Two", "")));
        await db.SaveChangesAsync();

        db.Products.Add(Product.CreateDraft(categoryId, new LocalizedText("Draft One", "")));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Product_aggregate_round_trips_with_children()
    {
        int productId;
        int berryId;
        int largeId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await NewCompleteProductAsync(db, "round-trip");

            var color = product.AddOptionGroup(new LocalizedText("Colour", "Renk"), OptionDisplay.Swatch, isRequired: true);
            await db.SaveChangesAsync();
            var berry = product.AddOptionValue(color.Id, new LocalizedText("Berry", "Ahududu"), "#b8336a", []);
            var size = product.AddOptionGroup(new LocalizedText("Size", "Beden"), OptionDisplay.Buttons, isRequired: false);
            await db.SaveChangesAsync();
            var large = product.AddOptionValue(size.Id, new LocalizedText("Large", "Büyük"), null,
                [new Money(5m, Currency.USD), new Money(4.5m, Currency.EUR), new Money(150m, Currency.TRY)]);
            product.AddImage("products/second", 800, 1000);
            product.Publish();
            await db.SaveChangesAsync();

            productId = product.Id;
            berryId = berry.Id;
            largeId = large.Id;
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadAsync(db, productId);

            Assert.Equal(ProductStatus.Published, loaded.Status);
            Assert.Equal("Güneş Çanta round-trip", loaded.Name.Tr);
            Assert.Equal(3, loaded.Prices.Count);
            Assert.Equal(["products/first", "products/second"], loaded.Images.Select(i => i.PublicId));
            Assert.Equal("#B8336A", loaded.OptionGroups[0].Values[0].SwatchHex);
            Assert.Equal(new Money(59.5m, Currency.EUR), loaded.CalculateUnitPrice(Currency.EUR, [berryId, largeId]));
            Assert.Empty(loaded.GetPublishProblems());
            Assert.NotEqual(default, loaded.CreatedAt);
            Assert.NotNull(db.Entry(loaded).Property<byte[]>("RowVersion").CurrentValue);
        }
    }

    [Fact]
    public async Task Changing_only_a_child_bumps_root_timestamp_and_row_version()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = await NewCompleteProductAsync(db, "child-change");
        var updatedBefore = product.UpdatedAt;
        var versionBefore = db.Entry(product).Property<byte[]>("RowVersion").CurrentValue;

        await Task.Delay(20);
        product.SetPrice(Currency.USD, 61m);
        await db.SaveChangesAsync();

        Assert.True(product.UpdatedAt > updatedBefore);
        Assert.NotEqual(versionBefore, db.Entry(product).Property<byte[]>("RowVersion").CurrentValue);
    }

    [Fact]
    public async Task Concurrent_edits_of_the_same_product_are_detected()
    {
        int productId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            productId = (await NewCompleteProductAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), "concurrency")).Id;
        }

        await using var first = factory.Services.CreateAsyncScope();
        await using var second = factory.Services.CreateAsyncScope();
        var dbA = first.ServiceProvider.GetRequiredService<AppDbContext>();
        var dbB = second.ServiceProvider.GetRequiredService<AppDbContext>();
        var a = await LoadAsync(dbA, productId);
        var b = await LoadAsync(dbB, productId);

        a.SetPrice(Currency.TRY, 2100m);
        await dbA.SaveChangesAsync();

        b.AddImage("products/late", 10, 10); // sadece alt kayıt; yine de çakışma yakalanmalı
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => dbB.SaveChangesAsync());
    }

    private static Task<Product> LoadAsync(AppDbContext db, int id) =>
        db.Products
            .Include(p => p.Images)
            .Include(p => p.OptionGroups).ThenInclude(g => g.Values)
            .AsSplitQuery()
            .SingleAsync(p => p.Id == id);

    private static async Task<int> NewCategoryAsync(AppDbContext db)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var category = Category.Create(
            new LocalizedText("Bags " + suffix, "Çanta " + suffix),
            new LocalizedText("bags-" + suffix, "canta-" + suffix),
            0,
            true);
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return category.Id;
    }

    private static async Task<Product> NewCompleteProductAsync(AppDbContext db, string suffix)
    {
        var categoryId = await NewCategoryAsync(db);
        var product = Product.CreateDraft(categoryId, new LocalizedText("Sunburst Bag " + suffix, "Güneş Çanta " + suffix));
        product.UpdateDetails(categoryId, product.Name, product.Slug, new LocalizedText("Roomy.", "Geniş."), LocalizedText.Empty, 5, 7, false, 0);
        product.SetPrice(Currency.USD, 60m);
        product.SetPrice(Currency.EUR, 55m);
        product.SetPrice(Currency.TRY, 2000m);
        product.AddImage("products/first", 1200, 1500);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }
}
