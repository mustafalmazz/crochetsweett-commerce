using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Content;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrochetSweett.Infrastructure.Persistence.Configurations;

internal sealed class SiteProfileConfiguration : IEntityTypeConfiguration<SiteProfile>
{
    public void Configure(EntityTypeBuilder<SiteProfile> builder)
    {
        builder.ToTable("SiteProfile");
        builder.Property(s => s.AboutTr).HasMaxLength(SiteProfile.AboutMaxLength);
        builder.Property(s => s.AboutEn).HasMaxLength(SiteProfile.AboutMaxLength);
        builder.Property(s => s.AboutImagePublicId).HasMaxLength(200).IsUnicode(false);
        builder.Property(s => s.WhatsAppNumber).HasMaxLength(15).IsUnicode(false);
        builder.Property(s => s.ContactEmail).HasMaxLength(SiteProfile.EmailMaxLength);
        builder.Property(s => s.InstagramHandle).HasMaxLength(SiteProfile.InstagramMaxLength).IsUnicode(false);
        builder.ComplexProperty(s => s.Business, b =>
        {
            b.Property(x => x.LegalName).HasColumnName("LegalName").HasMaxLength(BusinessInfo.NameMaxLength);
            b.Property(x => x.TaxOffice).HasColumnName("TaxOffice").HasMaxLength(BusinessInfo.ShortMaxLength);
            b.Property(x => x.TaxNumber).HasColumnName("TaxNumber").HasMaxLength(11).IsUnicode(false);
            b.Property(x => x.MersisNumber).HasColumnName("MersisNumber").HasMaxLength(16).IsUnicode(false);
            b.Property(x => x.Address).HasColumnName("BusinessAddress").HasMaxLength(BusinessInfo.AddressMaxLength);
            b.Property(x => x.Phone).HasColumnName("BusinessPhone").HasMaxLength(30);
            b.Property(x => x.KepAddress).HasColumnName("KepAddress").HasMaxLength(BusinessInfo.KepMaxLength);
            b.Property(x => x.ReturnCarrier).HasColumnName("ReturnCarrier").HasMaxLength(BusinessInfo.ShortMaxLength);
            b.Property(x => x.HostingCompany).HasColumnName("HostingCompany").HasMaxLength(BusinessInfo.ShortMaxLength);
        });
        builder.Ignore(s => s.HasAbout);
        builder.Property<byte[]>(RowVersions.PropertyName).IsRowVersion();
    }
}

internal sealed class FaqItemConfiguration : IEntityTypeConfiguration<FaqItem>
{
    public void Configure(EntityTypeBuilder<FaqItem> builder)
    {
        builder.ToTable("FaqItems");
        builder.ComplexProperty(f => f.Question, b => b.MapColumns("Question", FaqItem.QuestionMaxLength));
        builder.ComplexProperty(f => f.Answer, b => b.MapColumns("Answer", FaqItem.AnswerMaxLength));
        builder.HasIndex(f => f.SortOrder);
    }
}

internal sealed class HomeSlideConfiguration : IEntityTypeConfiguration<HomeSlide>
{
    public void Configure(EntityTypeBuilder<HomeSlide> builder)
    {
        builder.ToTable("HomeSlides");
        builder.Property(s => s.ImagePublicId).HasMaxLength(200).IsUnicode(false);
        builder.ComplexProperty(s => s.Title, b => b.MapColumns("Title", HomeSlide.TitleMaxLength));
        builder.ComplexProperty(s => s.Text, b => b.MapColumns("Text", HomeSlide.TextMaxLength));
        builder.ComplexProperty(s => s.ButtonLabel, b => b.MapColumns("Button", HomeSlide.ButtonMaxLength));
        builder.HasIndex(s => new { s.IsActive, s.SortOrder });
    }
}

internal sealed class ContactMessageConfiguration : IEntityTypeConfiguration<ContactMessage>
{
    public void Configure(EntityTypeBuilder<ContactMessage> builder)
    {
        builder.ToTable("ContactMessages");
        builder.Property(m => m.Name).HasMaxLength(ContactMessage.NameMaxLength);
        builder.Property(m => m.Email).HasMaxLength(254);
        builder.Property(m => m.OrderNumber).HasMaxLength(ContactMessage.OrderNumberMaxLength).IsUnicode(false);
        builder.Property(m => m.Message).HasMaxLength(ContactMessage.MessageMaxLength);
        builder.Property(m => m.Culture).HasMaxLength(2).IsUnicode(false);
        builder.Ignore(m => m.IsHandled);
        builder.HasIndex(m => new { m.HandledAt, m.CreatedAt });
    }
}

