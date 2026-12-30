# Module Spec — Axes Lazy Loading (`AxesAdapter`, `ExtendedItem`, `IItemLazyLoader`)

**Files:** `src/Axlis.ORM.Core/AxesAdapter.cs`, `src/Axlis.ORM.Core/Domain/ItemGraph.cs`, `src/Axlis.ORM.Core/Model/ExtendedItem.cs`, `src/Axlis.ORM.Core/Model/IItemLazyLoader.cs`
**Implementation of the loader contract:** `src/Axlis.ORM/LazyLoader/RequestItemLoader.cs`, attached by `ItemFetcher.cs` in the same folder; `SitecoreItemLazyLoader.cs` is the fallback (in a different project — see that project's `CLAUDE.md`)
**Status:** Fragile zone — referenced from root [`CLAUDE.md`](../../CLAUDE.md) §4 and this project's `CLAUDE.md`.

## Purpose

Gives `ExtendedItem`-derived template POCOs Synthesis-style tree traversal (`.Axes.Parent`, `.Axes.Children`, `.Axes.Siblings`, `.Axes.GetChildren<T>()`, `.Axes.GetDescendants<T>()`) that transparently re-fetches missing parent/children data on demand, rather than requiring the whole tree to be loaded up front.

## How It Actually Works

1. **Every item that `Axlis.ORM` fetches has its own loader** (`Item.Loader`). `ItemFetcher` attaches it with `ItemGraph.AttachLoader` to everything that came with the item: parents, children and the targets of reference fields. The loader (`RequestItemLoader`) keeps the source and the language, site and database of the request, so late parts come from the same place and in the same language. It does not keep the version, because version numbers belong to one item.
2. **`ExtendedItem` has a static loader as a fallback** for items without their own, such as items built by hand. `ExtendedItem.Initialize(loader)` sets it, called from `UseAxlis(IServiceProvider)`. `ExtendedItem.RawInnerItem` also uses it when the model has no inner item yet. `Initialize` and `Reset` are obsolete and will be removed in 1.0.
3. `AxesAdapter` (constructed fresh per `.Axes` access, with the loader of the item or else the static one) checks `_item.IsFullyLoaded` / `_item.AreChildrenLoaded` and calls `_loader.LoadItem(_item.Id)` via `TryUpdateAxes()` when data is missing or partially loaded.
4. When an item has more children than its first page (`ItemChildrenData.IsPartial`), `AxesAdapter.Children` calls `IItemChildrenLoader.TryLoadRemainingChildren`. It is an optional interface of the loader. It goes on from the cursor of the last loaded child, and does not load the item again.
5. **An item with an `IItemReader` never uses a loader.** The reader returns the parent and children itself, so `IsFullyLoaded` and `AreChildrenLoaded` are always `true`, and `ItemGraph.AttachLoader` skips the item.
6. **`TemplateFilter<T>` decides which items are of the template of `T`.** It compares the IDs first. Only for the items that this does not settle, it calls `IBaseTemplateLoader.TryLoadBaseTemplates` once, for all children of a parent. It is an optional interface of the loader. The result is kept in `ItemTemplate.BaseTemplateIds`, and by `RequestItemLoader` in the cache. An item with a reader reads its base templates itself.
7. `IItemLazyLoader.LoadItem(string idOrPath)` is **synchronous**. The production implementation (`RequestItemLoader`, in `Axlis.ORM`) runs an async cache/service call via `.GetAwaiter().GetResult()`.

## Invariants and Hazards (know these before touching this code)

1. **Attach the loader before an item is stored or returned.** Another thread can read an item as soon as it is in the cache. An item that is attached afterwards can be seen without a loader, and then uses the fallback, which can have another source or language. This also holds for children of later pages: they get the loader before they are added to their parent. An item keeps its first loader.
2. **`TryUpdateAxes()` has a bare `catch { }` that swallows every exception.** This is deliberate ("lazy-fetch is best-effort; caller receives null/empty" per the inline comment) but it means: a transient network failure, a malformed response, or a genuine bug in the loader all produce the exact same observable behavior — the axes property silently returns `null`/empty, with **no log entry at this layer**. If you're debugging "why is `.Axes.Children` empty," this catch block is the first place to instrument, not assume it's a data problem.
3. **Sync-over-async in `RequestItemLoader`.** `.GetAwaiter().GetResult()` over an async call is safe under ASP.NET Core (no ambient `SynchronizationContext`) but is a classic deadlock risk in any host that does have one (WPF, a classic ASP.NET Framework request context, some test runners). The XML doc on `SitecoreItemLazyLoader` calls this out — do not remove that caveat, and do not assume "it works in our tests" means it's safe in every consumer's host.
4. **`IsFullyLoaded` / `AreChildrenLoaded` / partial-children detection drive whether a re-fetch happens.** `AxesAdapter.TryUpdateAxes()` treats a children collection as "partial" if `TotalCount.HasValue` and the loaded count is less than the total — and only then does it consider a fetched replacement. Changing what counts as "fully loaded" changes how aggressively this re-fetches (and therefore how many extra calls hit the cache/service layer).
5. **`ClosestParent<T>`, `GetChildren<T>`, `GetDescendants<T>`** use `TryCast<T>` which, for non-`ExtendedItem` types, does `Activator.CreateInstance(typeof(T))` + `SetInnerItem` — meaning **every template POCO used with these generic methods must have a public parameterless constructor**, same constraint as `SitecoreFacade.MapToTyped<T>`. This is an implicit contract worth stating explicitly to anyone adding a new generic traversal method.
6. **Children are replaced all at once.** `Item` holds them in one `ItemChildrenData` object that never changes. The loader collects every page first and then sets the complete list, under a lock per item. Never add to a list that is already in an item: the item can be in the cache, where other threads read it.
7. **The loader object is shared by all items of one request.** It must not hold anything that changes.
8. **An incomplete list is not returned after a failure.** `AxesAdapter.Children` returns `null`, the typed methods return nothing, and the loader reports the error to the log and to `IAxlisDiagnosticsSink`.
9. **"Not known" is not "no".** Without an `IBaseTemplateLoader`, or with a source that has no `IBaseTemplateSource`, items of other templates still count as `T`. Leaving them out without a word would break projects with their own service.

## When Modifying

1. Do not give the static loader new work. It is shared by the whole process, so a second source or container replaces it for every item without its own loader. It stays only until 1.0, for code that builds items itself.
2. Do not remove or narrow the `catch { }` in `TryUpdateAxes()` without deciding what should happen on failure instead (e.g. surface via `IAxlisDiagnosticsSink`?) — changing this silently changes behavior for every consumer relying on "axes traversal never throws."
3. Any change to `IsFullyLoaded`/partial-load detection needs a test in `tests/Axlis.ORM.Core.Tests/Model/ExtendedItemTests.cs` covering: fully loaded (no re-fetch), not loaded (re-fetch happens), and partially loaded (re-fetch happens and merges).
4. If you add a new lazy-loaded axis or generic traversal method, verify the parameterless-constructor assumption in `TryCast<T>` still holds, or extend it deliberately.

## Verification Checklist for Any Change Here

- [ ] `ExtendedItemTests.cs` covers the changed behavior (loaded / not loaded / partially loaded).
- [ ] `ItemLoaderTests.cs` in both test projects still pass: two sources in one process, the language of late parents and children, cycles and large graphs.
- [ ] A test that uses the shared loader calls `ExtendedItem.Reset()`. Prefer items with their own loader.
- [ ] If touching `TryUpdateAxes`'s exception handling: the new behavior is documented here and in this project's `CLAUDE.md`, not just in a code comment.
- [ ] No new sync-over-async pattern introduced outside the one documented instance (`RequestItemLoader`).
