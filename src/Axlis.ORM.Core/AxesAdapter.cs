namespace Axlis.ORM.Core;

/// <summary>
/// Synthesis-style <see cref="IAxes"/> implementation that wraps an <see cref="Item"/>
/// and provides strongly-typed tree traversal.
/// Lazy-fetches missing parent/children data via <see cref="IItemLazyLoader"/> when needed.
/// </summary>
public sealed class AxesAdapter : IAxes
{
    private readonly Item _item;
    private readonly IItemLazyLoader? _loader;

    /// <param name="item">The item whose axes this adapter represents.</param>
    /// <param name="loader">Optional loader for the missing parent and children. Default: <see cref="Item.Loader"/>.</param>
    public AxesAdapter(Item item, IItemLazyLoader? loader = null)
    {
        _item = item;
        _loader = loader ?? item?.Loader;
    }

    /// <inheritdoc/>
    public IExtendedItem? Parent
    {
        get
        {
            if (_item.Parent == null && !IsRootPath(_item.Path))
            {
                TryUpdateAxes();
            }

            var parent = _item.Parent;
            if (parent is not Item parentItem)
            {
                return null;
            }

            var extended = new ExtendedItem(parentItem);
            return extended;
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<IExtendedItem>? Children
    {
        get
        {
            if (_item.HasChildren && !_item.AreChildrenLoaded && !TryLoadChildren())
            {
                // An incomplete list looks like a complete one, so it is not returned.
                return null;
            }

            var children = _item.ChildrenData?.Children;
            if (children == null)
            {
                return null;
            }

            var result = new List<IExtendedItem>(children.Count);
            foreach (var child in children)
            {
                if (child is Item childItem)
                {
                    result.Add(new ExtendedItem(childItem));
                }
            }
            return result.AsReadOnly();
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<IExtendedItem>? Siblings
    {
        get
        {
            var parentChildren = Parent?.Axes.Children;
            if (parentChildren == null)
            {
                return null;
            }

            var result = new List<IExtendedItem>(parentChildren.Count);
            foreach (var sibling in parentChildren)
            {
                // The parent may hold another object for this item, so the IDs are compared.
                if (sibling == null || ItemTemplate.AreSameId(sibling.InnerItem?.Id, _item.Id)) continue;
                result.Add(sibling);
            }
            return result.AsReadOnly();
        }
    }

    /// <inheritdoc/>
    public T? ClosestParent<T>() where T : class, IExtendedItem
    {
        for (var parent = Parent; parent?.InnerItem is Item item; parent = parent.Axes.Parent)
        {
            var matches = TemplateFilter<T>.Find([item], ExtendedItem.GetLoader(item));
            if (matches == null)
            {
                // A parent further up may not be the closest one.
                return null;
            }

            if (matches.Count > 0 && CreateModel<T>(item) is { } typed)
            {
                return typed;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<T> GetChildren<T>(Func<T, bool>? predicate = null) where T : class, IExtendedItem
    {
        var children = GetItems(Children);
        var matches = TemplateFilter<T>.Find(children, _loader);
        if (matches == null)
        {
            // An incomplete list looks like a complete one, so it is not returned.
            return Array.Empty<T>();
        }

        var result = new List<T>();
        foreach (var inner in matches)
        {
            var typed = CreateModel<T>(inner);
            if (typed == null) continue;
            if (predicate == null || predicate(typed)) result.Add(typed);
        }
        return result.AsReadOnly();
    }

    /// <inheritdoc/>
    public IReadOnlyList<T> GetDescendants<T>(Func<T, bool>? predicate = null) where T : class, IExtendedItem
    {
        var result = new List<T>();
        return TryCollectDescendants(_item, result, predicate) ? result.AsReadOnly() : Array.Empty<T>();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    /// <summary>Loads all children. Returns <c>false</c> when only some of them could be loaded.</summary>
    private bool TryLoadChildren()
    {
        if (_loader is not IItemChildrenLoader childrenLoader)
        {
            TryUpdateAxes();
            return true;
        }

        if (_item.ChildrenData?.Children is not { Count: > 0 })
        {
            // Complete the loaded item first. It may be the cached one, which later requests use.
            TryUpdateAxes(fetched => IsCompleted(fetched, childrenLoader));
        }

        return IsCompleted(_item, childrenLoader);
    }

    private static bool IsCompleted(Item item, IItemChildrenLoader childrenLoader)
        => item.ChildrenData?.IsPartial != true || childrenLoader.TryLoadRemainingChildren(item);

    private void TryUpdateAxes(Action<Item>? prepare = null)
    {
        if (_item.IsFullyLoaded || _loader == null)
        {
            return;
        }

        try
        {
            var fetched = _loader.LoadItem(_item.Id);
            if (fetched == null)
            {
                return;
            }

            prepare?.Invoke(fetched);
            var fetchedData = fetched.ChildrenData;

            var cachedIsPartial = _item.ChildrenData?.TotalCount.HasValue == true
                && _item.ChildrenData.Children?.Count < _item.ChildrenData.TotalCount;

            if ((_item.ChildrenData?.Children is not { Count: > 0 } || cachedIsPartial) && fetchedData?.Children != null)
            {
                _item.SetChildrenData(fetchedData.Children, fetchedData.TotalCount, fetchedData.EndCursor);
            }

            if (fetched.Parent != null)
            {
                _item.SetParent(fetched.Parent);
            }
        }
        catch
        {
            // Swallow — lazy-fetch is best-effort; caller receives null/empty
        }
    }

    private static List<Item> GetItems(IEnumerable<IExtendedItem>? models)
        => models?.Select(model => model.InnerItem).OfType<Item>().ToList() ?? [];

    /// <summary>Adds the descendants of the template. Returns <c>false</c> if base templates could not be loaded.</summary>
    private static bool TryCollectDescendants<T>(Item item, List<T> result, Func<T, bool>? predicate)
        where T : class, IExtendedItem
    {
        var children = GetItems(new ExtendedItem(item).Axes.Children);
        if (TemplateFilter<T>.Find(children, ExtendedItem.GetLoader(item)) is not { } found)
        {
            return false;
        }

        var matches = new HashSet<Item>(found);
        foreach (var child in children)
        {
            var typed = matches.Contains(child) ? CreateModel<T>(child) : null;
            if (typed != null && (predicate == null || predicate(typed)))
            {
                result.Add(typed);
            }

            if (!TryCollectDescendants(child, result, predicate))
            {
                return false;
            }
        }

        return true;
    }

    internal static T? CreateModel<T>(Item item) where T : class, IExtendedItem
    {
        if (typeof(T) == typeof(ExtendedItem) || typeof(T).IsAssignableFrom(typeof(ExtendedItem)))
        {
            var ext = new ExtendedItem(item);
            return ext as T;
        }

        var instance = Activator.CreateInstance(typeof(T)) as T;
        instance?.SetInnerItem(item);
        return instance;
    }

    private static bool IsRootPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        var normalized = path!.TrimEnd('/');
        if (normalized.Length == 0)
        {
            normalized = "/";
        }
        return string.Equals(normalized, "/sitecore", StringComparison.OrdinalIgnoreCase);
    }
}
