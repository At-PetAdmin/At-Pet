namespace AtPet.Gateway.Sessions;

/// <summary>A small set that forgets its oldest entry when full. Empty strings are never stored.</summary>
internal sealed class RecentSet(int capacity)
{
    readonly List<string> items = [];

    public int Count => items.Count;
    public bool Contains(string item) => items.Contains(item);
    public void Remove(string item) => items.Remove(item);
    public void Clear() => items.Clear();

    public void Add(string item)
    {
        if (item == "") return;
        if (items.Count == capacity) items.RemoveAt(0);
        items.Add(item);
    }
}
