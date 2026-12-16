namespace CrochetSweett.Application.Activity;

public enum ActivityCategory
{
    Order,
    Payment,
    Catalog,
    Content,
    Shipping,
    Customer,
    Email,
    Security,
    System,
}

public enum ActivityLevel
{
    Info,

    /// <summary>Dikkat: hatalı giriş, başarısız ödeme, gönderilemeyen e-posta.</summary>
    Warning,

    /// <summary>Satıcının ya da geliştiricinin bakması gereken sorun.</summary>
    Error,
}

/// <summary>Tek bir alan değişikliği ("Fiyat (TRY)", "1.950,00", "2.000,00"). Eklemede Old, silmede New null olur.</summary>
public sealed record ActivityChange(string Field, string? Old, string? New);

/// <summary>
/// Elle yazılan kayıt (giriş, ödeme uyarısı, sistem hatası). Veri değişiklikleri bunu beklemez; SaveChanges sırasında
/// kendiliğinden kaydedilir. Metinlere müşterinin adı, adresi, e-postası ya da mesajı yazılmaz (KVKK).
/// </summary>
public sealed record ActivityEntry(ActivityCategory Category, ActivityLevel Level, string Summary)
{
    /// <summary>Neyle ilgili: sipariş numarası, ürün adı vb.</summary>
    public string? Subject { get; init; }

    public IReadOnlyList<ActivityChange> Changes { get; init; } = [];

    /// <summary>İşi yapan; boşsa istekten bulunur.</summary>
    public string? Actor { get; init; }

    /// <summary>Doluysa aynı olay (özet + konu) bu süre içinde bir kez yazılır (her saat tekrarlanan uyarılar listeyi doldurmasın).</summary>
    public TimeSpan? QuietFor { get; init; }
}

public interface IActivityLog
{
    /// <summary>Kaydı ayrı bir bağlantıyla yazar. Hiçbir zaman hata fırlatmaz: kayıt yazılamadı diye giriş ya da ödeme bozulmaz.</summary>
    Task WriteAsync(ActivityEntry entry);

    Task<ActivityPage> SearchAsync(ActivityQuery query, CancellationToken cancellationToken = default);

    /// <summary>Verilen andan beri "hata" düzeyindeki kayıt sayısı (panel uyarısı).</summary>
    Task<int> CountErrorsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default);

    /// <summary>Saklama süresi dolan kayıtları siler (bakım işi).</summary>
    Task<int> PurgeAsync(DateTimeOffset before, CancellationToken cancellationToken = default);
}

/// <summary>O an işi yapan kim: admin e-postası, "Müşteri" ya da "Sistem". Web katmanı istekten bulur.</summary>
public interface IActivityActor
{
    string Name { get; }

    /// <summary>Sadece yönetim tarafındaki işlemlerde dolu; müşterinin IP adresi kaydedilmez.</summary>
    string? Ip { get; }

    /// <summary>Teknik günlükteki (App_Data/logs) aynı isteği bulmak için.</summary>
    string? TraceId { get; }
}

/// <summary>Arama ölçütleri. From ve To günleri dahildir (gün sonuna kadar), Türkiye saatiyle.</summary>
public sealed record ActivityQuery(ActivityCategory? Category, bool ProblemsOnly, string? Text, DateOnly? From, DateOnly? To, int Page);

public sealed record ActivityPage(IReadOnlyList<ActivityItem> Items, int Page, bool HasNext);

public sealed record ActivityItem(
    long Id,
    DateTimeOffset At,
    ActivityCategory Category,
    ActivityLevel Level,
    string Summary,
    string? Subject,
    string? SubjectType,
    int? SubjectId,
    string Actor,
    string? Ip,
    string? TraceId,
    IReadOnlyList<ActivityChange> Changes);
