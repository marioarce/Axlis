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
/// </summary>
public sealed class SitecoreItemCacheManager
{
    private const string Tag = "axlis.cache";

    private readonly ICacheService _cacheService;
    private readonly TimeSpan? _ttl;
    private readonly ILogger<SitecoreItemCacheManager>? _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SitecoreItemCacheManager"/>.
    /// </summary>
    /// <param name="cacheService">The underlying in-memory cache service (stampede-safe).</param>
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
    /// Returns the cached <see cref="IItem"/> for <paramref name="key"/>, or invokes
    /// <paramref name="factory"/> to fetch and store it.
    /// A <c>null</c> result from the factory is returned without being stored in cache.
    /// <para>
    /// The factory must return the full item, with its parent and children. Flat and full items
    /// are stored in separate entries.
    /// </para>
    /// </summary>
    /// <param name="key">The item ID (any GUID format) or Sitecore path.</param>
    /// <param name="factory">Async delegate that fetches the item from the data source.</param>
    /// <param name="ct">Cancellation token.</param>
    public Task<IItem?> GetOrCreateAsync(
        string key,
        Func<Task<IItem?>> factory,
        CancellationToken ct = default)
        => GetOrCreateAsync(ItemCacheKey.Create(key, ItemShape.Full), factory, ct);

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

        // Cache miss: invoke factory
        _logger?.LogDebug("{Tag}: Cache miss [{Key}] — fetching from source", Tag, key);
        var item = await factory().ConfigureAwait(false);

        if (item == null)
        {
            _logger?.LogDebug("{Tag}: Item [{Key}] not found — skipping cache write", Tag, key);
            return null;
        }

        // Store under the requested key, and under the item's own ID and path.
        foreach (var alias in GetAliases(key, item))
        {
            await _cacheService.SetAsync<IItem>(alias.ToString(), item, _ttl, ct).ConfigureAwait(false);
        }

        return item;
    }

    /// <summary>
    /// Removes a cached item, flat and full. When the item is in the cache, its entries by ID and by
    /// path are removed together, whichever of the two is given.
    /// </summary>
    /// <param name="key">The item ID (any GUID format) or Sitecore path to evict.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task InvalidateAsync(string key, CancellationToken ct = default)
    {
        var flatKey = ItemCacheKey.Create(key, ItemShape.Flat);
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
