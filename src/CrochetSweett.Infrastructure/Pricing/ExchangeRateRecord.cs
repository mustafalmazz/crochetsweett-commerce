using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrochetSweett.Infrastructure.Pricing;

/// <summary>Kayıtlı son kur (tek satır, Id = 1).</summary>
internal sealed class ExchangeRateRecord
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public decimal UsdTry { get; set; }

    public decimal UsdEur { get; set; }

    /// <summary>Kurun kaynaktaki tarihi.</summary>
    public DateTimeOffset RatesAt { get; set; }

    /// <summary>Kaynağa en son ne zaman başarıyla soruldu.</summary>
    public DateTimeOffset CheckedAt { get; set; }
}

internal sealed class ExchangeRateRecordConfiguration : IEntityTypeConfiguration<ExchangeRateRecord>
{
    public void Configure(EntityTypeBuilder<ExchangeRateRecord> builder)
    {
        builder.ToTable("ExchangeRates");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.UsdTry).HasPrecision(18, 6);
        builder.Property(r => r.UsdEur).HasPrecision(18, 6);
    }
}
