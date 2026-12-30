namespace Axlis.ORM.GraphQL.Queries;

/// <summary>
/// The number of children to ask for in one request. Experience Edge returns at most
/// <see cref="MaxEntitiesPerRequest"/> entities per request, and every item in the response counts.
/// </summary>
/// <param name="Children">The page size for the children of a requested item.</param>
/// <param name="NestedChildren">The page size for the children of each child.</param>
internal readonly record struct ChildPageSizes(int Children, int NestedChildren)
{
    /// <summary>The Experience Edge limit.</summary>
    public const int MaxEntitiesPerRequest = 1000;

    /// <summary>The highest number of items in one batch query.</summary>
    public const int MaxItemsPerRequest = 50;

    // The rest of the limit is left for the targets of reference fields. Their number depends on the
    // content, and the API has no paging for them.
    private const int MaxTreeEntities = 650;

    // The item itself and two levels of parents.
    private const int EntitiesWithoutChildren = 3;

    /// <summary>
    /// The page sizes for a single item. The queries have the same numbers as variable defaults.
    /// </summary>
    public static ChildPageSizes Single { get; } = new(50, 10);

    /// <summary>Gets the number of entities for one item when every page is full, without reference targets.</summary>
    public int TreeEntities => EntitiesWithoutChildren + (Children * (1 + NestedChildren));

    /// <summary>Returns the page sizes for a request with the given number of items.</summary>
    /// <param name="itemCount">The number of items, at most <see cref="MaxItemsPerRequest"/>.</param>
    public static ChildPageSizes ForItems(int itemCount)
    {
        if (itemCount <= 1)
        {
            return Single;
        }

        const int nestedChildren = 4;
        var children = ((MaxTreeEntities / itemCount) - EntitiesWithoutChildren) / (1 + nestedChildren);
        return new ChildPageSizes(Math.Clamp(children, 1, Single.Children), nestedChildren);
    }
}
