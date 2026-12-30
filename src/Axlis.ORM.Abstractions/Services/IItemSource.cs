namespace Axlis.ORM.Services;

/// <summary>
/// Reads items from one kind of Sitecore API. Implemented by <c>SitecoreService</c> in <c>Axlis.ORM.GraphQL</c>.
/// </summary>
public interface IItemSource
{
    /// <summary>Gets the name of the source, for example <c>graphql</c>. It is a part of the cache keys.</summary>
    string Name { get; }

    /// <summary>Gets the optional parts of a request that this source supports.</summary>
    ItemSourceCapabilities Capabilities { get; }

    /// <summary>
    /// Returns the request with the parts that are not set filled in from the current state of the source.
    /// Call it on the thread of the caller, before any <c>await</c>, because that state can belong to the thread.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <exception cref="NotSupportedException">The request has a part that this source does not support.</exception>
    ItemRequest Resolve(ItemRequest request);

    /// <summary>Fetches an item.</summary>
    /// <param name="request">The request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The item, or <c>null</c> if it does not exist.</returns>
    /// <exception cref="NotSupportedException">The request has a part that this source does not support.</exception>
    Task<IItem?> GetItemAsync(ItemRequest request, CancellationToken ct = default);

    /// <summary>Fetches several items.</summary>
    /// <param name="requests">The requests. They can differ in every part.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>One result for each request, in the same order, with <c>null</c> for an item that does not exist.</returns>
    /// <exception cref="NotSupportedException">A request has a part that this source does not support.</exception>
    Task<IReadOnlyList<IItem?>> GetItemsAsync(IReadOnlyList<ItemRequest> requests, CancellationToken ct = default);

    /// <summary>Fetches one page of the children of an item.</summary>
    /// <param name="parent">The request for the item that holds the children.</param>
    /// <param name="after">The cursor of the previous page, or <c>null</c> for the first page.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The page, or <c>null</c> if the item was not found.</returns>
    /// <exception cref="NotSupportedException">The request has a part that this source does not support.</exception>
    Task<ItemChildrenPage?> GetChildrenAsync(ItemRequest parent, string? after, CancellationToken ct = default);
}
