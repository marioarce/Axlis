namespace Axlis.ORM.Core;

/// <summary>Works on an item together with the items that were fetched with it.</summary>
internal static class ItemGraph
{
    /// <summary>
    /// Gives a loader to an item and to everything that was fetched with it: parents, children and the targets
    /// of reference fields. Call it before other threads can see the item, so before it is cached or returned.
    /// </summary>
    /// <remarks>
    /// An item that already has a loader keeps it, and the walk stops there. It also stops at an item with a
    /// reader, which needs no loader, and reads nothing that is not there yet. The first item gets its loader last,
    /// so when an item has one, the items below it have one as well.
    /// </remarks>
    /// <param name="root">The fetched item.</param>
    /// <param name="loader">The loader.</param>
    public static void AttachLoader(Item root, IItemLazyLoader loader)
    {
        // A list and not recursion, because a graph can be deep. The set ends cycles: a child knows its parent.
        var items = new List<Item>();
        var seen = new HashSet<Item>();
        Add(root);

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            Add(item.Parent);
            AddAll(item.ChildrenData?.Children);

            foreach (var field in item.Fields?.OfType<ItemTemplateField>() ?? Enumerable.Empty<ItemTemplateField>())
            {
                Add(field.LoadedTargetItem);
                AddAll(field.LoadedTargetItems);
            }
        }

        for (var i = items.Count - 1; i >= 0; i--)
        {
            items[i].SetLoader(loader);
        }

        void Add(IItem? candidate)
        {
            if (candidate is Item { Loader: null, HasReader: false } item && seen.Add(item))
            {
                items.Add(item);
            }
        }

        void AddAll(IEnumerable<IItem>? candidates)
        {
            foreach (var candidate in candidates ?? Enumerable.Empty<IItem>())
            {
                Add(candidate);
            }
        }
    }
}
