# Module Spec — `ItemConverter`

**File:** `src/Axlis.ORM.Core/ItemConverter.cs`
**Consumed by:** `Axlis.ORM.GraphQL.SitecoreService` (every single fetch method routes through this)
**Status:** Fragile zone — referenced from root [`CLAUDE.md`](../../CLAUDE.md) §4 and this project's `CLAUDE.md`.

## Purpose

`ItemConverter` is the sole boundary between raw GraphQL JSON (`GraphQLItemData`) and the typed domain graph (`Item`). It is a `static class` — a pure, side-effect-free function library. No I/O, no caching, no logging.

## Invariants (do not break these silently)

1. **Null-in, null-out.** `ToItem(null)` returns `null`. Every recursive call site checks for null before recursing.
2. **Cycle guard via `activeItems`.** A `HashSet<GraphQLItemData>` of the data objects being converted on the current branch, from the top-level item down to this one. `GraphQLItemData` does not override equality, so the set compares **instances, not item IDs**. If an object is already in the set, it contains itself, and that branch returns `null`. A response can repeat an item: two fields with the same target, or the parent of each child. Those are separate objects with the same ID, they are not cycles, and **every occurrence is converted**. Deserialized JSON is always a finite tree, so the guard only matters for data objects that are linked in code.
3. **Depth semantics differ for parent vs. children.** Walking to `Parent` does **not** increment `currentDepth`; walking to `Children` **does** (`currentDepth + 1`). This is deliberate: ancestor chains are typically bounded (root path length) while descendant trees can be arbitrarily wide/deep. `currentDepth` itself is tracked but not currently used to cap recursion — if you add a max-depth cutoff, respect this asymmetry (don't apply the same limit to ancestors and descendants without re-checking this assumption).
4. **An object is in `activeItems` only while it is being converted.** It is added before its fields, parent and children are converted, and removed in a `finally` block afterwards. Do not keep it in the set after that, and do not go back to tracking IDs: both make later occurrences of the same item `null`.
5. **Fields with reference-style data (`TargetItem`, `TargetItems`) recurse one level deeper** (`currentDepth + 1`), and set `isTargetItemLoaded`/`isTargetItemsLoaded` based on whether the recursive conversion actually produced a non-null result — these flags are how `AxesAdapter`/consumers distinguish "not loaded yet" from "loaded and legitimately empty."
6. **The parent of a child is the item that holds it.** The response also has a parent copy inside each child, but that copy is shallow: its reference fields have no targets. `AxesAdapter` never reloads a parent that is present, so keeping the shallow copy would leave those fields empty. Parent and children therefore point to each other, and code that walks or serializes an `Item` graph must expect that.

7. **Links get their values from `jsonValue`.** `GraphQLLinkValues` reads the address and the other parts of a `LinkField`. Its `value` can be the XML that Sitecore stores, so it is used as the address only when it is not XML. `ResolvedValue` of a link is therefore never `null`.

## Known Limitations (by design, not bugs)

- `ToAncestorItems` silently drops any ancestor that fails to convert (`.Where(i => i != null)`) rather than surfacing a partial-conversion signal. If ancestor completeness matters for a new feature, this is the place to reconsider, not a place to patch downstream.
- This class does not validate `GraphQLItemData` shape beyond null checks — a malformed but non-null payload (e.g. missing `Id` on a template) is converted as-is. Validation, if ever added, belongs in `SitecoreService` or a new explicit validation step, not silently inside the converter.

## When Modifying

1. Read the full method before touching it — the recursion is compact but the depth/parent/children asymmetry is easy to miss on a skim.
2. Any change to circular-reference behavior, depth handling, or field conversion must come with a new/updated test in `tests/Axlis.ORM.Core.Tests/ItemConverterTests.cs` that exercises the specific scenario (a real cycle, a deep child tree, a field with `TargetItems`).
3. Do not add caching, logging, or async/I/O to this class — see this project's `CLAUDE.md` "Hard Constraints."
4. If you add a new field to `GraphQLFieldData` / `ItemTemplateField`, make sure `ConvertField` maps it — a silently-unmapped field is the most common way this class causes a "why is this value missing" bug report.

## Verification Checklist for Any Change Here

- [ ] Existing `ItemConverterTests.cs` suite still passes.
- [ ] New test covers the specific scenario changed (cycle, depth, new field, ancestor list).
- [ ] Manually traced: does the change affect `AxesAdapter`'s assumptions about `IsFullyLoaded` / `AreChildrenLoaded`? (See [`AxesLazyLoading.md`](AxesLazyLoading.md).)
- [ ] No I/O, logging, or caching was introduced into this file.
