using CrochetSweett.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrochetSweett.Infrastructure.Persistence.Configurations;

/// <summary>
/// LocalizedText'i sahibinin tablosunda iki kolon olarak eşler: {Prefix}_En, {Prefix}_Tr.
/// Complex type kullanılır (owned değil): değer nesnesidir, aynı örnek birden çok yerde paylaşılabilir.
/// </summary>
internal static class LocalizedTextMapping
{
    public const int NameLength = 160;
    public const int LongTextLength = 4000;

    public static void MapColumns(this ComplexPropertyBuilder<LocalizedText> builder, string prefix, int maxLength)
    {
        builder.Property(x => x.En).HasColumnName(prefix + "_En").HasMaxLength(maxLength).IsRequired();
        builder.Property(x => x.Tr).HasColumnName(prefix + "_Tr").HasMaxLength(maxLength).IsRequired();
    }
}
