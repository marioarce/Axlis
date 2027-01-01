namespace Axlis.ORM.Core;

/// <summary>
/// Holds the children collection for an <see cref="Item"/>, including its loaded state
/// and the authoritative total count (for partial-load detection).
/// </summary>
public sealed class ItemChildrenData
{
    private readonly bool _loaded;
    private readonly IReadOnlyCollection<IItem>? _children;
    private readonly int? _totalCount;
    private readonly string? _endCursor;

    /// <param name="children">Child items to store.</param>
    /// <param name="totalCount">Authoritative total count from the source; null if unknown.</param>
    public ItemChildrenData(IReadOnlyCollection<IItem>? children, int? totalCount = null)
        : this(children, totalCount, endCursor: null)
    {
    }

    /// <param name="children">Child items to store.</param>
    /// <param name="totalCount">Authoritative total count from the source; null if unknown.</param>
    /// <param name="endCursor">The cursor of the last child, to load the rest with; null if unknown.</param>
    public ItemChildrenData(IReadOnlyCollection<IItem>? children, int? totalCount, string? endCursor)
    {
        _children = children;
        _loaded = children?.Count > 0;
        _totalCount = totalCount;
        _endCursor = endCursor;
    }

    /// <summary>Gets a value indicating whether the children collection has been loaded and contains data.</summary>
    public bool Loaded => _loaded;

    /// <summary>Gets the child items, or <c>null</c> if none were given. An empty list means that there are none.</summary>
    public IReadOnlyCollection<IItem>? Children => _children;

    /// <summary>
    /// Gets the authoritative total count from the source, or <c>null</c> if unknown.
    /// When set and greater than <see cref="Children"/>.Count, the local collection is a partial load.
    /// </summary>
    public int? TotalCount => _totalCount;

    /// <summary>Gets the cursor of the last loaded child, or <c>null</c> if unknown.</summary>
    public string? EndCursor => _endCursor;

    /// <summary>Gets a value indicating whether the source has more children than were loaded.</summary>
    public bool IsPartial => _totalCount > (_children?.Count ?? 0);
}
