using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace CrochetSweett.Infrastructure.Persistence;

/// <summary>
/// Formlarda taşınan eşzamanlılık belirteci (RowVersion, base64). Kullanım (servislerde):
/// <code>
/// var product = await LoadAsync(id);
/// if (!RowVersions.TryExpect(db.Entry(product), input.Version)) return OperationResult.Conflict();
/// ... domain metodu ...
/// try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return OperationResult.Conflict(); }
/// </code>
/// Kontrol iki katmanlı: önce yüklenen sürümle karşılaştırma (hızlı, net mesaj), sonra SaveChanges'te veritabanı
/// (arada başka bir kayıt olursa). AuditInterceptor sayesinde alt kayıt değişiklikleri de kökün sürümünü değiştirir.
/// </summary>
internal static class RowVersions
{
    public const string PropertyName = "RowVersion";

    public static string Encode(EntityEntry entry) =>
        entry.Property(PropertyName).CurrentValue is byte[] bytes ? Convert.ToBase64String(bytes) : string.Empty;

    /// <summary>
    /// Formdan gelen sürüm yüklenen kayıtla aynıysa true döner ve SaveChanges'in WHERE koşulu için orijinal değer yapılır.
    /// Boş/bozuk/farklı sürümde false (çağıran Conflict döner).
    /// </summary>
    public static bool TryExpect(EntityEntry entry, string? version)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (string.IsNullOrWhiteSpace(version))
        {
            return false;
        }

        byte[] expected;
        try
        {
            expected = Convert.FromBase64String(version);
        }
        catch (FormatException)
        {
            return false;
        }

        var property = entry.Property(PropertyName);
        if (property.CurrentValue is not byte[] current || !current.AsSpan().SequenceEqual(expected))
        {
            return false;
        }

        property.OriginalValue = expected;
        return true;
    }
}
