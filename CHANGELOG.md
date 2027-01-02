# Changelog

All notable changes to the Axlis package family are documented here.

Format: [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).
Versioning: [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [Unreleased]

### Added

- `Axlis.Migration` 0.1.0, the engine for moving Sitecore model classes to `Axlis.ORM`. Its first part is the template catalog, a JSON file that lists templates with their IDs, base templates and fields.
- `SerializedItemsSource` in `Axlis.Migration`, which builds the template catalog from the serialized items of Unicorn, Sitecore CLI and TDS, and `Export-TemplateCatalog.ps1`, a read-only script that exports the same templates with Sitecore PowerShell Extensions.
- `AxlisGraphQLOptions.Language`, the language of the items to fetch. The default is `en`, the language that was fixed before.
- `ItemRequest`, with `GetItemAsync<T>`, `GetItemsAsync<T>` and their `WithResult` variants on `ISitecoreFacade`, to fetch an item in another language than the configured one. A part that the source does not support, such as `Version` with GraphQL, throws `NotSupportedException`.
- One GraphQL endpoint for each site. `SitecoreService` uses the site of the `ItemRequest`, of `ISiteResolver` or of `ISiteContext`, with its endpoint in `AxlisGraphQLOptions.SiteEndpoints` and its API key in the new `SiteApiKeys`. Each site has its own cache entries.
- `IsOfTemplate<T>()`, which tells whether an item is of the template of a model class, and `ItemTemplate.BaseTemplateIds`. `IBaseTemplateSource` and `IBaseTemplateLoader` are optional interfaces for custom sources and loaders that know base templates.
- `IItemSource`, the contract for reading items from one kind of Sitecore API. `SitecoreService` implements it. Custom `ISitecoreService` implementations keep working without changes.
- `SitecoreItemCacheManager.InvalidateAsync(ItemRequest)`, which removes the entries of one language.
- `Item.Loader`, the loader for the missing parent and children of an item, and `Item.FindField`.
- `IItemReader` and an `Item` constructor for it, for item sources that have the item at hand. The item reads each part on first use and keeps it. `Item.Reader` returns the reader. A matching `ItemTemplateField` constructor does the same for the values and target items of a field.
- `ItemTemplateField.ResolvedValue`, the text with internal links replaced by addresses, for sources that do this. `TextField.Value` and `HyperlinkField.Value.Href` return it, and `RawValue` stays the original. GraphQL items are the same as before.
- `HyperlinkFieldValue.Target`, where the link opens, such as `_blank`.
- `HasValue` on the fields, which tells whether a field gives a value that can be used. It is the opposite of `IsEmpty`, except for a link, which needs an address.
- `Axlis.ORM.SitecoreApi.Sitecore102` 0.1.0, which reads items for the model classes through the Sitecore API, for Sitecore 10.2 sites on .NET Framework 4.8. It supports language, site, database and version, `Wrap` makes a model item from a Sitecore item, and `Unwrap` returns the Sitecore item of a model item. A page in `samples` compares its results with the Sitecore API on a real site.
- `Axlis.ORM.Bridge.GlassMapper.Sitecore102` 0.1.0, which lets Glass Mapper 5.8 return `Axlis.ORM` model classes on Sitecore 10.2, so that a site can move class by class without a change in its controllers and views. `InferType`, `Editable`, edit frames and saving work with these classes, too. `GlassBridge.Read<T>` gives them values that only Glass Mapper can make, such as its `Image` and `Link`. A page in `samples` compares a class before and after its conversion on a real site.
- A snapshot page in `samples/Axlis.Migration.Snapshot.GlassMapper.Sitecore102`, which writes what Glass Mapper returns for the models of a site to a file. One file before a conversion and one after it show what changed. The page references no Axlis package.
- `ISitecoreFacadeSync` in `Axlis.ORM.Abstractions`, strongly-typed access to items without `async`, for sources that have the items at hand. It does not hide exceptions.
- `Axlis.Cli` 0.1.0, a .NET tool with the command `axlis migrate scan <folder>`. It counts the Glass Mapper and Synthesis models of a project, their property types, own logic and library calls, and lists what is unclear. It also reads the model types of Razor views. It changes nothing. `CodeScanner` in `Axlis.Migration` gives the same report to code.
- `axlis migrate map` in `Axlis.Cli`, which finds the template of each model and keeps the result and the decisions of people in `axlis-migration.json`. `axlis migrate map confirm` and `axlis migrate map skip` record a decision. `ModelMapper` and `MappingFile` in `Axlis.Migration` do the same for code. An interface that is only a base of other interfaces has no entry, as it needs no class.
- `axlis migrate plan` in `Axlis.Cli`, which puts the models in batches in the order to convert them, and `axlis migrate status`, which counts how far a migration is. `MigrationPlanner` in `Axlis.Migration` does the same for code.
- `axlis migrate convert` in `Axlis.Cli`, which rewrites Glass Mapper classes to `Axlis.ORM` classes. A class is converted as a whole or not at all, and files are written only with `--apply`. `ModelConverter` in `Axlis.Migration` does the same for code. A value with a type that `Axlis.ORM` has no form for, such as a Glass Mapper `Image` or a class that is not converted yet, comes from Glass Mapper through `GlassBridge.Read`. Converting a class again replaces the calls that have an Axlis form by then, and `axlis migrate status` counts those that are left. For an interface with a template and no class, it writes the class in a new file. The mapping file can say in `fieldTypes` which known type a field type of the project behaves like, and the report names the types that are not known. The class that a project has for a model interface is its model, also when nothing asks for the class.
- `axlis migrate check` in `Axlis.Cli`, which compares the Axlis classes of a project with the template catalog and exits with 1 on an error, such as a renamed field. `ModelChecker` in `Axlis.Migration` does the same for code.
- `axlis migrate compare` in `Axlis.Cli`, which compares two snapshots of what Glass Mapper returns for the models, from before and after a conversion, and lists the differences. The MCP server offers it as `migrate_compare`, and `SnapshotComparer` in `Axlis.Migration` does the same for code.
- `axlis migrate catalog` in `Axlis.Cli`, which writes the template catalog from the serialized items of a folder and lists fields without a type and base templates that are missing. It never replaces a file that is not a catalog.
- `Axlis.Mcp` 0.1.0, an MCP server with the command `axlis-mcp`, which offers the `axlis migrate` commands to AI agents as tools. It works inside one folder, and records decisions and writes converted classes only when it is started with the options for that.
- A Skill in `skills/axlis-migration` that guides an AI agent through a migration, with the server or with the command line alone.
- `ISitecoreChildrenService` and `IItemChildrenLoader`, optional interfaces for custom services and loaders that return children page by page. Without them, an item with more children than were loaded returns `null` from `Axes.Children` when the built-in lazy loader is used.
- `Axlis.ORM.Core` also targets `netstandard2.0`, so projects on .NET Framework 4.8 can use the model classes and field types. `ItemConverter`, the types that read GraphQL responses and `ItemTemplateField.JsonValue` are on .NET 8 only.
- An `ItemTemplateField` constructor without the `JsonElement?` parameter.
- Model properties can have plain .NET types: `public string? Title => GetField<TextField>("Title");`. `TextField` converts to `string`, and `BooleanField` to `bool`. The conversions never throw.
- `IntegerField`, `NumberField`, `DateField` and `NameValueListField`, with conversions to plain .NET types.
- `SetOverride` and `TryGetOverride` on `ExtendedItem`, for model properties that can be set in memory.
- An optional `FieldId` on `[SitecoreField]`.

### Changed

- `IBaseField` has the new member `HasValue`. A class that implements `IBaseField` itself has to add it.
- An item that was read and has no children now gives an empty list for `Children` and `Axes.Children`, not `null`. `null` means that the children were not fetched. Code that tests for `null` to find items without children has to test for an empty list.
- `Axes.GetChildren<T>`, `GetDescendants<T>` and `ClosestParent<T>` return only items of the template in `[SitecoreTemplate]` of `T`, or of one that inherits from it. They returned every item, whatever its template. `ClosestParent<T>` starts at the parent, and not at the item itself. A class without `[SitecoreTemplate]` accepts every item, as before. With GraphQL, this can need one small request for up to 10 templates.
- `GetItemByPathQuery.Query` and `GetItemFlatQuery.Query` use variables for all arguments, because Experience Edge does not allow a mix of variables and literals. Code that sends these queries itself must also send `language` and `idFormat`, and the page sizes for `GetItemByPathQuery`.
- Items in `Axlis.ORM` come with fewer nested items: the first 10 children of each child instead of 50, no children of the parent, and 12 children per item in a batch of 10. `Axes` loads the rest when it is used, with extra requests. Code that reads `IItem.Children` directly sees only what was loaded.
- `Axes.Children` returns `null` when some of the children could not be loaded, and reports the error to `IAxlisDiagnosticsSink`.
- `AxlisGraphQLOptions.BatchSize` is limited to 50.
- `ExtendedItem.GetField<TField>` returns the same field object on repeated reads, until the item gets other fields. A change to the value of an image or link field, such as `Value.Text`, now stays in that model object. It was lost on the next read.
- `MultilistField.As<T>()` and `ItemReferenceField.AsItem<T>()` return the same model objects on repeated calls. They made new ones each time, so a value set on a referenced model was lost.
- `TextField` and `BooleanField` convert to `string` and `bool`, so a method that accepts both `object` and `string`, such as `Console.WriteLine`, now gets the text of the field and not its type name.
- `Axlis.ORM.Abstractions` no longer depends on `Microsoft.Extensions.Logging.Abstractions`, which it did not use. A project that got the logging types only through `Axlis.ORM.Abstractions` or `Axlis.ORM.Core` must reference that package itself.
- Cancelling a single-item request in `Axlis.ORM` ends the wait of that caller, not the call to Sitecore, because other callers may share it. The factory passed to `SitecoreItemCacheManager.GetOrCreateAsync` must not use the token of a single caller.
- The text of the keys that `Axlis.ORM` sends to `ICacheService` changed. They now contain the source, database, site, language, version and shape. Code that removed items through `ICacheService` with a raw ID or path must call `SitecoreItemCacheManager.InvalidateAsync` instead.
- `ISitecoreFacade` has four new methods, so a class that implements it by hand, for example in tests, must add them.
- `GetItemsByPathsWithResultAsync` stores the items it fetched in the cache, as `GetItemsByPathsAsync` does.
- Each item loads its missing parent and children from the source it came from, in its own language. Before, one loader for the whole process did this, so two sources or containers in one process disturbed each other. `UseAxlis()` is only needed for items that did not come from `ISitecoreFacade`.
- `ExtendedItem.Initialize` and `ExtendedItem.Reset` are obsolete and will be removed in 1.0.

### Fixed

- `HyperlinkField.Value.Href` of GraphQL items is the address of the link. It could be the XML that Sitecore stores. Without an address it is empty, and `RawValue` still has the stored text. `Anchor`, `Class`, `Title` and `Querystring` are filled too.
- `Axlis.ORM.Abstractions` and `Axlis.ORM.Core`: a `netstandard2.0` library that sets the properties of `ItemRequest` or another type with `init` properties failed with a `MissingMethodException` in an application on .NET 8.
- `Axes.Children` returns all children of an item. It returned only the first 50. The others are loaded page by page on the first use.
- Requests stay below the Experience Edge limit of 1,000 entities, apart from items with many reference targets. A single item asked for up to 50 children with 50 children each.
- Simultaneous requests for the same item make one call to Sitecore, with any cache provider. Each request made its own call until the first one ended.
- `AxlisGraphQLOptions.TimeoutSeconds` covers the whole response. It ended when the headers arrived, so a response body that never ended could block a request forever.
- An item that was being fetched during `SitecoreItemCacheManager.InvalidateAsync`, alone or in a batch, is no longer cached, because it may hold the old content.
- A full fetch or a lazy load after `GetItemFlat*` returns the parent and children. Flat and full items shared a cache entry, so the item stayed without them until it expired. Flat requests can still use a full entry.
- `SitecoreItemCacheManager.InvalidateAsync` removes the flat and full entries of an item, by ID and by path. It removed only the exact key it was given.
- Cached items are found by any GUID format of their ID, and by their path in any letter case, with or without a trailing slash.
- An item that appears more than once in a response is now converted every time. The second of two fields with the same target was `null`, and so was the parent of every child after the first.
- The parent of a child is now the item that holds it, with its reference fields filled. The first child had a parent copy without the targets of its reference fields. Parent and children point to each other, so serializing an `Item` directly now meets a cycle.
- A failed `Get*WithResultAsync` call returns its error event in `AxlisResult<T>.Diagnostics`. The error was recorded, but the returned result had `Diagnostics` set to `null`.
- `AddAxlisORM()` no longer replaces an `ICacheService` that was registered before it. The built-in `NoOpCacheService` was added last and won, so caching was silently off when the documented order was followed. **Behavior change to read before upgrading:** applications that register a cache before `AddAxlisORM()` now start caching items. `CacheTtl` (60 minutes by default) sets the expiry time, but `PowerCSharp.Feature.Cache.BitFaster` 1.3.2 ignores it and keeps an item until it is evicted or invalidated.
- Corrected the registration examples in the `Axlis.ORM` docs, which named methods that do not exist. The BitFaster cache provider is registered with `AddCacheBitFaster(configuration)`, and options are configured through `AddAxlisORM()`.
- An ID with dashes and the same ID without them are equal in `ItemTemplate.Equals`, `ItemTemplate.NormalizeGuid` and `ExtendedItemIdComparer`.
- The log no longer has the GraphQL API key. `IHttpClientFactory` logs all request headers at trace level, and the key was one of them.
- `Axes.Siblings` no longer includes the item itself, as its documentation says.

---

## [1.0.0] — 2026-11-28

### Added

- Added `Axlis.Customizations.Handlers.Sitecore102` (`net48`) to the `Axlis.Customizations` family — `MissingMediaRequestHandler`, a replacement for the stock Sitecore media request handler that answers a media request it cannot serve (the media is not found, has no content, or is not accessible to the requesting user) with an in-place plain-text `404` and no redirect, so a missing-media request no longer relies on `Response.Redirect`/`Response.End` and cannot surface a `ThreadAbortException`. A request that resolves to media with content is delegated to the stock handler unchanged. Built against Sitecore 10.2.x (`Sitecore.Kernel`/`Sitecore.Web` `[10.2.0,10.3.0)`). Registered manually in the site's `Web.config` (a commented snippet ships as `content/Setup/WebConfigHandlerSnippet.xml.template`); nothing is registered by installing the package. **Behavior change to read before installing:** media the requesting user may not read returns `404`, not a login redirect.
- Added `MediaAvailability`, `MediaAvailabilityClassifier`, and `MissingMediaResponseDefaults` to `Axlis.Customizations.Abstractions` — the Sitecore-free decision logic and response contract behind the handler, covered by unit tests in `Axlis.Customizations.Abstractions.Tests`. `Unclassified` is deliberately the zero value of `MediaAvailability`, so a default value can never be mistaken for servable media.

### Changed

- Bumped `AxlisCustomizationsVersion` to `1.0.0` — the family's first major release. That one property versions all three packages (`Axlis.Customizations.Abstractions`, `Axlis.Customizations.Controls.Sitecore102`, `Axlis.Customizations.Handlers.Sitecore102`). The published `0.1.0` packages are not deprecated or removed.
- `Axlis.Customizations.Controls.Sitecore102` has no code changes since `0.1.0`; it is re-published at `1.0.0` only because the family shares a single version property.
- Added `Axlis.Customizations.Handlers.Sitecore102` to `Axlis.Customizations.sln`; released with the rest of the `Axlis.Customizations` family via `customizations-v*` tags (no workflow changes needed — the build, test, and pack steps already operate on the whole solution).
- Widened the `Axlis.Customizations.Abstractions` package description to mention request handler customizations.
- Updated root `README.md`, `CLAUDE.md` (§1, the §3 architecture diagram, and the inward-dependency rule), and `WORKFLOWS.md` SOP 4 for the three-package family.

### Fixed

- Granted `packages: write` to `release.yml`, `release-customizations.yml`, and `release-sitecore-context.yml`. Each listed only `contents: write` under `permissions`, which sets every other scope to none, so the final "Publish to GitHub Packages" step was rejected with `403 Forbidden` after the NuGet.org publish had already succeeded (observed on the `Axlis.Sitecore.Context` 1.0.0 release run; the other two workflows have the identical `permissions` block and push step). Packages reached NuGet.org but not GitHub Packages, and the run ended red.

---

## [0.5.0] — 2026-09-14

### Added

- `Axlis.Sitecore.Context`: added `ContentDatabase`, `Site`, `Language`, and `User` properties, extending the existing `Database`/`Request`/`HttpContext` trio to all seven `Sitecore.Context` members most Sitecore code relies on. Captured once per request in `SitecoreContextHttpModule.OnBeginRequest`, exactly like the original three.

### Changed

- Bumped `AxlisSitecoreContextVersion` to `1.0.0` — the family's first major release. The published `0.1.0` version is not deprecated or removed.
- Documented the snapshot trade-off for `Site`/`Language`/`User`: unlike `Database`/`Request`/`HttpContext`, these three can legitimately change mid-request (language switch, login/impersonation, site switch), but `Axlis.Sitecore.Context` deliberately keeps serving the value captured at `BeginRequest` for the rest of the request, for thread-safety and consistency with the original three members. Covered in XML docs, both package `README.md`s, and a new section in `docs/sitecore-context/Architecture.md`.
- Updated the root `README.md`'s `Axlis.Sitecore.Context` section to list all seven replaced statics.

### Fixed

- Fixed 10 pre-existing compiler/analyzer warnings in `AmbientContextStoreTests.cs` (missing XML doc comments, a possible-null-reference return, and unnecessary `ConfigureAwait(false)` calls in test methods) surfaced during local build verification of this release.

---

## [0.4.0] — 2026-08-12

### Added

- Added the `Axlis.Sitecore.Context` package family to the repository:
  - `Axlis.Sitecore.Context.Abstractions` (`net48`) — `AmbientContextStore<T>`, a Sitecore-free, per-logical-call ambient value store built on `MarshalByRefObject` + `ILogicalThreadAffinative` + `CallContext`, the same mechanism that keeps `Sitecore.Context.Database`/`HttpContext.Current` thread-safe when generalized.
  - `Axlis.Sitecore.Context.Sitecore102` (`net48`) — `Axlis.Sitecore.Context.Database`/`.Request`/`.HttpContext`, a thread-safe, per-request replacement for `Sitecore.Context.Database`, `Sitecore.Context.Request`, and `HttpContext.Current`, plus the `SitecoreContextHttpModule` that captures them once per request. Built against Sitecore 10.2.x (`Sitecore.Kernel`/`Sitecore.Web` `[10.2.0,10.3.0)`).
  - `Axlis.Sitecore.Context.sln` and `Axlis.Sitecore.Context.Abstractions.Tests` for isolated family development and testing.
  - `docs/sitecore-context/Architecture.md`, explaining why the `CallContext`/`ILogicalThreadAffinative` propagation mechanism is thread-safe.
  - `samples/Axlis.Sitecore.Context.Samples` — an illustrative Sitecore website (a legacy Web Application Project, Windows Visual Studio only — see its `README.md`) with a live thread-safety demo page: it captures the raw ambient statics and their `Axlis.Sitecore.Context` equivalents on the original request thread, then again from inside several simulated background threads, and renders both side by side. Verified end-to-end against a real Sitecore 10.2.x CM instance running on Visual Studio 2026.

### Changed

- Added `AxlisSitecoreContextVersion` (`0.1.0`) to centralized version management in `Directory.Build.props`.
- Added `.github/workflows/release-sitecore-context.yml`, released independently via `sitecore-context-v*` tags — see `WORKFLOWS.md` SOP 5 for this family's release procedure.
- Added `build-customizations` and `build-sitecore-context` jobs to `ci.yml` so both `net48` package families are actually built and tested on `windows-latest` for every push/PR to `develop`/`main`. Previously `ci.yml` only built/tested `Axlis.ORM.sln`, even though `WORKFLOWS.md` already documented a `build-customizations` CI gate — closed that gap for both families at once.
- Updated root `README.md` and `CLAUDE.md` for the new package family, including the roadmap distinction between the shipped `Axlis.Sitecore.Context` and the still-reserved, unrelated `Axlis.Context` placeholder name. Added NuGet version badges for `Axlis.Customizations` and `Axlis.Sitecore.Context` to the root `README.md` (previously only `Axlis.ORM` had one).
- Added `.vsconfig` next to `Axlis.Sitecore.Context.Samples.sln`, declaring the ASP.NET and web development workload the Samples project requires, and documented that project's Windows-only build requirement across `CLAUDE.md`, the root `README.md`, and its own `README.md`.

### Fixed

- Corrected the Sitecore HTTP module registration guidance before it ever shipped: the module belongs in the consuming site's real `Web.config` (`<system.webServer><modules>`), not a Sitecore `App_Config` include — the two are separate configuration systems, and a module registered only via `App_Config` is silently inert.
- Excluded NuGet-restored assemblies (`Sitecore.Kernel`, `Sitecore.Web`, and their transitive dependencies) from the Samples project's own build/publish output, since a real Sitecore site already ships its own matched set of those assemblies — publishing this project's independently-restored copies on top caused a runtime `FileLoadException` from assembly version drift the one time this was tried against a live site.

---

## [0.3.0] — 2026-08-05

### Added

- Added the `Axlis.Customizations` package family scaffold to the repository:
  - `Axlis.Customizations.Abstractions` (`netstandard2.0` + `net8.0`) with shared constants for customization controls.
  - `Axlis.Customizations.Controls.Sitecore102` (`net48`) with the first Sitecore Shell control implementation: `QueryableTreeList`.
  - `Axlis.Customizations.sln` and `Axlis.Customizations.Abstractions.Tests` for isolated family development and testing.

### Changed

- Added `AxlisCustomizationsVersion` to centralized version management in `Directory.Build.props`.
- Added root `nuget.config` with Sitecore feed support required to restore Sitecore 10.2 package dependencies for customizations.
- Updated repository and workflow documentation for the new package family, including release SOP coverage in `WORKFLOWS.md`.

---

## [0.2.0] — 2026-07-10

### Changed

- **BREAKING:** Renamed the entire package family for ecosystem clarity ahead of additional Axlis components (`Axlis.Context`, `Axlis.Diagnostics`, `Axlis.Caching`):
  - `Axlis` → `Axlis.ORM`
  - `Axlis.Core` → `Axlis.ORM.Core`
  - `Axlis.GraphQL` → `Axlis.ORM.GraphQL`
  - `Axlis.Abstractions` → `Axlis.ORM.Abstractions`
- Namespaces updated throughout to match the new package names (e.g. `namespace Axlis.Core;` → `namespace Axlis.ORM.Core;`).
- DI extension methods renamed: `AddAxlis()` → `AddAxlisORM()`, `AddAxlisGraphQL()` → `AddAxlisORMGraphQL()`. `UseAxlis()` is unchanged.
- Solution restructuring: `Axlis.ORM.sln` is now the live, buildable solution (4 src + 3 test projects); `Axlis.sln` repurposed as empty scaffolding reserved for future ecosystem components.
- `docs/` reorganized: ORM-specific guides moved under `docs/orm/` (`Architecture.md`, `GettingStarted.md`, `Templates.md`, `Axes.md`, `Caching.md`); added `docs/WORKFLOW.md` (GitFlow SOP).
- CI/CD workflows updated to build/test/pack `Axlis.ORM.sln`.
- Per-package `README.md`s rewritten for the new package identities.

> **Note on versioning:** this tag was not accompanied by a `PackageVersion` bump — `Directory.Build.props` still reports `0.1.0` for every package, so the artifacts published under this milestone are `Axlis.ORM.*` version `0.1.0` (new package IDs at their first version), not a distinct `0.2.0` release. The `v0.2.0` git tag marks the rename in history; it does not correspond to a `0.2.0` NuGet version. A real version bump is still owed before the next tag.

---

## [0.1.0] — 2026-07-08

### Added

**`Axlis.Abstractions`** — contracts-only, `netstandard2.0` + `net8.0`
- `IItem`, `IItemTemplate`, `IItemTemplateField` — core Sitecore item contracts
- `IBaseItem`, `IExtendedItem`, `IAxes`, `ICacheKeyValue` — ORM model contracts
- `IBaseField` and typed field contracts (`ITextField`, `IImageField`, `IMultilistField`, `IItemReferenceField`, `IHyperlinkField`, `IBooleanField`, `IFileField`)
- `IGraphQLTransport` / `IGraphQLTransportFactory` — pluggable transport seam
- `ISiteContext` / `ISiteResolver` — opt-in multi-site abstraction
- `ISitecoreService` / `ISitecoreFacade` — data-access contracts
- `AxlisResult<T>`, `SitecoreMetadata`, `AxlisDiagnostics`, `AxlisDiagnosticEvent`, `DiagnosticSeverity`
- `IAxlisDiagnosticsSink` — pluggable diagnostics sink
- `[SitecoreTemplate]`, `[SitecoreField]` — codegen-hook attributes
- `NoOpSitecoreFacade`, `NoOpSitecoreService`, `NoOpAxlisDiagnosticsSink`

**`Axlis.Core`** — domain model, `net8.0`
- `Item`, `ItemTemplate`, `ItemTemplateField` — de-branded Sitecore domain model
- Field types: `TextField`, `ImageField`, `MultilistField`, `ItemReferenceField`, `HyperlinkField`, `BooleanField`, `FileField`
- `ExtendedItem` — base class for strongly-typed template POCOs; ambient `IItemLazyLoader`, `Axes`, `GetField<TField>()`
- `BaseItem` — lightweight wrapper for non-Axes scenarios
- `AxesAdapter` — `Parent`, `Children`, `Siblings`, `GetChildren(predicate)`, `GetDescendants(predicate)`
- `ItemConverter` — GraphQL JSON → `Item` graph conversion
- Built-in templates: `DictionaryEntry`, `DictionaryFolder`, `Folder`

**`Axlis.GraphQL`** — default GraphQL transport, `net8.0`
- `HttpGraphQLTransport` — `IGraphQLTransport` via `HttpClient` + `System.Text.Json`; no third-party GraphQL library
- `HttpGraphQLTransportFactory` — named-`HttpClient` factory with per-site endpoint support
- `AxlisGraphQLOptions` — `Endpoint`, `ApiKey`, `BatchSize`, `TimeoutSeconds`, `SiteEndpoints`
- `SitecoreService` — `ISitecoreService`: `GetItemByPath`, `GetItemById`, `GetItemFlat`, `GetItemsByPaths` (chunked parallel batch)
- `GraphQLQueryBuilder` — batched alias query builder (`item0`, `item1`, …)
- `GraphQLClientException` with `IReadOnlyList<GraphQLError>`

**`Axlis`** — facade + wiring, `net8.0`
- `SitecoreFacade : ISitecoreFacade` — clean (`T?`) + rich (`AxlisResult<T>`) APIs for all four fetch methods
- `SitecoreItemCacheManager` — `ICacheService` wrapper; dual-indexed by ID + path; null-safe miss handling
- `SitecoreItemLazyLoader : IItemLazyLoader` — sync lazy-fetch for `ExtendedItem.Axes`; cache-backed
- `LoggerAxlisDiagnosticsSink : IAxlisDiagnosticsSink` — routes events to `ILogger`
- `AxlisOptions` — `CacheTtl` (default 60 min), `EnableDiagnostics` (default true)
- `AddAxlis()`, `AddAxlisGraphQL()`, `UseAxlis()` — DI extension methods

**Docs**
- `/docs`: `Architecture.md`, `GettingStarted.md`, `Templates.md`, `Axes.md`, `Caching.md`
- Per-package READMEs for NuGet

---

[Unreleased]: https://github.com/marioarce/Axlis/compare/sitecore-context-v1.0.0...HEAD
[0.5.0]: https://github.com/marioarce/Axlis/compare/sitecore-context-v0.1.0...sitecore-context-v1.0.0
[0.4.0]: https://github.com/marioarce/Axlis/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/marioarce/Axlis/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/marioarce/Axlis/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/marioarce/Axlis/releases/tag/v0.1.0
