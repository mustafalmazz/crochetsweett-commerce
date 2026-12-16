using CrochetSweett.Application.Activity;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrochetSweett.Infrastructure.Activity;

internal sealed partial class ActivityLog(
    IServiceScopeFactory scopes,
    IActivityActor actor,
    IMemoryCache cache,
    TimeProvider time,
    ILogger<ActivityLog> logger) : IActivityLog
{
    public const int PageSize = 50;
    private const int TextMaxLength = 100;
    private static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);

    public async Task WriteAsync(ActivityEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        object? quietKey = entry.QuietFor is null ? null : ("activity-quiet", entry.Summary, entry.Subject);
        if (quietKey is not null && cache.TryGetValue(quietKey, out _))
        {
            return;
        }

        try
        {
            // Kendi bağlantısı: çağıranın yarım kalmış değişikliklerini kaydetmez, onun hatasından da etkilenmez.
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ActivityLog.Add(ActivityRecord.Create(time.GetUtcNow(), actor, entry));
            await db.SaveChangesAsync(CancellationToken.None);
            if (quietKey is not null && entry.QuietFor is { } quiet)
            {
                cache.Set(quietKey, true, quiet);
            }
        }
#pragma warning disable CA1031 // Kayıt yazılamaması asıl işi (giriş, ödeme) bozmamalı; teknik günlüğe düşer.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogWriteFailed(logger, ex, entry.Summary);
        }
    }

    public async Task<ActivityPage> SearchAsync(ActivityQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var records = db.ActivityLog.AsNoTracking();

        if (query.Category is { } category)
        {
            records = records.Where(a => a.Category == category);
        }

        if (query.ProblemsOnly)
        {
            records = records.Where(a => a.Level == ActivityLevel.Warning || a.Level == ActivityLevel.Error);
        }

        if (query.From is { } from)
        {
            var start = StartOfDay(from);
            records = records.Where(a => a.At >= start);
        }

        if (query.To is { } to)
        {
            var end = StartOfDay(to).AddDays(1);
            records = records.Where(a => a.At < end);
        }

        var text = query.Text?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            text = text.Length > TextMaxLength ? text[..TextMaxLength] : text;
            records = records.Where(a =>
                a.Summary.Contains(text)
                || (a.Subject != null && a.Subject.Contains(text))
                || a.Actor.Contains(text)
                || a.TraceId == text
                || (a.Changes != null && a.Changes.Contains(text)));
        }

        var page = Math.Clamp(query.Page, 1, 10_000);
        var rows = await records
            .OrderByDescending(a => a.At).ThenByDescending(a => a.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize + 1)
            .ToListAsync(cancellationToken);
        var items = await LinkOrdersAsync(db, [.. rows.Take(PageSize).Select(r => r.ToItem())], cancellationToken);
        return new ActivityPage(items, page, rows.Count > PageSize);
    }

    public async Task<int> CountErrorsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ActivityLog
            .CountAsync(a => a.Level == ActivityLevel.Error && a.At >= since, cancellationToken);
    }

    public async Task<int> PurgeAsync(DateTimeOffset before, CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ActivityLog
            .Where(a => a.At < before)
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Yeni oluşan siparişin kimliği kayıt anında bilinmez; sipariş numarasından bulunur ki satırdan siparişe gidilebilsin.</summary>
    private static async Task<IReadOnlyList<ActivityItem>> LinkOrdersAsync(AppDbContext db, List<ActivityItem> items, CancellationToken cancellationToken)
    {
        var numbers = items.Where(NeedsOrder).Select(i => i.Subject!).Distinct(StringComparer.Ordinal).ToList();
        if (numbers.Count == 0)
        {
            return items;
        }

        var ids = await db.Orders.AsNoTracking()
            .Where(o => numbers.Contains(o.Number))
            .Select(o => new { o.Number, o.Id })
            .ToDictionaryAsync(o => o.Number, o => o.Id, StringComparer.Ordinal, cancellationToken);
        return [.. items.Select(i => NeedsOrder(i) && ids.TryGetValue(i.Subject!, out var id) ? i with { SubjectType = "Order", SubjectId = id } : i)];

        static bool NeedsOrder(ActivityItem item) =>
            item is { SubjectId: null, Subject: not null, Category: ActivityCategory.Order or ActivityCategory.Payment };
    }

    /// <summary>Adres çubuğundan gelen uç tarihler (0001, 9999) taşma hatası vermesin diye makul aralığa çekilir.</summary>
    private static DateTimeOffset StartOfDay(DateOnly day)
    {
        var safe = day.Year < 2000 ? new DateOnly(2000, 1, 1) : day.Year > 2200 ? new DateOnly(2200, 1, 1) : day;
        return new DateTimeOffset(safe.ToDateTime(TimeOnly.MinValue), TurkeyOffset);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "İşlem kaydı yazılamadı: {Summary}")]
    private static partial void LogWriteFailed(ILogger logger, Exception exception, string summary);
}

/// <summary>İstek yokken (başlangıç, EF araçları) işi yapan "Sistem"dir. Web katmanı kendi karşılığını kaydeder.</summary>
internal sealed class SystemActivityActor : IActivityActor
{
    public const string SystemName = "Sistem";

    public string Name => SystemName;

    public string? Ip => null;

    public string? TraceId => null;
}
