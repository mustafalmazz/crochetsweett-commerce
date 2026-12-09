using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrochetSweett.Infrastructure.Persistence.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories");

        builder.ComplexProperty(c => c.Name, b => b.MapColumns("Name", LocalizedTextMapping.NameLength));
        builder.ComplexProperty(c => c.Slug, b => b.MapColumns("Slug", Slug.MaxLength));

        // UYARI: EF Core 10 complex type kolonlarına index tanımlatmıyor. Slug_En / Slug_Tr benzersiz index'leri
        // "Catalog" migration'ında elle (CreateIndex) eklendi; ManualIndexes sabitleri ve bir entegrasyon testi bunu korur.
    }
}
