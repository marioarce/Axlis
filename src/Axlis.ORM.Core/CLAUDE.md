# CLAUDE.md — Axlis.ORM.Core

Scoped guidance for this project. Inherits everything in the repo-root [`CLAUDE.md`](../../CLAUDE.md).

## Role of This Project

`Axlis.ORM.Core` is the de-branded domain model: `Item`, `ItemTemplate`, `ItemTemplateField`, the concrete field types (`TextField`, `ImageField`, `MultilistField`, `ItemReferenceField`, `HyperlinkField`, `BooleanField`, `FileField`, `IntegerField`, `NumberField`, `DateField`, `NameValueListField`), `ExtendedItem`/`BaseItem`, `AxesAdapter`, `ItemConverter`, and the built-in templates (`DictionaryEntry`, `DictionaryFolder`, `Folder`).

This is where raw GraphQL JSON becomes a typed object graph, and where consumer template POCOs get their tree-traversal (`Axes`) and field-access (`GetField<TField>`) behavior. **This project contains the two most fragile zones in the entire codebase** — see §"Fragile Zones" below before editing `ItemConverter.cs`, `AxesAdapter.cs`, or `ExtendedItem.cs`.

## Hard Constraints

- **`TargetFrameworks` is `netstandard2.0;net8.0`, with no package reference.** The model classes must work on .NET Framework 4.8, so they use only APIs of `netstandard2.0`. Code that needs `System.Text.Json` stays in `GraphQL/`, in `ItemConverter.cs` or behind `#if NET8_0_OR_GREATER`.
- **Only references `Axlis.ORM.Abstractions`.** Never add a reference to `Axlis.ORM.GraphQL` or `Axlis.ORM` — that would invert the dependency graph documented in the root `CLAUDE.md`.
- **`ItemConverter` is a pure function over `GraphQLItemData`.** It must never perform I/O, caching, or logging — those are the concern of `SitecoreService` (in `Axlis.ORM.GraphQL`) and `SitecoreItemCacheManager` (in `Axlis.ORM`). If you're tempted to add caching logic inside `ItemConverter`, stop — it belongs one layer up.
- **An item with an `IItemReader` is filled on demand.** Read a field with `Item.FindField`, never through `Item.Fields`, because that reads all fields of such an item. The same holds for `ItemTemplateField.TargetItems` when only the IDs are needed. Code that walks a graph of items must stop at `Item.HasReader`. Every part goes through `ReadOnce` or the same compare-and-exchange pattern, so that all threads get the same object. Setters always win over the reader.
- **Items load their own missing parts.** `Item.Loader` is set once, by `ItemGraph.AttachLoader`, before an item is cached or returned. `ExtendedItem` still has a `static` `IItemLazyLoader` field as a fallback for items without a loader. It is shared process-wide, so a test that sets it must call `ExtendedItem.Reset()` in teardown and must not run in parallel with others that do. `Initialize` and `Reset` are obsolete and go away in 1.0. Do not use the static field for anything new.

## Fragile Zones — Read the Module Spec First

- [`ItemConverter.md`](ItemConverter.md) — recursive conversion, circular-reference guard, depth semantics for parent vs. children.
- [`AxesLazyLoading.md`](AxesLazyLoading.md) — `AxesAdapter`, the ambient lazy-loader, and the silent exception-swallow in `TryUpdateAxes()`.

## Formatting Constraint

Field type constructors follow one convention across the whole `FieldTypes/` folder: they take a single `ItemTemplateField` and derive their typed value from it. New field types must follow this exact pattern — `GetField<TField>()` in `ExtendedItem` relies on `Activator.CreateInstance(typeof(TField), rawField)` reflectively, so a field type with a different constructor shape will fail at runtime, not compile time.

## See Also

- [`WORKFLOWS.md`](WORKFLOWS.md) — SOPs specific to this project.
- Root [`CLAUDE.md`](../../CLAUDE.md) §4 for the repo-wide framing of these fragile zones.
