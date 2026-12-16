using CrochetSweett.Application.Activity;
using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Activity;

/// <summary>
/// Her SaveChanges'te neyin değiştiğini işlem kaydına ekler. Kayıt, değişiklikle aynı işlemde yazılır: değişiklik geri
/// alınırsa kaydı da olmaz. Anlatımda beklenmedik bir hata olursa iş (ör. ödeme onayı) yine kaydedilir, hata teknik günlüğe düşer.
/// Neyin nasıl anlatıldığı <see cref="ActivityDescriber"/>'da.
/// </summary>
internal sealed partial class ActivityInterceptor(IActivityActor actor, TimeProvider time, ILogger<ActivityInterceptor> logger) : SaveChangesInterceptor
{
    private static readonly AsyncLocal<bool> Muted = new();

    /// <summary>
    /// Toplu otomatik işlerde (kurla bütün fiyatların yenilenmesi) kayıt başına satır yazılmaz; iş kendi özet kaydını yazar.
    /// <c>using (ActivityInterceptor.Mute()) { ... }</c> bloğu içindeki kayıtlar için geçerlidir.
    /// </summary>
    public static IDisposable Mute()
    {
        Muted.Value = true;
        return new Unmute();
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is AppDbContext db && !Muted.Value)
        {
            try
            {
                List<EntityEntry> entries = [.. db.ChangeTracker.Entries()]; // Entries() DetectChanges çalıştırır
                Record(db, entries, await ReadNamesAsync(db, entries, cancellationToken));
            }
#pragma warning disable CA1031 // Kayıt tutulamadı diye sipariş ya da ödeme kaybedilmez.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                Forget(db);
                LogDescribeFailed(logger, ex);
            }
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is AppDbContext db && !Muted.Value)
        {
            Record(db, [.. db.ChangeTracker.Entries()], ActivityNames.None);
        }

        return base.SavingChanges(eventData, result);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        Forget(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    private void Record(AppDbContext db, List<EntityEntry> entries, ActivityNames names)
    {
        var now = time.GetUtcNow();
        foreach (var described in ActivityDescriber.Describe(entries, names))
        {
            db.ActivityLog.Add(ActivityRecord.Create(now, actor, described.Entry, described.SubjectType, described.SubjectId));
        }
    }

    /// <summary>Eşzamanlılık çakışmasında EF, SaveChangesFailed'i çağırmaz; bekleyen kayıtlar burada çıkarılır.</summary>
    public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(
        ConcurrencyExceptionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return base.ThrowingConcurrencyExceptionAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult ThrowingConcurrencyException(ConcurrencyExceptionEventData eventData, InterceptionResult result)
    {
        Forget(eventData.Context);
        return base.ThrowingConcurrencyException(eventData, result);
    }

    /// <summary>Yalnızca gerektiğinde (ürünün kategorisi değişti, yorum geldi/onaylandı) küçük bir sorgu.</summary>
    private static async Task<ActivityNames> ReadNamesAsync(AppDbContext db, List<EntityEntry> entries, CancellationToken cancellationToken)
    {
        var categoryIds = new HashSet<int>();
        var productIds = new HashSet<int>();
        foreach (var entry in entries.Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (entry.Entity is ProductReview review)
            {
                productIds.Add(review.ProductId);
            }
            else if (entry.Entity is Product)
            {
                var category = entry.Property(nameof(Product.CategoryId));
                if (entry.State == EntityState.Modified && Equals(category.OriginalValue, category.CurrentValue))
                {
                    continue;
                }

                foreach (var id in new[] { category.OriginalValue, category.CurrentValue }.OfType<int>())
                {
                    categoryIds.Add(id);
                }
            }
        }

        if (categoryIds.Count == 0 && productIds.Count == 0)
        {
            return ActivityNames.None;
        }

        var categories = categoryIds.Count == 0
            ? []
            : await db.Categories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).Select(c => new { c.Id, c.Name }).ToListAsync(cancellationToken);
        var products = productIds.Count == 0
            ? []
            : await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).Select(p => new { p.Id, p.Name }).ToListAsync(cancellationToken);
        return new ActivityNames(
            categories.ToDictionary(c => c.Id, c => c.Name.Get("tr")),
            products.ToDictionary(p => p.Id, p => p.Name.Get("tr")));
    }

    /// <summary>Kayıt başarısız: bekleyen satırlar bağlamdan çıkarılır; aynı bağlamla tekrar denenirse çift yazılmasın.</summary>
    private static void Forget(DbContext? context)
    {
        if (context is not AppDbContext db)
        {
            return;
        }

        foreach (var entry in db.ChangeTracker.Entries<ActivityRecord>().Where(e => e.State == EntityState.Added).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Değişiklik işlem kaydına çevrilemedi; değişikliğin kendisi kaydediliyor.")]
    private static partial void LogDescribeFailed(ILogger logger, Exception exception);

    private sealed class Unmute : IDisposable
    {
        public void Dispose() => Muted.Value = false;
    }
}
