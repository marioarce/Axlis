using System.Collections.Concurrent;
using Axlis.ORM.GraphQL.Transport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PowerCSharp.Feature.Cache.Abstractions;

namespace Axlis.ORM.Caching;

/// <summary>
/// Stampede-safe in-memory cache for Sitecore items.
/// Wraps <see cref="ICacheService"/> and applies the TTL configured via <see cref="AxlisOptions"/>.
/// Items are stored as <see cref="IItem"/> and looked up by their ID or path key.
/// <para>
/// Cache misses for items that do not exist on the server are not cached
/// (a <c>null</c> result from the factory is returned without storage)
/// so that a later re-publish can be picked up on the next request.
/// </para>
/// <para>
/// Callers that ask for the same item at the same time share one fetch, with any cache provider.
/// </para>
/// </summary>
public sealed class SitecoreItemCacheManager
{
    private const string Tag = "axlis.cache";

    private readonly ICacheService _cacheService;
    private readonly TimeSpan? _ttl;
    private readonly string _language = AxlisGraphQLOptions.DefaultLanguage;
    private readonly ILogger<SitecoreItemCacheManager>? _logger;

    // The fetches that callers can join. Every invalidation replaces the dictionary.
    private volatile ConcurrentDictionary<ItemCacheKey, Task<IItem?>> _runningFetches = new();

    /// <summary>
    /// Initializes a new instance of <see cref="SitecoreItemCacheManager"/>.
    /// </summary>
    /// <param name="cacheService">The underlying in-memory cache service.</param>
    /// <param name="options">Axlis options providing the item cache TTL.</param>
    /// <param name="logger">Optional logger.</param>
    public SitecoreItemCacheManager(
        ICacheService cacheService,
        IOptions<AxlisOptions> options,
        ILogger<SitecoreItemCacheManager>? logger = null)
    {
        _cacheService = cacheService;
        _ttl = options.Value.CacheTtl;
        _logger = logger;
    }

    /// <summary>
    /// Initializes a new instance of <see cref="SitecoreItemCacheManager"/> for items in the language of
    /// <paramref name="graphQLOptions"/>.
    /// </summary>
    /// <param name="cacheService">The underlying in-memory cache service.</param>
    /// <param name="options">Axlis options providing the item cache TTL.</param>
    /// <param name="graphQLOptions">GraphQL options providing the language that items are fetched in.</param>
    /// <param name="logger">Optional logger.</param>
    public SitecoreItemCacheManager(
        ICacheService cacheService,
        IOptions<AxlisOptions> options,
        IOptions<AxlisGraphQLOptions> graphQLOptions,
        ILogger<SitecoreItemCacheManager>? logger = null)
        : this(cacheService, options, logger)
    {
        _language = graphQLOptions.Value.Language;
    }

    /// <summary>Creates the key of an item in the configured language.</summary>
    /// <param name="idOrPath">The item ID (any GUID format) or Sitecore path.</param>
    /// <param name="shape">How much of the item is stored.</param>
    internal ItemCacheKey CreateKey(string idOrPath, ItemShape shape)
        => ItemCacheKey.Create(idOrPath, _language, shape);

    /// <summary>
    /// Returns the cached <see cref="IItem"/> for <paramref name="key"/>, or invokes
    /// <paramref name="factory"/> to fetch and store it.
    /// A <c>null</c> result from the factory is returned without being stored in cache.
    /// <para>
    /// The factory must return the full item, with its parent and children. Flat and full items
    /// are stored in separate entries.
    /// </para>
    /// <para>
    /// Callers with the same key share one run of the factory, so the factory must not use the
    /// cancellation token of a single caller. <paramref name="ct"/> only ends the wait of this caller.
    /// </para>
    /// </summary>
    /// <param name="key">The item ID (any GUID format) or Sitecore path.</param>
    /// <param name="factory">Async delegate that fetches the item from the data source.</param>
    /// <param name="ct">Cancellation token.</param>
    public Task<IItem?> GetOrCreateAsync(
        string key,
        Func<Task<IItem?>> factory,
        CancellationToken ct = default)
        => GetOrCreateAsync(CreateKey(key, ItemShape.Full), factory, ct);

