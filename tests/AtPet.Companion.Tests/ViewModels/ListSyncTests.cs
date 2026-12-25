using System.Collections.ObjectModel;
using System.Collections.Specialized;
using AtPet.Companion.ViewModels;

namespace AtPet.Companion.Tests.ViewModels;

public sealed class ListSyncTests
{
    sealed class Item(int key)
    {
        public int Key { get; } = key;
        public int Updates { get; set; }
    }

    static void Update(ObservableCollection<Item> items, params int[] source) => ListSync.Update(items, source,
        (item, key) => item.Key == key, key => new(key), (item, _) => item.Updates++);

    [Fact]
    public void Follows_any_change_and_keeps_what_stays()
    {
        var random = new Random(7);
        ObservableCollection<Item> items = [];
        for (int round = 0; round < 500; round++)
        {
            int[] wanted = [.. Enumerable.Range(0, 12).Where(_ => random.Next(2) == 0).OrderBy(_ => random.Next())];
            var before = items.ToDictionary(item => item.Key);
            Update(items, wanted);
            Assert.Equal(wanted, items.Select(item => item.Key));
            Assert.All(items.Where(item => before.ContainsKey(item.Key)), item => Assert.Same(before[item.Key], item));
        }
    }

    [Fact]
    public void An_unchanged_list_raises_nothing()
    {
        ObservableCollection<Item> items = [];
        Update(items, 1, 2, 3);
        items.CollectionChanged += (_, _) => Assert.Fail("The list was touched.");
        Update(items, 1, 2, 3);
        Assert.All(items, item => Assert.Equal(1, item.Updates));
    }

    [Fact]
    public void Removing_the_first_leaves_the_others_alone()
    {
        ObservableCollection<Item> items = [];
        Update(items, 1, 2, 3);
        List<NotifyCollectionChangedAction> changes = [];
        items.CollectionChanged += (_, e) => changes.Add(e.Action);
        Update(items, 2, 3);
        Assert.Equal([NotifyCollectionChangedAction.Remove], changes);
    }

    [Fact]
    public void Equal_entries_are_all_shown()
    {
        ObservableCollection<Item> items = [];
        Update(items, 1, 1, 2);
        Update(items, 1, 1, 1);
        Assert.Equal([1, 1, 1], items.Select(item => item.Key));
        Update(items, 1);
        Assert.Single(items);
    }
}
