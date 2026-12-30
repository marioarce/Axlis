# Axes Guide

`IAxes` (exposed as `ExtendedItem.Axes`) gives you Synthesis-style tree traversal — the same API Sitecore developers are familiar with — over Headless GraphQL items.

---

## Available members

| Member | Returns | Description |
|---|---|---|
| `Parent` | `IExtendedItem?` | The immediate parent item. |
| `Children` | `IReadOnlyList<IExtendedItem>?` | Direct children of this item. |
| `Siblings` | `IReadOnlyList<IExtendedItem>?` | The other children of the parent, without the item itself. |
| `GetChildren<T>(predicate?)` | `IReadOnlyList<T>` | Direct children of the template of `T`, optionally filtered by a predicate. |
| `GetDescendants<T>(predicate?)` | `IReadOnlyList<T>` | All descendants of the template of `T`, depth-first, optionally filtered. |
| `ClosestParent<T>()` | `T?` | The closest parent of the template of `T`. Never the item itself. |

---

## Usage

```csharp
var home = await _facade.GetItemByPathAsync<MyPage>("/sitecore/content/home");

// Parent
var parent = home?.Axes.Parent;

// All children
var children = home?.Axes.Children;

// Only ArticlePage items
var articles = home?.Axes.GetChildren<ArticlePage>();

// Only ArticlePage items with a title
var withTitle = home?.Axes.GetChildren<ArticlePage>(article => !article.Title.IsEmpty);

// Siblings
var siblings = home?.Axes.Siblings;

// All descendants (caution: can be large)
var allDescendants = home?.Axes.GetDescendants<ExtendedItem>();

// The section that the page is in
var section = home?.Axes.ClosestParent<Section>();
```

---

## Which items count as `T`

An item counts as `T` if its template is the one in `[SitecoreTemplate]` of `T`, or if its template inherits from it, directly or not.

| `T` | Result |
|---|---|
| A class with `[SitecoreTemplate("{...}")]` | Only items of that template or of one that inherits from it |
| `ExtendedItem` | Every item |
| A class without the attribute, or with a name in it instead of an ID | Every item. There is nothing to compare with. A class does not get the attribute from its base class. |

`IsOfTemplate<T>()` in `Axlis.ORM.Core` uses the same rule for one item:

```csharp
var pagesAndBanners = home?.Axes.Children?
    .Where(item => item.IsOfTemplate<ArticlePage>() || item.IsOfTemplate<Banner>());
```

`AsItem<T>`, `As<T>` and the methods of `ISitecoreFacade` do not check the template, because there your code names one item and its class.

**Requests:** Most items are settled by comparing the ID. Only for the others, GraphQL is asked for the base templates, with one small request for up to 10 templates. The answer is kept in the cache, for each site, as long as an item. Clearing an item does not clear it, so a change to the base templates of a template shows after that time. With the Sitecore API there is no request.

**Limit:** GraphQL is asked for 6 levels of base templates. The log has a warning when a template may have more.

**Failures:** If the base templates cannot be loaded, `GetChildren<T>` and `GetDescendants<T>` return an empty list, and `ClosestParent<T>` returns `null`. An incomplete list would look complete. The error goes to the log and to `IAxlisDiagnosticsSink`. The next use tries again.

**Your own service:** If your `ISitecoreService` replaces the one of Axlis, items of other templates still count as `T`, with one warning in the log. To change that, implement `IItemSource` and `IBaseTemplateSource`.

---

## How lazy-loading works

`GetItemByPathAsync` fetches an item with its surroundings in one request: the parent, the grandparent, the first 50 children, and the first 10 children of each child. When `Axes.Parent` or `Axes.Children` find their data in the item, there is no extra round-trip.

These numbers keep the tree of a request well below the Experience Edge limit of 1,000 entities. The targets of reference fields count as well. Their number depends on your content, and the API has no paging for them. `GetItemsByPathsAsync` loads fewer children with each item, because the limit applies to the whole batch: 12 for a batch of 10 items, and the first 4 children of each child.

**More children:** `Axes.Children` always returns all children. When an item has more than were loaded with it, the rest are loaded page by page on the first use, and are kept with the item. `IItem.Children` has only the children that were loaded so far. Compare `AreChildrenLoaded`.

**Failures:** If a page of children cannot be loaded, `Axes.Children` returns `null`, not an incomplete list. The error goes to the log and to `IAxlisDiagnosticsSink`. The next use tries again.

If an `Axes` member requests data that was **not** fetched (e.g. `Parent.Parent.Parent`, the siblings of an item, or a third level of descendants), the loader of the item fetches the missing item from the same source and in the same language, routing through `SitecoreItemCacheManager` to avoid redundant network calls.

```
item.Axes.Parent          → data already in item (no fetch)
item.Axes.Parent.Axes.Parent → lazy-fetch Parent.Parent via the item's loader
```

Lazy fetches are **synchronous** (the property getter cannot be async). In ASP.NET Core this is safe because there is no ambient synchronization context. In non-ASP environments (e.g. console, WPF), avoid deep tree traversal in hot paths — prefer pre-fetching via `GetItemsByPathsAsync` instead.

---

## Flat fetch (`GetItemFlatAsync`)

When you only need field values and never touch `Axes`, use `GetItemFlatAsync`. It runs a lighter GraphQL query with no parent/children data:

```csharp
// Cheaper — no parent/children in the response
var entry = await _facade.GetItemFlatAsync<DictionaryEntry>(
    "/sitecore/content/dictionary/my-key");

Console.WriteLine(entry?.Phrase.RawValue);
// entry?.Axes.Parent would trigger a lazy-fetch here
```

---

## Batch pre-fetch pattern

For pages that need many items (e.g. a navigation menu), prefer `GetItemsByPathsAsync` over individual fetches + Axes traversal. It issues one batched GraphQL request with aliased sub-queries:

```csharp
var paths = new[]
{
    "/sitecore/content/home",
    "/sitecore/content/about",
    "/sitecore/content/contact"
};

var items = await _facade.GetItemsByPathsAsync<MyPage>(paths);

foreach (var page in items.Where(p => p != null))
    Console.WriteLine(page!.Title.RawValue);
```
