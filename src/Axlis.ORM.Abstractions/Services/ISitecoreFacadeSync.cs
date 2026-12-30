namespace Axlis.ORM.Services;

/// <summary>
/// Strongly-typed access to items without <c>async</c>, for sources that have the items at hand. Implemented by the
/// <c>Axlis.ORM.SitecoreApi</c> packages. The same model classes work here and with <see cref="ISitecoreFacade"/>.
/// </summary>
/// <remarks>
/// Unlike <see cref="ISitecoreFacade"/>, it does not hide exceptions. An item that does not exist, or that the user
/// may not read, is <c>null</c>.
/// </remarks>
public interface ISitecoreFacadeSync
{
    /// <summary>Gets an item by its Sitecore path or ID, in the current language, site and database.</summary>
    T? GetItemByPath<T>(string path) where T : class, IBaseItem;

    /// <summary>Gets an item by its ID, in the current language, site and database.</summary>
    T? GetItemById<T>(string id) where T : class, IBaseItem;

    /// <summary>Gets an item in the language, site, database and version of a request.</summary>
    /// <exception cref="ArgumentException">The request names something that does not exist, such as a database.</exception>
    /// <exception cref="NotSupportedException">The request has a part that the item source does not support.</exception>
    T? GetItem<T>(ItemRequest request) where T : class, IBaseItem;

    /// <summary>Gets several items. The result has the same order as the requests.</summary>
    /// <exception cref="ArgumentException">A request names something that does not exist, such as a database.</exception>
    /// <exception cref="NotSupportedException">A request has a part that the item source does not support.</exception>
    IReadOnlyList<T?> GetItems<T>(IEnumerable<ItemRequest> requests) where T : class, IBaseItem;
}
