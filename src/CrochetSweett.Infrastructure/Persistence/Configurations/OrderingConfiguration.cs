using CrochetSweett.Domain.Ordering;
using CrochetSweett.Domain.Shopping;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrochetSweett.Infrastructure.Persistence.Configurations;

internal sealed class ShippingZoneConfiguration : IEntityTypeConfiguration<ShippingZone>
{
    public void Configure(EntityTypeBuilder<ShippingZone> builder)
    {
        builder.ToTable("ShippingZones");
        builder.Property(z => z.Name).HasMaxLength(100);
        builder.Property(z => z.CountryCodes).HasMaxLength(1000).IsUnicode(false);
        builder.Ignore(z => z.IsRestOfWorld);
        builder.Ignore(z => z.InputCurrency);
        builder.Ignore(z => z.Market);
        builder.Property(z => z.PricePercent).HasPrecision(5, 2);

        builder.OwnsMany(z => z.Rates, b =>
        {
            b.ToTable("ShippingRates");
            b.WithOwner().HasForeignKey("ShippingZoneId");
            b.HasKey("ShippingZoneId", nameof(ShippingRate.Currency));
        });
        builder.Navigation(z => z.Rates).HasField("_rates").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");
        builder.Property<byte[]>(RowVersions.PropertyName).IsRowVersion();

        builder.Property(o => o.Number).HasMaxLength(20).IsUnicode(false);
        builder.HasIndex(o => o.Number).IsUnique();
        builder.Property(o => o.AccessTokenHash).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(o => o.ProtectedAccessToken).HasMaxLength(500).IsUnicode(false);
        builder.Property(o => o.Culture).HasMaxLength(5).IsUnicode(false);
        builder.Property(o => o.Email).HasMaxLength(Order.EmailMaxLength);
        builder.Property(o => o.CustomerNote).HasMaxLength(Order.NoteMaxLength);
        builder.Property(o => o.Carrier).HasMaxLength(100);
        builder.Property(o => o.TrackingNumber).HasMaxLength(100);
        builder.HasIndex(o => new { o.Status, o.CreatedAt }); // admin listesi ve bekleyen ödeme temizliği

        builder.ComplexProperty(o => o.ShippingAddress, b =>
        {
            b.Property(a => a.FullName).HasColumnName("Ship_FullName").HasMaxLength(Address.NameMaxLength);
            b.Property(a => a.Phone).HasColumnName("Ship_Phone").HasMaxLength(Address.PhoneMaxLength);
            b.Property(a => a.Line1).HasColumnName("Ship_Line1").HasMaxLength(Address.LineMaxLength);
            b.Property(a => a.Line2).HasColumnName("Ship_Line2").HasMaxLength(Address.LineMaxLength);
            b.Property(a => a.City).HasColumnName("Ship_City").HasMaxLength(Address.CityMaxLength);
            b.Property(a => a.Region).HasColumnName("Ship_Region").HasMaxLength(Address.CityMaxLength);
            b.Property(a => a.PostalCode).HasColumnName("Ship_PostalCode").HasMaxLength(Address.PostalCodeMaxLength);
            b.Property(a => a.CountryCode).HasColumnName("Ship_Country").HasMaxLength(2).IsUnicode(false).IsFixedLength();
        });

        builder.Ignore(o => o.SubtotalMoney);
        builder.Ignore(o => o.ShippingMoney);
        builder.Ignore(o => o.TotalMoney);
        builder.Ignore(o => o.ProductionDaysMax);
        builder.Ignore(o => o.NextStatuses);

        builder.HasMany(o => o.Lines).WithOne().HasForeignKey("OrderId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(o => o.StatusChanges).WithOne().HasForeignKey("OrderId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.StatusChanges).HasField("_statusChanges").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(o => o.Payments).WithOne().HasForeignKey("OrderId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Payments).HasField("_payments").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        builder.ToTable("OrderLines");
        builder.Property(l => l.ProductName).HasMaxLength(OrderLine.NameMaxLength);
        builder.Property(l => l.OptionsText).HasMaxLength(OrderLine.OptionsMaxLength);
        builder.Property(l => l.ImagePublicId).HasMaxLength(300);
        builder.Ignore("UnitCurrency");

        // Ürün silinmez (arşivlenir); silinse bile sipariş satırı kalır.
        builder.HasOne<Domain.Catalog.Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class OrderStatusChangeConfiguration : IEntityTypeConfiguration<OrderStatusChange>
{
    public void Configure(EntityTypeBuilder<OrderStatusChange> builder)
    {
        builder.ToTable("OrderStatusChanges");
        builder.Property(c => c.Note).HasMaxLength(500);
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");
        builder.Property(p => p.Provider).HasMaxLength(30).IsUnicode(false);
        builder.Property(p => p.ConversationId).HasMaxLength(64).IsUnicode(false);
        builder.HasIndex(p => p.ConversationId).IsUnique();
        builder.Property(p => p.ProviderToken).HasMaxLength(200).IsUnicode(false);
        builder.Property(p => p.ProviderPaymentId).HasMaxLength(64).IsUnicode(false);
    }
}
