namespace Axlis.ORM.Services;

/// <summary>
/// Optional addition to <see cref="ISitecoreService"/> for data sources that return children page by page.
/// Implemented by <c>SitecoreService</c> in <c>Axlis.ORM.GraphQL</c>.
/// </summary>
public interface ISitecoreChildrenService
{
    /// <summary>Fetches one page of the children of an item.</summary>
    /// <param name="idOrPath">The ID or path of the item that holds the children.</param>
    /// <param name="after">The cursor of the previous page, or <c>null</c> for the first page.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page, or <c>null</c> if the item was not found.</returns>
    Task<ItemChildrenPage?> GetChildrenPageAsync(string idOrPath, string? after, CancellationToken ct = default);
}
