using CrochetSweett.Domain.Content;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrochetSweett.Infrastructure.Persistence.Configurations;

internal sealed class LegalDocumentConfiguration : IEntityTypeConfiguration<LegalDocument>
{
    public void Configure(EntityTypeBuilder<LegalDocument> builder)
    {
        builder.ToTable("LegalDocuments");
        builder.HasIndex(d => d.Kind).IsUnique();
        builder.Property(d => d.BodyTr).HasMaxLength(LegalDocument.BodyMaxLength);
        builder.Property(d => d.BodyEn).HasMaxLength(LegalDocument.BodyMaxLength);
        builder.Ignore(d => d.IsComplete);
        builder.Property<byte[]>(RowVersions.PropertyName).IsRowVersion();
    }
}
