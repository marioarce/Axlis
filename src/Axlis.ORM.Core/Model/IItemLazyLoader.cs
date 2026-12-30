namespace Axlis.ORM.Core;

/// <summary>
/// Abstraction for on-demand item fetching, used by <see cref="ExtendedItem"/>
/// and <see cref="AxesAdapter"/> to lazy-load missing parent/children data.
/// Every item that the <c>Axlis.ORM</c> package fetches has one, see <see cref="Item.Loader"/>. The one that is
/// registered in DI is a fallback for other items. The <c>UseAxlis(IServiceProvider)</c> extension method sets it.
/// </summary>
public interface IItemLazyLoader
{
    /// <summary>
    /// Fetches a fully-loaded item by its ID or path, returning it as a raw <see cref="Item"/>,
    /// or <c>null</c> if not found.
    /// </summary>
    /// <param name="idOrPath">The Sitecore item ID (GUID string) or full path.</param>
    Item? LoadItem(string idOrPath);
}
