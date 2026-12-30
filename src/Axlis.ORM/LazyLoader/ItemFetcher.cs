using Axlis.ORM.Caching;
using Axlis.ORM.Core;
using Axlis.ORM.Results;
using Axlis.ORM.Services;
using Microsoft.Extensions.Logging;

namespace Axlis.ORM.LazyLoader;

/// <summary>
/// Fetches items through the cache, for the facade and for the loaders. Every fetched item gets a
/// <see cref="RequestItemLoader"/> before it is stored or returned, because other threads can read an item as
/// soon as it is in the cache.
/// </summary>
internal sealed class ItemFetcher
{
    private readonly SitecoreItemCacheManager _cacheManager;

    public ItemFetcher(
        ISitecoreService sitecoreService,
        SitecoreItemCacheManager cacheManager,
        IAxlisDiagnosticsSink? diagnosticsSink,
        ILogger? logger)
    {
        Source = ServiceItemSource.From(sitecoreService);
        DiagnosticsSink = diagnosticsSink;
        Logger = logger;
        _cacheManager = cacheManager;
        _cacheManager.UseSource(() => Source);
    }

    /// <summary>Gets the source of the items.</summary>
    public IItemSource Source { get; }

    /// <summary>Gets the sink for errors of the loaders, or <c>null</c> if diagnostics are off.</summary>
    public IAxlisDiagnosticsSink? DiagnosticsSink { get; }

    /// <summary>Gets the logger of the loaders.</summary>
    public ILogger? Logger { get; }

    /// <summary>Gets an item from the cache, or fetches and stores it.</summary>
    /// <param name="resolved">The request, resolved by <see cref="Source"/>.</param>
    /// <param name="byId">Whether the caller asked for an ID, whatever it looks like.</param>
    /// <param name="ct">Ends the wait of this caller. Callers share fetches, so it never ends the fetch.</param>
    public async Task<IItem?> GetItemAsync(ItemRequest resolved, bool byId = false, CancellationToken ct = default)
    {
        var item = await _cacheManager.GetOrCreateAsync(
            _cacheManager.CreateKey(Source, resolved),
            async () =>
            {
                var fetched = byId && Source is ServiceItemSource service
                    ? await service.GetItemByIdAsync(resolved.IdOrPath, CancellationToken.None).ConfigureAwait(false)
                    : await Source.GetItemAsync(resolved, CancellationToken.None).ConfigureAwait(false);
                AttachLoader(fetched, resolved);
                return fetched;
            },
            ct).ConfigureAwait(false);

        // Only for an item that a project stored itself, with the public method of the cache manager.
        AttachLoader(item, resolved);
        return item;
    }

    /// <summary>Fetches several items and stores them in the cache.</summary>
    /// <param name="resolved">The requests, resolved by <see cref="Source"/>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>One result for each request, in the same order.</returns>
    public async Task<IReadOnlyList<IItem?>> GetItemsAsync(IReadOnlyList<ItemRequest> resolved, CancellationToken ct)
    {
        if (resolved.Count == 0)
        {
            return Array.Empty<IItem?>();
        }

        // Taken before the fetch, so that items invalidated during it are not stored.
        var cacheState = _cacheManager.GetState();
        var items = await Source.GetItemsAsync(resolved, ct).ConfigureAwait(false);

        for (var i = 0; i < resolved.Count; i++)
        {
            if (items[i] is { } item)
            {
                AttachLoader(item, resolved[i]);
                await _cacheManager.AddAsync(_cacheManager.CreateKey(Source, resolved[i]), item, cacheState, ct)
                    .ConfigureAwait(false);
            }
        }

        return items;
    }

    private void AttachLoader(IItem? item, ItemRequest resolved)
    {
        if (item is Item { Loader: null, HasReader: false } fetched)
        {
            ItemGraph.AttachLoader(fetched, new RequestItemLoader(this, resolved));
        }
    }
}
