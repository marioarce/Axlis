# Axes Guide

`IAxes` (exposed as `ExtendedItem.Axes`) gives you Synthesis-style tree traversal — the same API Sitecore developers are familiar with — over Headless GraphQL items.

---

## Available members

| Member | Returns | Description |
|---|---|---|
| `Parent` | `IItem?` | The immediate parent item. |
| `Children` | `IEnumerable<IItem>` | Direct children of this item. |
| `Siblings` | `IEnumerable<IItem>` | Items sharing the same parent (excludes self). |
| `GetChildren(predicate?)` | `IEnumerable<IItem>` | Direct children, optionally filtered by a predicate. |
| `GetDescendants(predicate?)` | `IEnumerable<IItem>` | All descendants depth-first, optionally filtered. |

---

## Usage

```csharp
var home = await _facade.GetItemByPathAsync<MyPage>("/sitecore/content/home");

// Parent
var parent = home?.Axes.Parent;

// All children
var children = home?.Axes.Children;

// Filtered children — only ArticlePage items
var articles = home?.Axes.GetChildren(i =>
    string.Equals(i.InnerItem?.Template?.Id, ArticlePage.TemplateId,
        StringComparison.OrdinalIgnoreCase));

// Siblings
var siblings = home?.Axes.Siblings;

// All descendants (caution: can be large)
var allDescendants = home?.Axes.GetDescendants();

// Descendants matching a predicate
var allArticles = home?.Axes.GetDescendants(i =>
    string.Equals(i.InnerItem?.Template?.Id, ArticlePage.TemplateId,
        StringComparison.OrdinalIgnoreCase));
```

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
