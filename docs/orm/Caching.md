# Caching

Axlis caching is powered by `ICacheService` from `PowerCSharp.Feature.Cache.Abstractions`. The default registration (`AddAxlisORM()`) installs a `NoOpCacheService` so the library works out-of-the-box without any cache dependency. For production use, swap in a real provider.

---

## How it works

`SitecoreItemCacheManager` sits between `SitecoreFacade` and the item source (`IItemSource`, for example `SitecoreService` in `Axlis.ORM.GraphQL`):

```
SitecoreFacade.GetItemByPathAsync<T>(path)
    │
    ▼
SitecoreItemCacheManager.GetOrCreateAsync(key, factory)
    │
    ├── ICacheService.GetAsync(key)  →  hit: return cached IItem
    │
    └── miss: factory() → IItemSource → GraphQL → Item
                │
                ▼
         ICacheService.SetAsync(key, item, ttl)
         ICacheService.SetAsync(key by item.Id, item, ttl)    ← dual-index
         ICacheService.SetAsync(key by item.Path, item, ttl)  ← dual-index
```

**Dual-indexing:** Each item is stored under up to three keys — the original lookup key, the item ID, and the item path. This means a subsequent lookup by either ID or path resolves from cache without a second fetch.

**Flat and full items:** `GetItemFlat*` returns an item without its parent and children, so flat and full items are stored in separate entries. A flat request also accepts a full entry. A full request never accepts a flat one.

**Keys:** A key contains the source, database, site, language, version and shape of the item, and its ID or path. IDs match in any GUID format. Everything else matches in any letter case, and paths with or without a trailing slash. The key text is an internal detail, so do not build it or remove it through `ICacheService` yourself.

**Language:** Items are fetched and cached in the language of the `ItemRequest`, or of `AxlisGraphQLOptions.Language` (`en` by default) when the request has none. Each language has its own entries. `InvalidateAsync` removes the entries of one language: the default one for a text, and the one of the request for an `ItemRequest`. If several applications with different languages share one cache, each of them must invalidate its own entries.

**Batches:** A call for several items always goes to the source. The items it returns are stored, so later calls for one of them come from the cache.

**One fetch at a time:** Callers that ask for the same item at the same time share one fetch, with any cache provider. Each caller can stop waiting with its own `CancellationToken`, and the fetch goes on for the others. The HTTP call then keeps running until it ends or reaches `AxlisGraphQLOptions.TimeoutSeconds` (60 by default), which fails the fetch. A failure reaches every waiting caller and is not cached, so the next call tries again. A request by ID and a request by path for the same item are two fetches.

**Null-safety:** If the factory returns `null` (item not found on the server), nothing is written to cache. The next request will re-attempt the fetch — which is the correct behavior after a Sitecore publish.

---

## Configuration

```json
{
  "Axlis": {
    "CacheTtl": "01:00:00",
    "EnableDiagnostics": true
  }
}
```

| Option | Type | Default | Description |
|---|---|---|---|
| `CacheTtl` | `TimeSpan?` | `00:60:00` | Item TTL. `null` = eviction-only (no expiry). |
| `EnableDiagnostics` | `bool` | `true` | Populate `AxlisDiagnostics` on `WithResult` calls. |

Or configure in code:

```csharp
builder.Services.AddAxlisORM(o =>
{
    o.CacheTtl          = TimeSpan.FromMinutes(30);
    o.EnableDiagnostics = false; // disable for high-throughput paths
});
```

---

## Providers

### NoOp (default)

Registered automatically by `AddAxlisORM()` if no `ICacheService` is already registered. Does not cache anything — every request hits the GraphQL endpoint. Suitable for development or testing.

### BitFaster (recommended for production)

Stampede-safe in-memory LRU cache backed by [BitFaster.Caching](https://github.com/bitfaster/BitFaster.Caching).

```bash
dotnet add package PowerCSharp.Feature.Cache.BitFaster
```

```csharp
using PowerCSharp.Feature.Cache.BitFaster;

builder.Services
    .AddCacheBitFaster(builder.Configuration)   // registers ICacheService
    .AddAxlisORM()
    .AddAxlisORMGraphQL(...);
```

### Custom provider

Implement `ICacheService` from `PowerCSharp.Feature.Cache.Abstractions` and register it:

```csharp
builder.Services
    .AddSingleton<ICacheService, MyCustomCacheService>()
    .AddAxlisORM()
    .AddAxlisORMGraphQL(...);
```

The order does not matter. `AddAxlisORM()` adds the built-in `NoOpCacheService` only when no `ICacheService` is registered yet, and a provider registered after `AddAxlisORM()` replaces that fallback.

---

## Cache invalidation

Call `SitecoreItemCacheManager.InvalidateAsync(key)` with the item ID or path to evict a single item. It removes the flat and the full entry. If the item is in the cache, its entries by ID and by path are removed together. If it may have been evicted under one of them, as after a publish or a move, invalidate both. Inject the manager directly:

```csharp
public class PublishWebhookController : ControllerBase
{
    private readonly SitecoreItemCacheManager _cacheManager;

    public PublishWebhookController(SitecoreItemCacheManager cacheManager)
        => _cacheManager = cacheManager;

    [HttpPost("publish-webhook")]
    public async Task<IActionResult> OnPublish([FromBody] PublishEvent evt)
    {
        await _cacheManager.InvalidateAsync(evt.ItemId);
        await _cacheManager.InvalidateAsync(evt.ItemPath);
        return Ok();
    }
}
```

With several sites, this removes the item for the current site only. A webhook often has no current site, so name each one. The empty name is the default endpoint:

```csharp
foreach (var site in new[] { "", "shop", "news" })
{
    await _cacheManager.InvalidateAsync(new ItemRequest(evt.ItemId) { Site = site });
    await _cacheManager.InvalidateAsync(new ItemRequest(evt.ItemPath) { Site = site });
}
```

If you fetch items in more than one language, remove each of them:

```csharp
foreach (var language in new[] { "en", "da-DK" })
{
    await _cacheManager.InvalidateAsync(new ItemRequest(evt.ItemId) { Language = language });
    await _cacheManager.InvalidateAsync(new ItemRequest(evt.ItemPath) { Language = language });
}
```

---

## Lazy-loader cache

The loader of an item (used by `Axes` traversal) also routes through `SitecoreItemCacheManager`. Lazy-fetched items are cached under the same TTL, so repeated `Axes.Parent` calls on different wrapper instances resolve from memory.
