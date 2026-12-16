using CrochetSweett.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace CrochetSweett.Infrastructure.Persistence;

/// <summary>İzlenen kayıtlar arasında yabancı anahtarlarla alt kayıttan sahibine çıkar (ör. fiyat → ürün).</summary>
internal static class EntityRoots
{
    private const int MaxDepth = 8;

    /// <summary>Kaydın kendisi ya da ona en yakın IAuditable sahibi; izlenmiyorsa null.</summary>
    public static EntityEntry? Find(EntityEntry entry, IReadOnlyList<EntityEntry> all) => Find(entry, all, 0);

    /// <summary>Doğrudan bağlı olduğu, verilen türdeki sahip.</summary>
    public static T? Principal<T>(EntityEntry entry, IReadOnlyList<EntityEntry> all)
        where T : class =>
        entry.Metadata.GetForeignKeys()
            .Where(key => key.PrincipalEntityType.ClrType == typeof(T))
            .Select(key => PrincipalOf(entry, key, all)?.Entity as T)
            .FirstOrDefault(principal => principal is not null);

    private static EntityEntry? Find(EntityEntry entry, IReadOnlyList<EntityEntry> all, int depth)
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
            if (PrincipalOf(entry, foreignKey, all) is { } principal && Find(principal, all, depth + 1) is { } root)
            {
                return root;
            }
        }

        return null;
    }

    private static EntityEntry? PrincipalOf(EntityEntry entry, IForeignKey foreignKey, IReadOnlyList<EntityEntry> all)
    {
        // Silinen kayıtta güncel değer sıfırlanmış olabilir; orijinal değer sahibini gösterir.
        var values = foreignKey.Properties
            .Select(p => entry.State == EntityState.Deleted ? entry.Property(p.Name).OriginalValue : entry.Property(p.Name).CurrentValue)
            .ToArray();
        if (values.Any(v => v is null))
        {
            return null;
        }

        return all.FirstOrDefault(e =>
            e.Metadata == foreignKey.PrincipalEntityType
            && foreignKey.PrincipalKey.Properties.Select(p => e.Property(p.Name).CurrentValue).SequenceEqual(values));
    }
}
