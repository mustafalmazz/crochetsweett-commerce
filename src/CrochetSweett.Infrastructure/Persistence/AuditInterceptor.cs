using CrochetSweett.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CrochetSweett.Infrastructure.Persistence;

/// <summary>
/// IAuditable kayıtların CreatedAt/UpdatedAt alanlarını TimeProvider ile doldurur.
/// Bir aggregate'in sadece alt kaydı değiştiğinde (ör. ürün fiyatı, görseli, seçenek değeri) kök kaydın UpdatedAt'i de
/// güncellenir. Böylece kök satır her değişiklikte yazılır, RowVersion değişir ve eşzamanlı düzenleme yakalanır.
/// </summary>
internal sealed class AuditInterceptor(TimeProvider timeProvider) : SaveChangesInterceptor
{
    private const int MaxDepth = 8;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    private void Stamp(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var entries = context.ChangeTracker.Entries().ToList(); // Entries() DetectChanges çalıştırır

        foreach (var entry in entries)
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached)
            {
                continue;
            }

            if (entry.Entity is IAuditable auditable)
            {
                if (entry.State == EntityState.Added)
                {
                    auditable.CreatedAt = now;
                }

                auditable.UpdatedAt = now;
                continue;
            }

            if (FindAuditableRoot(entry, entries, 0) is { State: not EntityState.Added and not EntityState.Deleted } root)
            {
                ((IAuditable)root.Entity).UpdatedAt = now;
            }
        }
    }

    /// <summary>Yabancı anahtarları izleyerek alt kayıttan sahibine çıkar; ilk IAuditable kaydı döner.</summary>
    private static EntityEntry? FindAuditableRoot(EntityEntry entry, List<EntityEntry> all, int depth)
    {
        if (entry.Entity is IAuditable)
        {
            return entry;
        }

        if (depth >= MaxDepth)
        {
            return null;
        }

        foreach (var foreignKey in entry.Metadata.GetForeignKeys())
        {
            // Silinen kayıtta güncel değer sıfırlanmış olabilir; orijinal değer sahibini gösterir.
            var values = foreignKey.Properties
                .Select(p => entry.State == EntityState.Deleted ? entry.Property(p.Name).OriginalValue : entry.Property(p.Name).CurrentValue)
                .ToArray();
            if (values.Any(v => v is null))
            {
                continue;
            }

            var principal = all.FirstOrDefault(e =>
                e.Metadata == foreignKey.PrincipalEntityType
                && foreignKey.PrincipalKey.Properties.Select(p => e.Property(p.Name).CurrentValue).SequenceEqual(values));

            if (principal is not null && FindAuditableRoot(principal, all, depth + 1) is { } root)
            {
                return root;
            }
        }

        return null;
    }
}
