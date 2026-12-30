namespace Axlis.ORM.Core;

/// <summary>
/// Optional addition to <see cref="IItemLazyLoader"/> for loaders that can load children page by page.
/// <see cref="AxesAdapter"/> uses it when an item has more children than its first page.
/// </summary>
public interface IItemChildrenLoader
{
    /// <summary>
    /// Loads the children that <paramref name="item"/> is missing, and sets all of them at once.
    /// Safe to call from several threads.
    /// </summary>
    /// <param name="item">An item with some or none of its children.</param>
    /// <returns>
    /// <c>true</c> when the item has all its children. <c>false</c> when a page could not be loaded. The
    /// loader has reported the reason, and the item keeps the children it had.
    /// </returns>
    bool TryLoadRemainingChildren(Item item);
}
