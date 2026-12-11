using CrochetSweett.Application.Notifications;

namespace CrochetSweett.Infrastructure.Email;

public enum OutboxStatus
{
    Pending,
    Sent,

    /// <summary>Çok denendi, bırakıldı.</summary>
    Failed,

    /// <summary>Gönderilmeyecek (ör. alıcı yok, kayıt silinmiş).</summary>
    Skipped,
}

/// <summary>Giden kutusu satırı. İçerik saklanmaz: gönderim anında kayıttan (sipariş, mesaj...) üretilir.</summary>
public sealed class OutboxEmail
{
    public const int MaxAttempts = 8;

    private OutboxEmail()
    {
        Culture = string.Empty;
    }

    public long Id { get; private set; }

    public EmailKind Kind { get; private set; }

    public int ReferenceId { get; private set; }

    public string Culture { get; private set; }

    /// <summary>Müşteri adresi; null ise satıcıya gider.</summary>
    public string? Recipient { get; private set; }

    public OutboxStatus Status { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset DueAt { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    public static OutboxEmail Create(EmailKind kind, int referenceId, string culture, string? recipient, DateTimeOffset now) => new()
    {
        Kind = kind,
        ReferenceId = referenceId,
        Culture = culture,
        Recipient = recipient,
        Status = OutboxStatus.Pending,
        CreatedAt = now,
        DueAt = now,
    };

    public void MarkSent(DateTimeOffset now)
    {
        Status = OutboxStatus.Sent;
        SentAt = now;
        LastError = null;
    }

    /// <summary>Artan bekleme: 1, 4, 9, 16... dakika; MaxAttempts'tan sonra bırakılır.</summary>
    public void MarkFailed(string error, DateTimeOffset now)
    {
        Attempts++;
        LastError = error.Length > 1000 ? error[..1000] : error;
        if (Attempts >= MaxAttempts)
        {
            Status = OutboxStatus.Failed;
            return;
        }

        DueAt = now.AddMinutes(Attempts * Attempts);
    }

    /// <summary>Elle tekrar dene (admin): deneme sayacı sıfırlanır.</summary>
    public void Requeue(DateTimeOffset now)
    {
        Status = OutboxStatus.Pending;
        Attempts = 0;
        DueAt = now;
        SentAt = null;
    }

    public void MarkSkipped(string reason, DateTimeOffset now)
    {
        Status = OutboxStatus.Skipped;
        LastError = reason.Length > 1000 ? reason[..1000] : reason;
        SentAt = now;
    }
}
