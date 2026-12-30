# Getting Started

## 1. Install

```bash
dotnet add package Axlis.ORM
dotnet add package Axlis.ORM.GraphQL
```

For contracts-only scenarios (e.g. a shared domain project):

```bash
dotnet add package Axlis.ORM.Abstractions
```

---

## 2. Configure

Add your Sitecore GraphQL Edge endpoint and API key to `appsettings.json`:

```json
{
  "Axlis": {
    "CacheTtl": "00:30:00",
    "EnableDiagnostics": true
  },
  "AxlisGraphQL": {
    "Endpoint": "https://cm.your-instance.com/sitecore/api/graph/edge",
    "ApiKey":   "your-sc_apikey-here",
    "Language": "en",
    "BatchSize": 10,
    "TimeoutSeconds": 30
  }
}
```

---

## 3. Register services

```csharp
// Program.cs
var builder = WebApplication.CreateBuilder(args);

builder.Services
    // Optional: real cache provider (BitFaster in-memory, stampede-safe).
    // If omitted, a NoOpCacheService is used (no caching, always fetches).
    // .AddCacheBitFaster(builder.Configuration)

    // AddAxlisORM/AddAxlisORMGraphQL take an Action<TOptions> delegate, not an
    // IConfiguration directly — bind from config explicitly if you're driving
    // options from appsettings.json as shown above.
    .AddAxlisORM(o => builder.Configuration.GetSection(AxlisOptions.SectionName).Bind(o))
    .AddAxlisORMGraphQL(o => builder.Configuration.GetSection(AxlisGraphQLOptions.SectionName).Bind(o));

var app = builder.Build();

// Only needed if you also use items that did not come from ISitecoreFacade.
// Items from the facade load their own missing parents and children.
app.Services.UseAxlis();

app.Run();
```

---

## 4. Define a template POCO

Create one class per Sitecore template, deriving from `ExtendedItem`:

```csharp
using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Axlis.ORM.Core.FieldTypes;

[SitecoreTemplate("{6D1CD897-1936-4A3A-A511-289A94C2A7B1}")]
public class DictionaryEntry : ExtendedItem
{
    [SitecoreField("Key")]
    public TextField Key => GetField<TextField>("Key");

    [SitecoreField("Phrase")]
    public TextField Phrase => GetField<TextField>("Phrase");
}
```

See [Templates Guide](Templates.md) for all field types and conventions.

---

## 5. Fetch an item

Inject `ISitecoreFacade` and call any of its fetch methods:

```csharp
public class DictionaryService
{
    private readonly ISitecoreFacade _facade;

    public DictionaryService(ISitecoreFacade facade) => _facade = facade;

    // By Sitecore path
    public Task<DictionaryEntry?> GetByPath(string path, CancellationToken ct = default)
        => _facade.GetItemByPathAsync<DictionaryEntry>(path, ct);

    // By item ID (GUID string)
    public Task<DictionaryEntry?> GetById(string id, CancellationToken ct = default)
        => _facade.GetItemByIdAsync<DictionaryEntry>(id, ct);

    // Multiple paths in one batched request
    public Task<IEnumerable<DictionaryEntry?>> GetMany(IEnumerable<string> paths, CancellationToken ct = default)
        => _facade.GetItemsByPathsAsync<DictionaryEntry>(paths, ct);

    // Field-only fetch (no parent/children, cheaper query)
    public Task<DictionaryEntry?> GetFlat(string path, CancellationToken ct = default)
        => _facade.GetItemFlatAsync<DictionaryEntry>(path, ct);

    // In another language than the configured one
    public Task<DictionaryEntry?> GetInLanguage(string path, string language, CancellationToken ct = default)
        => _facade.GetItemAsync<DictionaryEntry>(new ItemRequest(path) { Language = language }, ct);
}
```

`ItemRequest` is in the namespace `Axlis.ORM.Services`. `GetItemsAsync<T>` takes several requests, which can have different languages, and returns the items in the same order.

A request can also have a `Site`, `Database` and `Version`, for sources that support them. The GraphQL source supports `Language` and `Site`, see [Several sites](../../src/Axlis.ORM.GraphQL/README.md#several-sites). It throws `NotSupportedException` for the others, also from the `WithResult` methods, so that you never get an item other than the one you asked for.

Parents and children that `Axes` loads later have the language, site and database of the item. They never get its version, because version numbers belong to one item.

---

## 6. Rich result with metadata and diagnostics

Use the `WithResult` variants when you need provenance or want to inspect diagnostics:

```csharp
var result = await _facade.GetItemByPathWithResultAsync<DictionaryEntry>(
    "/sitecore/content/dictionary/my-key", ct);

if (result.HasValue)
{
    Console.WriteLine(result.Value!.Phrase.RawValue);
    Console.WriteLine($"Fetched item ID: {result.Metadata?.ItemId}");
    Console.WriteLine($"Version: {result.Metadata?.ItemVersion}");
}
else
{
    // result.Diagnostics contains warning events
    foreach (var evt in result.Diagnostics?.Events ?? [])
        Console.WriteLine($"[{evt.Severity}] {evt.Message}");
}
```

---

## 7. Axes traversal

```csharp
var home = await _facade.GetItemByPathAsync<MyPage>("/sitecore/content/home");

var parent   = home?.Axes.Parent;
var children = home?.Axes.Children;   // IEnumerable<IItem>
var siblings = home?.Axes.Siblings;

// Filtered traversal
var newsPages = home?.Axes.GetChildren(i =>
    i.InnerItem?.Template?.Id == NewsPage.TemplateId);

var allDescendants = home?.Axes.GetDescendants();
```

See [Axes Guide](Axes.md) for details on lazy-loading behavior.
