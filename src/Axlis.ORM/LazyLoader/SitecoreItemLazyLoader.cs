using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.Results;
using Axlis.ORM.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.LazyLoader;

/// <summary>
/// Default <see cref="IItemLazyLoader"/> for items that have no loader of their own. It fetches items on demand via
/// <see cref="IItemSource"/>, in the language that is current when they are loaded, and through
/// <see cref="SitecoreItemCacheManager"/> so lazy re-fetches are cache-backed.
/// <para>
/// The methods are synchronous because they are called from <c>ExtendedItem</c> property
/// getters. They wrap the async service call with <c>GetAwaiter().GetResult()</c> which is safe
/// in ASP.NET Core (no ambient synchronization context) but should be avoided in non-ASP environments.
/// </para>
/// </summary>
public sealed class SitecoreItemLazyLoader : IItemLazyLoader, IItemChildrenLoader, IBaseTemplateLoader
{
    private readonly RequestItemLoader _loader;

    /// <summary>
    /// Initializes a new instance of <see cref="SitecoreItemLazyLoader"/>.
    /// </summary>
    public SitecoreItemLazyLoader(
        ISitecoreService sitecoreService,
        SitecoreItemCacheManager cacheManager,
        ILogger<SitecoreItemLazyLoader>? logger = null)
        => _loader = CreateLoader(sitecoreService, cacheManager, null, logger);

    /// <summary>
    /// Initializes a new instance of <see cref="SitecoreItemLazyLoader"/> that reports children it could
    /// not load to <paramref name="diagnosticsSink"/>.
    /// </summary>
    public SitecoreItemLazyLoader(
        ISitecoreService sitecoreService,
        SitecoreItemCacheManager cacheManager,
        IOptions<AxlisOptions> options,
        IAxlisDiagnosticsSink diagnosticsSink,
        ILogger<SitecoreItemLazyLoader>? logger = null)
        => _loader = CreateLoader(
            sitecoreService, cacheManager, options.Value.EnableDiagnostics ? diagnosticsSink : null, logger);

    /// <inheritdoc/>
    public Item? LoadItem(string idOrPath) => _loader.LoadItem(idOrPath);

    /// <inheritdoc/>
    public bool TryLoadRemainingChildren(Item item) => _loader.TryLoadRemainingChildren(item);

    /// <inheritdoc/>
    public bool TryLoadBaseTemplates(IReadOnlyCollection<Item> items) => _loader.TryLoadBaseTemplates(items);

    private static RequestItemLoader CreateLoader(
        ISitecoreService sitecoreService,
        SitecoreItemCacheManager cacheManager,
        IAxlisDiagnosticsSink? diagnosticsSink,
        ILogger? logger)
        => new(new ItemFetcher(sitecoreService, cacheManager, diagnosticsSink, logger), origin: null);
}
