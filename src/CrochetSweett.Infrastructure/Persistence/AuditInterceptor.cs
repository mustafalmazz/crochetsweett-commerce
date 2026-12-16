using CrochetSweett.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CrochetSweett.Infrastructure.Persistence;

/// <summary>
/// IAuditable kayıtların CreatedAt/UpdatedAt alanlarını TimeProvider ile doldurur.
/// Bir aggregate'in sadece alt kaydı değiştiğinde (ör. ürün fiyatı, görseli, seçenek değeri) kök kaydın UpdatedAt'i de
/// güncellenir. Böylece kök satır her değişiklikte yazılır, RowVersion değişir ve eşzamanlı düzenleme yakalanır.
/// </summary>
internal sealed class AuditInterceptor(TimeProvider timeProvider) : SaveChangesInterceptor
{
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

            if (EntityRoots.Find(entry, entries) is { State: not EntityState.Added and not EntityState.Deleted } root)
            {
                ((IAuditable)root.Entity).UpdatedAt = now;
            }
        }
    }
}
