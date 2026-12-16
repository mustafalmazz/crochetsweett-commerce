using CrochetSweett.Application.Catalog;

namespace CrochetSweett.Infrastructure.Persistence;

/// <summary>
/// Yukarı/aşağı taşıma için ortak mantık: komşuyla yer değiştirir ve tüm listeyi 0..n-1 olarak yeniden numaralar
/// (eski kayıtlarda aynı sıra numarası tekrarlansa bile taşıma görünür bir değişiklik yapar).
/// </summary>
internal static class SortOrdering
{
    /// <summary>Sadece numarası değişen kayıtlar için <paramref name="setOrder"/> çağrılır. Hedef yoksa false.</summary>
    public static bool Move<T>(IReadOnlyList<T> ordered, Func<T, bool> isTarget, MoveDirection direction, Func<T, int> getOrder, Action<T, int> setOrder)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        var list = ordered.ToList();
        var index = list.FindIndex(item => isTarget(item));
        if (index < 0)
        {
            return false;
        }

        var target = direction == MoveDirection.Up ? index - 1 : index + 1;
        if (target >= 0 && target < list.Count)
        {
            (list[index], list[target]) = (list[target], list[index]);
        }

        for (var i = 0; i < list.Count; i++)
        {
            if (getOrder(list[i]) != i)
            {
                setOrder(list[i], i);
            }
        }

        return true;
    }
}
