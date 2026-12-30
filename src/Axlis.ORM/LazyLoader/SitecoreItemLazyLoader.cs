using System.Runtime.CompilerServices;
using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.Results;
using Axlis.ORM.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Axlis.ORM.LazyLoader;

/// <summary>
/// Default <see cref="IItemLazyLoader"/> that fetches items on demand via <see cref="ISitecoreService"/>,
/// routing through <see cref="SitecoreItemCacheManager"/> so lazy re-fetches are cache-backed.
/// <para>
/// The methods are synchronous because they are called from <c>ExtendedItem</c> property
/// getters. They wrap the async service call with <c>GetAwaiter().GetResult()</c> which is safe
/// in ASP.NET Core (no ambient synchronization context) but should be avoided in non-ASP environments.
/// </para>
/// </summary>
public sealed class SitecoreItemLazyLoader : IItemLazyLoader, IItemChildrenLoader
{
    private const string Tag = "axlis.lazy";

    private readonly ISitecoreService _sitecoreService;
    private readonly SitecoreItemCacheManager _cacheManager;
    private readonly ILogger<SitecoreItemLazyLoader>? _logger;
    private readonly IAxlisDiagnosticsSink? _diagnosticsSink;

    // One lock per item, so that threads that need the same children load them once.
    private readonly ConditionalWeakTable<Item, object> _childrenLocks = new();

    /// <summary>
    /// Initializes a new instance of <see cref="SitecoreItemLazyLoader"/>.
    /// </summary>
    public SitecoreItemLazyLoader(
        ISitecoreService sitecoreService,
        SitecoreItemCacheManager cacheManager,
        ILogger<SitecoreItemLazyLoader>? logger = null)
    {
        _sitecoreService = sitecoreService;
        _cacheManager = cacheManager;
        _logger = logger;
    }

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
        : this(sitecoreService, cacheManager, logger)
    {
        _diagnosticsSink = options.Value.EnableDiagnostics ? diagnosticsSink : null;
    }

    /// <inheritdoc/>
    public Item? LoadItem(string idOrPath)
    {
        _logger?.LogDebug("{Tag}: Lazy-loading item [{IdOrPath}]", Tag, idOrPath);

        try
        {
            var item = _cacheManager
                .GetOrCreateAsync(idOrPath, () => _sitecoreService.GetItemByIdAsync(idOrPath))
                .GetAwaiter()
                .GetResult();

            return item as Item;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "{Tag}: Failed to lazy-load item [{IdOrPath}]", Tag, idOrPath);
            return null;
        }
    }

    /// <inheritdoc/>
    public bool TryLoadRemainingChildren(Item item)
    {
        lock (_childrenLocks.GetValue(item, _ => new object()))
        {
            if (item.ChildrenData?.IsPartial == false)
            {
                return true;
            }

            try
            {
                var children = LoadRemainingChildrenAsync(item).GetAwaiter().GetResult();
                item.SetChildrenData(children, children.Count);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "{Tag}: Failed to load all children of [{Id}]", Tag, item.Id);
                _diagnosticsSink?.OnEvent(new AxlisDiagnosticEvent
                {
                    Message = $"Failed to load all children of [{item.Path}]: {ex.Message}",
                    Severity = DiagnosticSeverity.Error,
                    CallerMember = nameof(TryLoadRemainingChildren),
                    Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                });
                return false;
            }
        }
    }

    private async Task<List<IItem>> LoadRemainingChildrenAsync(Item item)
    {
        if (_sitecoreService is not ISitecoreChildrenService childrenService)
        {
            throw new NotSupportedException(
                $"{_sitecoreService.GetType().Name} does not implement {nameof(ISitecoreChildrenService)}.");
        }

        // Without a cursor there is no place to go on from, so the children are loaded from the start.
        var cursor = item.ChildrenData?.EndCursor;
        var children = new List<IItem>();
        if (cursor != null && item.Children != null)
        {
            children.AddRange(item.Children);
        }

        ItemChildrenPage page;
        do
        {
            page = await childrenService.GetChildrenPageAsync(item.Id, cursor).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The item no longer exists.");

            if (page.HasNext && (string.IsNullOrEmpty(page.EndCursor) || page.EndCursor == cursor))
            {
                throw new InvalidOperationException("The response has more children but no cursor to load them.");
            }

            foreach (var child in page.Items)
            {
                (child as Item)?.SetParent(item);
                children.Add(child);
            }

            cursor = page.EndCursor;
        }
        while (page.HasNext);

        return children;
    }
}
