using System.Collections.ObjectModel;

namespace AtPet.Companion.ViewModels;

internal static class ListSync
{
    /// <summary>
    /// Makes <paramref name="items"/> show <paramref name="source"/> with as few changes as possible. Items
    /// that stay are updated in place, so selection, scroll position and screen readers are not disturbed.
    /// </summary>
    public static void Update<TItem, TSource>(ObservableCollection<TItem> items, IReadOnlyList<TSource> source,
        Func<TItem, TSource, bool> isSame, Func<TSource, TItem> create, Action<TItem, TSource> update)
    {
        for (int i = items.Count - 1; i >= 0; i--)
            if (!source.Any(wanted => isSame(items[i], wanted))) items.RemoveAt(i);

        for (int i = 0; i < source.Count; i++)
        {
            int at = i;
            while (at < items.Count && !isSame(items[at], source[i])) at++;
            if (at == items.Count) items.Insert(i, create(source[i]));
            else
            {
                if (at != i) items.Move(at, i);
                update(items[i], source[i]);
            }
        }
        while (items.Count > source.Count) items.RemoveAt(items.Count - 1);
    }
}
