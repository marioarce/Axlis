# Axlis — Architecture

## Overview

Axlis is a Sitecore Headless GraphQL ORM for .NET 8. It is structured as a family of layered packages, each independently installable, with clear inward-pointing dependencies.

```
┌─────────────────────────────────────────────────────────┐
│                       Axlis.ORM                          │
│  SitecoreFacade  SitecoreItemCacheManager  DI wiring    │
└───────────────────────────┬─────────────────────────────┘
                            │
┌───────────────────────────▼─────────────────────────────┐
│                    Axlis.ORM.GraphQL                      │
│  HttpGraphQLTransport  SitecoreService  QueryBuilder     │
└───────────────────────────┬─────────────────────────────┘
                            │
┌───────────────────────────▼─────────────────────────────┐
│                     Axlis.ORM.Core                        │
│  Item  ExtendedItem  AxesAdapter  ItemConverter          │
│  Field types  Built-in templates                         │
└───────────────────────────┬─────────────────────────────┘
                            │
┌───────────────────────────▼─────────────────────────────┐
│                 Axlis.ORM.Abstractions                   │
│  IItem  ISitecoreFacade  ISitecoreService                │
│  IGraphQLTransport  IAxlisDiagnosticsSink                │
│  AxlisResult<T>  SitecoreMetadata  AxlisDiagnostics      │
│  [SitecoreTemplate]  [SitecoreField]                     │
│  NoOp implementations                                    │
└─────────────────────────────────────────────────────────┘
```

## Package Responsibilities

### `Axlis.ORM.Abstractions`
Contracts only. Targets `netstandard2.0` + `net8.0`. Zero runtime dependencies. Safe to reference from any layer including .NET Framework Sitecore projects.

### `Axlis.ORM.Core`
De-branded Sitecore domain model. Converts raw GraphQL JSON into typed `Item` graphs. Provides the `ExtendedItem` base class, all field types, `AxesAdapter`, and built-in Sitecore templates.

### `Axlis.ORM.GraphQL`
Default `IGraphQLTransport` provider. Uses raw `HttpClient` + `System.Text.Json` — no third-party GraphQL library. Its `SitecoreService` implements `IItemSource` and `ISitecoreService` with single-item and batch alias queries.

### `Axlis.ORM.SitecoreApi.Sitecore102`
Reads items through the Sitecore API, inside a Sitecore 10.2 site. Its `SitecoreApiItemSource` implements `IItemSource`, and its facade implements `ISitecoreFacadeSync`. It references `Core` and `Abstractions` only. The parts of an item are read on first use, with the user, site, language and database from when the item was made.

### `Axlis.ORM.Bridge.GlassMapper.Sitecore102`
Lets Glass Mapper return Axlis model classes while a site moves from one to the other. It gives Glass Mapper a configuration for each class, made from the attributes, and creates the objects from the Sitecore item with `Axlis.ORM.SitecoreApi.Sitecore102`. No other package references it.

### `Axlis.ORM`
Top-level consumer package. Provides the `ISitecoreFacade` implementation, `SitecoreItemCacheManager`, `SitecoreItemLazyLoader`, and all `AddAxlisORM*` DI extension methods.

---

## Key Design Decisions

### Transport abstraction
`IGraphQLTransport` / `IGraphQLTransportFactory` live in `Axlis.ORM.Abstractions`, making the default `HttpClient` transport swappable. Consumers can register any custom `IGraphQLTransport`.

### Two API flavors
Following the PowerCSharp Cache convention:
- **Clean** — `Get*Async<T>()` returns `T?`. Errors are logged internally; the call never throws.
- **Rich** — `Get*WithResultAsync<T>()` returns `AxlisResult<T> { Value, Metadata, Diagnostics }` for diagnostics-aware consumers.

### Lazy loading
`ExtendedItem` exposes `Axes` traversal. Each fetched item has its own loader (`Item.Loader`), which gets missing parents and children from the source of the item, in the same language, site and database. So several sources can be used in one process. Items without a loader, such as items built by hand, use the one that `UseAxlis()` sets for the whole process. That fallback will be removed in 1.0.

### Caching
`SitecoreItemCacheManager` wraps `ICacheService` from `PowerCSharp.Feature.Cache.Abstractions`. Items are indexed by both ID and path. Null results are never cached so re-published items are picked up on the next request. The default `NoOpCacheService` is a safe-off floor; replace it with `AddCacheBitFaster(configuration)` for production caching.

### Codegen hooks
`[SitecoreTemplate]` and `[SitecoreField]` attributes are codegen-ready today. A future Roslyn/CLI generator can introspect them without breaking changes.

### Target frameworks
- `Axlis.ORM.Abstractions`, `Axlis.ORM.Core` — `netstandard2.0;net8.0`. In `Core`, `ItemConverter`, the GraphQL response types and `ItemTemplateField.JsonValue` exist on `net8.0` only, because they need `System.Text.Json`.
- `Axlis.ORM.GraphQL`, `Axlis.ORM` — `net8.0`
- `Axlis.ORM.SitecoreApi.Sitecore102`, `Axlis.ORM.Bridge.GlassMapper.Sitecore102` — `net48`

---

## Data Flow

```
Consumer code
    │
    ▼
ISitecoreFacade.GetItemByPathAsync<T>(path)
    │
    ├── SitecoreItemCacheManager.GetOrCreateAsync(path, factory)
    │       │
    │       ├── ICacheService.GetAsync(key)        ← cache hit → return
    │       │
    │       └── factory()                          ← cache miss
    │               │
    │               ▼
    │       IItemSource.GetItemAsync(request)
    │               │
    │               ▼
    │       IGraphQLTransport.ExecuteAsync<TResponse>(request)
    │               │
    │               ▼
    │       HttpClient → Sitecore GraphQL Edge endpoint
    │               │
    │               ▼
    │       JSON → ItemConverter.ToItem(GraphQLItemData) → Item
    │
    ▼
Activator.CreateInstance<T>().SetInnerItem(item)   ← MapToTyped<T>
    │
    ▼
T (your strongly-typed template POCO)
```