internal sealed class CustomRequestConfiguration : IEntityTypeConfiguration<CustomRequest>
{
    public void Configure(EntityTypeBuilder<CustomRequest> builder)
    {
        builder.ToTable("CustomRequests");
        builder.Property(r => r.Number).HasMaxLength(20).IsUnicode(false);
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.Name).HasMaxLength(CustomRequest.NameMaxLength);
        builder.Property(r => r.Email).HasMaxLength(254);
        builder.Property(r => r.Phone).HasMaxLength(CustomRequest.PhoneMaxLength);
        builder.Property(r => r.ProductName).HasMaxLength(CustomRequest.ShortTextMaxLength);
        builder.Property(r => r.Description).HasMaxLength(CustomRequest.DescriptionMaxLength);
        builder.Property(r => r.Colors).HasMaxLength(CustomRequest.ShortTextMaxLength);
        builder.Property(r => r.Size).HasMaxLength(CustomRequest.ShortTextMaxLength);
        builder.Property(r => r.Budget).HasMaxLength(CustomRequest.ShortTextMaxLength);
        builder.Property(r => r.NeededBy).HasMaxLength(CustomRequest.ShortTextMaxLength);
        builder.Property(r => r.CountryCode).HasMaxLength(2).IsUnicode(false);
        builder.Property(r => r.Culture).HasMaxLength(2).IsUnicode(false);
        builder.Property(r => r.SellerNote).HasMaxLength(CustomRequest.SellerNoteMaxLength);
        builder.HasIndex(r => new { r.Status, r.CreatedAt });
        builder.Property(r => r.QuoteAmount).HasPrecision(18, 2);
        builder.Property(r => r.QuoteCurrency).HasConversion<string>().HasMaxLength(3).IsUnicode(false);
        builder.Property(r => r.QuoteMessage).HasMaxLength(CustomRequest.QuoteMessageMaxLength);
        builder.Property(r => r.QuoteTokenHash).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(r => r.ProtectedQuoteToken).HasMaxLength(500).IsUnicode(false);
        builder.HasIndex(r => r.OrderId).HasFilter("[OrderId] IS NOT NULL");

        // Tekliften açılan sipariş (sipariş silinmez).
        builder.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);

        // Ürün silinirse talep kalır (ad kopyası var).
        builder.HasOne<Product>().WithMany().HasForeignKey(r => r.ProductId).OnDelete(DeleteBehavior.SetNull);

        builder.OwnsMany(r => r.Photos, b => b.MapPhotos("CustomRequestPhotos", "CustomRequestId"));
        builder.Navigation(r => r.Photos).HasField("_photos").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Property<byte[]>(RowVersions.PropertyName).IsRowVersion();
    }
}

internal sealed class ProductReviewConfiguration : IEntityTypeConfiguration<ProductReview>
{
    public void Configure(EntityTypeBuilder<ProductReview> builder)
    {
        builder.ToTable("ProductReviews");
        builder.Property(r => r.AuthorName).HasMaxLength(ProductReview.AuthorMaxLength);
        builder.Property(r => r.Body).HasMaxLength(ProductReview.BodyMaxLength);
        builder.Property(r => r.SellerReply).HasMaxLength(ProductReview.ReplyMaxLength);
        builder.Property(r => r.CountryCode).HasMaxLength(2).IsUnicode(false);
        builder.Property(r => r.Culture).HasMaxLength(2).IsUnicode(false);
        builder.HasIndex(r => r.OrderLineId).IsUnique();
        builder.HasIndex(r => new { r.ProductId, r.Status });
        builder.HasIndex(r => new { r.Status, r.CreatedAt });

        // Ürün silinirse yorumları da gider; sipariş silinmez (silme yok), satır silinmesi de yok.
        builder.HasOne<Product>().WithMany().HasForeignKey(r => r.ProductId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrderLine>().WithMany().HasForeignKey(r => r.OrderLineId).OnDelete(DeleteBehavior.Restrict);

        builder.OwnsMany(r => r.Photos, b => b.MapPhotos("ProductReviewPhotos", "ProductReviewId"));
        builder.Navigation(r => r.Photos).HasField("_photos").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal static class CustomerPhotoMapping
{
    public static void MapPhotos<TOwner>(this OwnedNavigationBuilder<TOwner, CustomerPhoto> builder, string table, string ownerKey)
        where TOwner : class
    {
        builder.ToTable(table);
        builder.WithOwner().HasForeignKey(ownerKey);
        builder.HasKey(p => p.Id);
        builder.Property(p => p.PublicId).HasMaxLength(200).IsUnicode(false);
    }
}
