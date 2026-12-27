using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrochetSweett.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");

        builder.Property<byte[]>(RowVersions.PropertyName).IsRowVersion();

        builder.HasOne<Category>().WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.Status, p.CategoryId, p.SortOrder });

        builder.ComplexProperty(p => p.Name, b => b.MapColumns("Name", LocalizedTextMapping.NameLength));
        builder.ComplexProperty(p => p.Slug, b => b.MapColumns("Slug", Slug.MaxLength));
        builder.ComplexProperty(p => p.Description, b => b.MapColumns("Description", LocalizedTextMapping.LongTextLength));
        builder.ComplexProperty(p => p.CareNotes, b => b.MapColumns("CareNotes", LocalizedTextMapping.LongTextLength));
        builder.ComplexProperty(p => p.SizeInfo, b => b.MapColumns("SizeInfo", Product.SizeInfoMaxLength));

        // Slug benzersiz index'leri migration'da elle eklendi (bkz. CategoryConfiguration uyarısı).
        // Taslak ürünlerde bir dilde slug boş olabilir; index filtreli: sadece dolu slug'lar benzersiz.

        builder.OwnsMany(p => p.Prices, b =>
        {
            b.ToTable("ProductPrices");
            b.WithOwner().HasForeignKey("ProductId");
            b.HasKey("ProductId", nameof(ProductPrice.Currency));
            b.Ignore(x => x.Price);
        });
        // Kargo bölgeleri silinmez; bölge bağı bilerek ilişki değil (değişiklik günlüğü sahibi olarak ürünü bulsun).
        builder.OwnsMany(p => p.RegionPrices, b =>
        {
            b.ToTable("ProductRegionPrices");
            b.WithOwner().HasForeignKey("ProductId");
            b.HasKey("ProductId", nameof(ProductRegionPrice.ShippingZoneId));
            b.Property(x => x.ShippingZoneId).ValueGeneratedNever();
            b.Ignore(x => x.Price);
        });
        builder.Navigation(p => p.RegionPrices).HasField("_regionPrices").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Navigation(p => p.Prices).HasField("_prices").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(p => p.Images).WithOne().HasForeignKey("ProductId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Images).HasField("_images").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(p => p.OptionGroups).WithOne().HasForeignKey("ProductId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.OptionGroups).HasField("_optionGroups").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(p => p.IsPurchasable);
    }
}

internal sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> builder)
    {
        builder.ToTable("ProductImages");
        builder.Property(i => i.PublicId).HasMaxLength(255);
        builder.ComplexProperty(i => i.Alt, b => b.MapColumns("Alt", 255));
        builder.Ignore(i => i.Crop);
        builder.Property(i => i.CropX).HasPrecision(6, 5);
        builder.Property(i => i.CropY).HasPrecision(6, 5);
        builder.Property(i => i.CropWidth).HasPrecision(6, 5);
        builder.Property(i => i.CropHeight).HasPrecision(6, 5);
    }
}

internal sealed class OptionGroupConfiguration : IEntityTypeConfiguration<OptionGroup>
{
    public void Configure(EntityTypeBuilder<OptionGroup> builder)
    {
        builder.ToTable("OptionGroups");
        builder.ComplexProperty(g => g.Name, b => b.MapColumns("Name", LocalizedTextMapping.NameLength));

        builder.HasMany(g => g.Values).WithOne().HasForeignKey("OptionGroupId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(g => g.Values).HasField("_values").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class OptionValueConfiguration : IEntityTypeConfiguration<OptionValue>
{
    public void Configure(EntityTypeBuilder<OptionValue> builder)
    {
        builder.ToTable("OptionValues");
        builder.ComplexProperty(v => v.Label, b => b.MapColumns("Label", LocalizedTextMapping.NameLength));
        builder.Property(v => v.SwatchHex).HasMaxLength(7).IsUnicode(false);

        builder.OwnsMany(v => v.Prices, b =>
        {
            b.ToTable("OptionValuePrices");
            b.WithOwner().HasForeignKey("OptionValueId");
            b.HasKey("OptionValueId", nameof(OptionValuePrice.Currency));
            b.Ignore(x => x.Adjustment);
        });
        builder.Navigation(v => v.Prices).HasField("_prices").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
