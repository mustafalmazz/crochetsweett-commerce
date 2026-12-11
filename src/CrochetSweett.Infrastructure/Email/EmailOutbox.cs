using CrochetSweett.Application.Notifications;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Email;

internal sealed class EmailOutbox(AppDbContext db, TimeProvider time) : IEmailOutbox
{
    /// <summary>Gönderim yarıda kalırsa (uygulama kapandı) bu süre sonra tekrar denenir.</summary>
    private static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyList<PendingEmail>> ListDueAsync(int max, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        return await db.OutboxEmails.AsNoTracking()
            .Where(e => e.Status == OutboxStatus.Pending && e.DueAt <= now)
            .OrderBy(e => e.DueAt).ThenBy(e => e.Id)
            .Take(max)
            .Select(e => new PendingEmail(e.Id, e.Kind, e.ReferenceId, e.Culture, e.Recipient, e.Attempts))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> AnyDueAsync(CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        return db.OutboxEmails.AnyAsync(e => e.Status == OutboxStatus.Pending && e.DueAt <= now, cancellationToken);
    }

    public async Task<IReadOnlyList<OutboxEmailView>> ListRecentAsync(int max, CancellationToken cancellationToken = default)
    {
        var rows = await db.OutboxEmails.AsNoTracking()
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Take(max)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(e => new OutboxEmailView(e.Id, e.Kind, e.ReferenceId, e.Recipient, e.Status.ToString(), e.Attempts, e.LastError, e.CreatedAt, e.SentAt))];
    }

    public async Task<bool> RetryAsync(long id, CancellationToken cancellationToken = default)
    {
        var email = await db.OutboxEmails.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (email is null || email.Status is not (OutboxStatus.Failed or OutboxStatus.Skipped))
        {
            return false;
        }

        email.Requeue(time.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TryClaimAsync(long id, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var lease = now.Add(ClaimLease);
        var claimed = await db.OutboxEmails
            .Where(e => e.Id == id && e.Status == OutboxStatus.Pending && e.DueAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.DueAt, lease), cancellationToken);
        return claimed == 1;
    }

    public Task MarkSentAsync(long id, CancellationToken cancellationToken = default) =>
        UpdateAsync(id, e => e.MarkSent(time.GetUtcNow()), cancellationToken);

    public Task MarkFailedAsync(long id, string failure, CancellationToken cancellationToken = default) =>
        UpdateAsync(id, e => e.MarkFailed(failure, time.GetUtcNow()), cancellationToken);

    public Task MarkSkippedAsync(long id, string reason, CancellationToken cancellationToken = default) =>
        UpdateAsync(id, e => e.MarkSkipped(reason, time.GetUtcNow()), cancellationToken);

    private async Task UpdateAsync(long id, Action<OutboxEmail> change, CancellationToken cancellationToken)
    {
        var email = await db.OutboxEmails.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (email is null)
        {
            return;
        }

        change(email);
        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>İş servislerinin e-posta kuyruğuna yazması: kayıt, iş değişikliğiyle aynı SaveChanges'te gider.</summary>
internal static class Outbox
{
    public static void Enqueue(this AppDbContext db, EmailKind kind, int referenceId, string culture, string? recipient, DateTimeOffset now) =>
        db.OutboxEmails.Add(OutboxEmail.Create(kind, referenceId, culture, recipient, now));

    /// <summary>Satıcıya giden bildirim (Türkçe).</summary>
    public static void EnqueueForSeller(this AppDbContext db, EmailKind kind, int referenceId, DateTimeOffset now) =>
        db.Enqueue(kind, referenceId, "tr", null, now);
}