    /// <summary>
    /// Returns the cached item for <paramref name="key"/>, or invokes <paramref name="factory"/> to
    /// fetch and store it. A flat request also accepts a full entry. A full request never accepts a
    /// flat one, because its parent and children are missing.
    /// </summary>
    /// <param name="key">The key of the requested item.</param>
    /// <param name="factory">Async delegate that fetches the item in the shape given by the key.</param>
    /// <param name="ct">Cancellation token.</param>
    internal async Task<IItem?> GetOrCreateAsync(
        ItemCacheKey key,
        Func<Task<IItem?>> factory,
        CancellationToken ct = default)
    {
        var cached = await FindAsync(key, ct).ConfigureAwait(false);
        if (cached != null)
        {
            _logger?.LogDebug("{Tag}: Cache hit [{Key}]", Tag, key);
            return cached;
        }

        ct.ThrowIfCancellationRequested();

        var fetches = _runningFetches;
        var source = new TaskCompletionSource<IItem?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fetch = fetches.GetOrAdd(key, source.Task);
        if (fetch == source.Task)
        {
            // Not awaited: it reports through the source, and must go on when this caller cancels.
            _ = RunFetchAsync(key, factory, fetches, source);
        }

        return await fetch.WaitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Stores an item that was already fetched, unless its key is already in the cache.</summary>
    /// <param name="key">The key the item was requested with.</param>
    /// <param name="item">The item to store.</param>
    /// <param name="ct">Cancellation token.</param>
    internal async Task AddAsync(ItemCacheKey key, IItem item, CancellationToken ct = default)
    {
        if (await FindAsync(key, ct).ConfigureAwait(false) == null)
        {
            await StoreAsync(key, item, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Removes a cached item, flat and full. When the item is in the cache, its entries by ID and by
    /// path are removed together, whichever of the two is given.
    /// </summary>
    /// <param name="key">The item ID (any GUID format) or Sitecore path to evict.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task InvalidateAsync(string key, CancellationToken ct = default)
    {
        // A fetch that is already running may return the old content. Later callers must not join it.
        _runningFetches = new ConcurrentDictionary<ItemCacheKey, Task<IItem?>>();

        var flatKey = CreateKey(key, ItemShape.Flat);
        var fullKey = flatKey with { Shape = ItemShape.Full };

        // Both entries are read before anything is removed, because either one can hold an alias.
        var aliases = new HashSet<ItemCacheKey> { flatKey };
        foreach (var entryKey in new[] { flatKey, fullKey })
        {
            var item = await _cacheService.GetAsync<IItem>(entryKey.ToString(), ct).ConfigureAwait(false);
            if (item != null)
            {
                aliases.UnionWith(GetAliases(flatKey, item));
            }
        }

        foreach (var alias in aliases)
        {
            await _cacheService.RemoveAsync(alias.ToString(), ct).ConfigureAwait(false);
            await _cacheService
                .RemoveAsync((alias with { Shape = ItemShape.Full }).ToString(), ct)
                .ConfigureAwait(false);
        }

        _logger?.LogDebug("{Tag}: Invalidated [{Key}]", Tag, key);
    }

    private async Task RunFetchAsync(
        ItemCacheKey key,
        Func<Task<IItem?>> factory,
        ConcurrentDictionary<ItemCacheKey, Task<IItem?>> fetches,
        TaskCompletionSource<IItem?> source)
    {
        try
        {
            var item = await FetchAsync(key, factory, fetches).ConfigureAwait(false);
            fetches.TryRemove(key, out _);
            source.SetResult(item);
        }
        catch (Exception ex)
        {
            // Not swallowed: every waiting caller gets the exception.
            fetches.TryRemove(key, out _);
            source.SetException(ex);

            // Marks the exception as observed, in case every caller has cancelled.
            _ = source.Task.Exception;
        }
    }

    private async Task<IItem?> FetchAsync(
        ItemCacheKey key,
        Func<Task<IItem?>> factory,
        ConcurrentDictionary<ItemCacheKey, Task<IItem?>> fetches)
    {
        // Another fetch may have ended after this caller looked in the cache.
        var cached = await FindAsync(key, CancellationToken.None).ConfigureAwait(false);
        if (cached != null)
        {
            return cached;
        }

        _logger?.LogDebug("{Tag}: Cache miss [{Key}] — fetching from source", Tag, key);
        var item = await factory().ConfigureAwait(false);

        if (item == null)
        {
            _logger?.LogDebug("{Tag}: Item [{Key}] not found — skipping cache write", Tag, key);
        }
        else if (fetches != _runningFetches)
        {
            _logger?.LogDebug("{Tag}: Cache invalidated while fetching [{Key}] — skipping cache write", Tag, key);
        }
        else
        {
            await StoreAsync(key, item, CancellationToken.None).ConfigureAwait(false);
        }

        return item;
    }

    private async Task StoreAsync(ItemCacheKey key, IItem item, CancellationToken ct)
    {
        // Store under the requested key, and under the item's own ID and path.
        foreach (var alias in GetAliases(key, item))
        {
            await _cacheService.SetAsync<IItem>(alias.ToString(), item, _ttl, ct).ConfigureAwait(false);
        }
    }

    private async Task<IItem?> FindAsync(ItemCacheKey key, CancellationToken ct)
    {
        var item = await _cacheService.GetAsync<IItem>(key.ToString(), ct).ConfigureAwait(false);

        if (item == null && key.Shape == ItemShape.Flat)
        {
            var fullKey = key with { Shape = ItemShape.Full };
            item = await _cacheService.GetAsync<IItem>(fullKey.ToString(), ct).ConfigureAwait(false);
        }

        return item;
    }

    private static HashSet<ItemCacheKey> GetAliases(ItemCacheKey key, IItem item)
    {
        var aliases = new HashSet<ItemCacheKey> { key };

        if (!string.IsNullOrEmpty(item.Id))
        {
            aliases.Add(key.ForAlias(item.Id));
        }

        if (!string.IsNullOrEmpty(item.Path))
        {
            aliases.Add(key.ForAlias(item.Path));
        }

        return aliases;
    }
}
