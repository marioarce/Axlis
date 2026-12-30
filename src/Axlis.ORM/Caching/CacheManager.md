# Module Spec — `SitecoreItemCacheManager`

**File:** `src/Axlis.ORM/Caching/SitecoreItemCacheManager.cs`
**Keys:** `src/Axlis.ORM/Caching/ItemCacheKey.cs`
**Consumed by:** `ItemFetcher` (`src/Axlis.ORM/LazyLoader/ItemFetcher.cs`), which `SitecoreFacade` and the item loaders fetch through
**Wraps:** `ICacheService` from `PowerCSharp.Feature.Cache.Abstractions` (external dependency, treated as a black box — see this project's `CLAUDE.md`)
**Status:** Fragile zone — referenced from root [`CLAUDE.md`](../../../CLAUDE.md) §4 and this project's `CLAUDE.md`.

## Purpose

Stampede-safe(*) in-memory cache for `IItem` results, sitting between `SitecoreFacade`/the item loaders and the item source (`IItemSource`). Reduces redundant round-trips for repeated lookups of the same item by ID or path.

*(*) This class shares running fetches itself, so the protection does not depend on the `ICacheService` provider. See invariant 7.*

## Invariants (do not break these silently)

1. **Dual/triple indexing.** On a cache miss + successful fetch, the item is stored under: (a) the requested key, (b) the key with the item's own `Id`, (c) the key with the item's own `Path`. Equal keys are written once. (b) and (c) come from `ItemCacheKey.ForAlias`, which keeps every other part, so a full item is never stored as flat. This is what lets a lookup by ID resolve from cache after a prior lookup by path, and vice versa. If you change the key-write logic, all three writes must stay in sync, or this cross-resolution silently stops working.
2. **Null results are never cached.** If `factory()` returns `null` (item not found upstream), nothing is written to any cache key — the docstring is explicit about why: "so a later re-publish can be picked up on the next request." Do not add null-caching as a "performance optimization" — it directly breaks Sitecore publish-then-refetch semantics that consumers rely on.
3. **`ItemCacheKey` is the only place where keys are built.** It normalizes IDs (any GUID format), paths (letter case, trailing slash) and the letter case of the source, database, site and language, so the result does not depend on whether the injected `ICacheService` compares keys case-sensitively. Every part is preceded by its length in the key text, so a path or site name can never produce the key of another entry. Anything new that makes two results different, such as another language, must become a part of this type. Create keys with `SitecoreItemCacheManager.CreateKey`, from a request that `IItemSource.Resolve` has filled in. The manager gets its source from `UseSource`, on first use, because a custom `ISitecoreService` may itself need the cache manager. Without a source it uses the name `graphql` and the configured language.
4. **A flat request accepts a full entry, never the reverse.** A flat item has no parent or children. The item loaders always ask for the full shape. The public `GetOrCreateAsync(string, ...)` also uses the full shape, so its factory must return a full item.
5. **TTL is a single value for all items** (`AxlisOptions.CacheTtl`, default 60 minutes, `null` = no expiry) — there is no per-item or per-type TTL override today. If you need one, this class's signature (`GetOrCreateAsync(key, factory, ct)`) has no room for it; that's a deliberate simplicity trade-off, not an oversight — treat adding per-item TTL as an API-widening change requiring a new overload, not a silent change to existing behavior.
6. **`InvalidateAsync` evicts both shapes, and both aliases when it can find them.** It reads the flat and full entries for the given ID or path to learn the item's other alias. If those entries were already evicted, the other alias is unknown and stays. That is why the `PublishWebhookController` example in `docs/orm/Caching.md` invalidates by ID and by path. `InvalidateAsync(ItemRequest)` covers the language, site, database and version of the request. `InvalidateAsync(string)` covers the current ones of the source. There is no list of the languages in the cache, so neither can remove all of them.
7. **One running fetch per key.** `_runningFetches` holds the fetches that callers can join.
   - The fetch never uses the token of a single caller. Each caller waits with its own token.
   - An entry is removed when its fetch ends, also on failure, so a failure is never reused.
   - `InvalidateAsync` replaces the whole dictionary. A fetch that started before it may return old content, so later callers do not join it and its result is not cached. All running fetches are affected, because the aliases of an item are unknown until it arrives.
   - The dictionary is also the state that writes are checked against. Batches do not share fetches, so they take it with `GetState()` before the fetch and pass it to `AddAsync`. `StoreAsync` checks it before and after the writes, and removes what it wrote when an invalidation came in between.
8. **Base templates have entries of their own.** `ItemCacheKey.ForBaseTemplates` builds the key from the source, database, site and template ID. They have the TTL of items, and `InvalidateAsync` does not remove them.

## When Modifying

1. Any change to the dual-indexing write logic requires updated tests in `tests/Axlis.ORM.Tests/SitecoreItemCacheManagerTests.cs` covering: write-then-read-by-ID, write-then-read-by-path, and the null-miss non-caching behavior.
2. Do not add caching of `null`/not-found results without an explicit, separate opt-in mechanism and a call-out in `CHANGELOG.md` — this is a behavioral change every consumer depends on implicitly.
3. If you touch `RequestItemLoader` or `ItemFetcher` (which route lazy `Axes` fetches through this same cache manager), re-read [`../../Axlis.ORM.Core/AxesLazyLoading.md`](../../Axlis.ORM.Core/AxesLazyLoading.md) — the sync-over-async wrapper there depends on this class's async methods completing promptly (a cache implementation that blocks or is slow directly affects that hazard).
4. Keep `docs/orm/Caching.md` in sync if you change the public shape of `GetOrCreateAsync`/`InvalidateAsync` — this doc previously drifted to stale `AddAxlis()`/`AddAxlisGraphQL()` naming after a rename (since fixed); don't let it happen again (see this project's `CLAUDE.md` "Naming Note").

## Verification Checklist for Any Change Here

- [ ] `SitecoreItemCacheManagerTests.cs` covers dual-indexing for both read directions.
- [ ] Null-miss non-caching behavior explicitly tested and still passing.
- [ ] If TTL/key semantics changed: `docs/orm/Caching.md` config table updated to match.
- [ ] If `InvalidateAsync` semantics changed: confirmed against the multi-key invalidation example in `docs/orm/Caching.md`.
