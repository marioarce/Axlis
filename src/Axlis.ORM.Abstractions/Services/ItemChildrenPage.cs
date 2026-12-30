namespace Axlis.ORM.Services;

/// <summary>One page of the children of an item.</summary>
public sealed class ItemChildrenPage
{
    /// <summary>Initializes a new instance of <see cref="ItemChildrenPage"/>.</summary>
    /// <param name="items">The children in this page.</param>
    /// <param name="hasNext">Whether more children follow this page.</param>
    /// <param name="endCursor">The cursor to ask for the next page with.</param>
    public ItemChildrenPage(IReadOnlyList<IItem> items, bool hasNext, string? endCursor)
    {
        Items = items;
        HasNext = hasNext;
        EndCursor = endCursor;
    }

    /// <summary>Gets the children in this page.</summary>
    public IReadOnlyList<IItem> Items { get; }

    /// <summary>Gets a value indicating whether more children follow this page.</summary>
    public bool HasNext { get; }

    /// <summary>Gets the cursor to ask for the next page with.</summary>
    public string? EndCursor { get; }
}
