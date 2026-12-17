using System.Reflection;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;

namespace CrochetSweett.UnitTests.Domain;

public sealed class ProductTests
{
    [Fact]
    public void New_draft_gets_slugs_from_name_and_is_not_publishable()
    {
        var product = Product.CreateDraft(1, new LocalizedText("Sunburst Bag", "Güneş Çanta"));

        Assert.Equal("sunburst-bag", product.Slug.En);
        Assert.Equal("gunes-canta", product.Slug.Tr);
        Assert.Equal(ProductStatus.Draft, product.Status);
        Assert.NotEmpty(product.GetPublishProblems());
        Assert.Throws<DomainException>(product.Publish);
    }

    [Fact]
    public void Complete_product_can_be_published()
    {
        var product = CompleteProduct();

        Assert.Empty(product.GetPublishProblems());
        product.Publish();
        Assert.Equal(ProductStatus.Published, product.Status);
    }

    [Fact]
    public void Missing_currency_blocks_publishing()
    {
        var product = CompleteProduct();
        product.RemovePrice(Currency.EUR);

        Assert.Contains(product.GetPublishProblems(), p => p.Contains("euro", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_dollar_price_is_the_only_price_problem()
    {
        var product = CompleteProduct();
        product.RemovePrice(Currency.USD);

        Assert.Single(product.GetPublishProblems(), p => p.Contains("fiyat", StringComparison.Ordinal));
        Assert.Contains("Dolar fiyatı girilmeli.", product.GetPublishProblems());
    }

    [Fact]
    public void Published_product_cannot_lose_a_required_price()
    {
        var product = CompleteProduct();
        product.Publish();

        Assert.Throws<DomainException>(() => product.RemovePrice(Currency.USD));
        Assert.NotNull(product.BasePriceIn(Currency.USD));
    }

    [Fact]
    public void Published_product_cannot_lose_its_last_image()
    {
        var product = CompleteProduct();
        SetId(product.Images.Single(), 7);
        product.Publish();

        Assert.Throws<DomainException>(() => product.RemoveImage(7));
        Assert.Single(product.Images);
    }

    [Fact]
    public void Published_product_keeps_an_available_value_in_required_groups()
    {
        var (product, colorBerry, _) = ProductWithOptions();
        product.Publish();
        var berry = product.OptionGroups.First(g => g.IsRequired).Values.Single();

        Assert.Throws<DomainException>(() =>
            product.UpdateOptionValue(10, colorBerry, berry.Label, berry.SwatchHex, 0, isAvailable: false, []));
        Assert.Throws<DomainException>(() => product.RemoveOptionValue(10, colorBerry));
        Assert.Throws<DomainException>(() =>
            product.AddOptionGroup(new LocalizedText("Strap", "Askı"), OptionDisplay.Buttons, isRequired: true));

        Assert.True(berry.IsAvailable);
        Assert.Equal(2, product.OptionGroups.Count);
    }

    [Fact]
    public void Draft_product_may_be_incomplete_while_editing()
    {
        var product = CompleteProduct();

        product.RemovePrice(Currency.USD);
        product.AddOptionGroup(new LocalizedText("Strap", "Askı"), OptionDisplay.Buttons, isRequired: true);

        Assert.Equal(2, product.GetPublishProblems().Count);
    }

    [Fact]
    public void Explicit_zero_adjustment_counts_as_entered()
    {
        var product = CompleteProduct();
        var size = product.AddOptionGroup(new LocalizedText("Size", "Beden"), OptionDisplay.Buttons, isRequired: false);
        SetId(size, 50);
        var large = product.AddOptionValue(50, new LocalizedText("Large", "Büyük"), null,
            [new Money(5m, Currency.USD), Money.Zero(Currency.EUR), new Money(150m, Currency.TRY)]);
        var plain = product.AddOptionValue(50, new LocalizedText("Small", "Küçük"), null,
            [Money.Zero(Currency.USD), Money.Zero(Currency.EUR), Money.Zero(Currency.TRY)]);

        Assert.Equal(3, large.Prices.Count);
        Assert.Empty(plain.Prices);
        Assert.Empty(product.GetPublishProblems());
    }

    [Fact]
    public void Invalid_option_value_is_not_added()
    {
        var product = CompleteProduct();
        var size = product.AddOptionGroup(new LocalizedText("Size", "Beden"), OptionDisplay.Buttons, isRequired: false);
        SetId(size, 50);

        Assert.Throws<DomainException>(() => product.AddOptionValue(50, new LocalizedText("Large", "Büyük"), null,
            [new Money(-1m, Currency.USD)]));
        Assert.Throws<DomainException>(() => product.AddOptionValue(50, new LocalizedText("Large", "Büyük"), "red", []));
        Assert.Empty(product.OptionGroups.Single().Values);
    }

    [Fact]
    public void Option_adjustment_must_cover_all_currencies_if_any()
    {
        var product = CompleteProduct();
        var size = product.AddOptionGroup(new LocalizedText("Size", "Beden"), OptionDisplay.Buttons, isRequired: false);
        SetId(size, 50);
        product.AddOptionValue(50, new LocalizedText("Large", "Büyük"), null, [new Money(5m, Currency.USD)]);

        Assert.Contains(product.GetPublishProblems(), p => p.Contains("Büyük", StringComparison.Ordinal));
    }

    [Fact]
    public void Unit_price_is_base_plus_selected_adjustments()
    {
        var (product, colorBerry, sizeLarge) = ProductWithOptions();

        var usd = product.CalculateUnitPrice(Currency.USD, [colorBerry, sizeLarge]);
        var tryPrice = product.CalculateUnitPrice(Currency.TRY, [colorBerry]);

        Assert.Equal(new Money(65m, Currency.USD), usd);
        Assert.Equal(new Money(2000m, Currency.TRY), tryPrice);
    }

    [Fact]
    public void Unit_price_requires_required_groups()
    {
        var (product, _, sizeLarge) = ProductWithOptions();

        Assert.Throws<DomainException>(() => product.CalculateUnitPrice(Currency.USD, [sizeLarge]));
    }

    [Fact]
    public void Unit_price_rejects_foreign_or_duplicate_values()
    {
        var (product, colorBerry, _) = ProductWithOptions();

        Assert.Throws<DomainException>(() => product.CalculateUnitPrice(Currency.USD, [colorBerry, 999]));
        Assert.Throws<DomainException>(() => product.CalculateUnitPrice(Currency.USD, [colorBerry, colorBerry]));
    }

    [Fact]
    public void Unit_price_rejects_two_values_from_same_group()
    {
        var (product, colorBerry, _) = ProductWithOptions();
        var colorGroup = product.OptionGroups.First(g => g.IsRequired);
        var sage = product.AddOptionValue(colorGroup.Id, new LocalizedText("Sage", "Adaçayı"), "#6E8B74", []);
        SetId(sage, 13);

        Assert.Throws<DomainException>(() => product.CalculateUnitPrice(Currency.USD, [colorBerry, 13]));
    }

    [Fact]
    public void Compare_at_price_must_exceed_price()
    {
        var product = Product.CreateDraft(1, new LocalizedText("A", "A"));

        Assert.Throws<DomainException>(() => product.SetPrice(Currency.USD, 50m, 40m));
        Assert.Throws<DomainException>(() => product.SetPrice(Currency.USD, 0m));
        product.SetPrice(Currency.USD, 50m, 60m);
        Assert.Equal(60m, product.Prices.Single().CompareAtAmount);
    }

    [Fact]
    public void Images_are_kept_in_order_after_removal()
    {
        var product = Product.CreateDraft(1, new LocalizedText("A", "A"));
        SetId(product.AddImage("a", 10, 10), 1);
        SetId(product.AddImage("b", 10, 10), 2);
        SetId(product.AddImage("c", 10, 10), 3);

        product.RemoveImage(1);

        Assert.Equal(["b", "c"], product.Images.Select(i => i.PublicId));
        Assert.Equal([0, 1], product.Images.Select(i => i.SortOrder));
    }

    [Fact]
    public void A_product_holds_at_most_five_images_and_the_sixth_is_rejected()
    {
        var product = Product.CreateDraft(1, new LocalizedText("A", "A"));

        Assert.Equal(5, ProductImage.MaxPerProduct);
        for (var i = 0; i < ProductImage.MaxPerProduct; i++)
        {
            product.AddImage("img" + i, 10, 10);
        }

        Assert.Throws<DomainException>(() => product.AddImage("extra", 10, 10));
        Assert.Equal(5, product.Images.Count);
    }

    [Fact]
    public void Reorder_requires_exact_image_set()
    {
        var product = Product.CreateDraft(1, new LocalizedText("A", "A"));
        SetId(product.AddImage("a", 10, 10), 1);
        SetId(product.AddImage("b", 10, 10), 2);

        Assert.Throws<DomainException>(() => product.ReorderImages([1]));
        product.ReorderImages([2, 1]);
        Assert.Equal(["b", "a"], product.Images.Select(i => i.PublicId));
    }

    [Fact]
    public void Craft_hours_are_saved_and_null_clears_them()
    {
        var product = CompleteProduct();
        Assert.Null(product.CraftHours);

        UpdateCraftHours(product, 8);
        Assert.Equal(8, product.CraftHours);

        UpdateCraftHours(product, null);
        Assert.Null(product.CraftHours);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(501)]
    public void Craft_hours_out_of_range_are_rejected_and_keep_the_old_value(int hours)
    {
        var product = CompleteProduct();
        UpdateCraftHours(product, 8);

        Assert.Throws<DomainException>(() => UpdateCraftHours(product, hours));

        Assert.Equal(8, product.CraftHours);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public void Craft_hours_boundaries_are_valid(int hours)
    {
        var product = CompleteProduct();

        UpdateCraftHours(product, hours);

        Assert.Equal(hours, product.CraftHours);
    }

    [Fact]
    public void Copy_carries_craft_hours()
    {
        var source = CompleteProduct();
        UpdateCraftHours(source, 12);

        var copy = Product.CopyAsDraft(source, new LocalizedText("Copy", "Kopya"), new LocalizedText("copy", "kopya"));

        Assert.Equal(12, copy.CraftHours);
    }

    private static void UpdateCraftHours(Product product, int? hours) =>
        product.UpdateDetails(
            product.CategoryId,
            product.Name,
            product.Slug,
            product.Description,
            product.CareNotes,
            product.ProductionDaysMin,
            product.ProductionDaysMax,
            product.IsFeatured,
            product.SortOrder,
            craftHours: hours);

    private static Product CompleteProduct()
    {
        var product = Product.CreateDraft(1, new LocalizedText("Sunburst Bag", "Güneş Çanta"));
        product.UpdateDetails(
            1,
            product.Name,
            product.Slug,
            new LocalizedText("A roomy bag.", "Geniş bir çanta."),
            LocalizedText.Empty,
            productionDaysMin: 5,
            productionDaysMax: 7,
            isFeatured: false,
            sortOrder: 0);
        product.SetPrice(Currency.USD, 60m);
        product.SetPrice(Currency.EUR, 55m);
        product.SetPrice(Currency.TRY, 2000m);
        product.AddImage("products/sunburst", 1200, 1500);
        return product;
    }

    private static (Product Product, int ColorBerry, int SizeLarge) ProductWithOptions()
    {
        var product = CompleteProduct();

        var color = product.AddOptionGroup(new LocalizedText("Colour", "Renk"), OptionDisplay.Swatch, isRequired: true);
        SetId(color, 10);
        var berry = product.AddOptionValue(10, new LocalizedText("Berry", "Ahududu"), "#B8336A", []);
        SetId(berry, 11);

        var size = product.AddOptionGroup(new LocalizedText("Size", "Beden"), OptionDisplay.Buttons, isRequired: false);
        SetId(size, 20);
        var large = product.AddOptionValue(20, new LocalizedText("Large", "Büyük"), null,
            [new Money(5m, Currency.USD), new Money(4m, Currency.EUR), new Money(150m, Currency.TRY)]);
        SetId(large, 21);

        return (product, 11, 21);
    }

    /// <summary>Kimlikler normalde veritabanı tarafından atanır; birim testte elle veriyoruz.</summary>
    private static void SetId(Entity entity, int id) =>
        typeof(Entity).GetProperty(nameof(Entity.Id), BindingFlags.Public | BindingFlags.Instance)!.SetValue(entity, id);
}
