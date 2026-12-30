# Axlis.ORM.Contracts

The behavior that models rely on, as checks that run against any `IItemSource`. A source that passes them can replace another one without a change in the models.

The project has no test framework, and compiles for `netstandard2.0`. A test project can run the checks, and so can a page of a Sitecore site on .NET Framework 4.8. The checks only read. They create nothing.

## Run the checks for a source

```csharp
var settings = new ContractSettings { Item = "/sitecore/content/Sample/Home", TextField = "Title" };
var results = await new ItemSourceContract(source, settings).RunAllAsync();

foreach (var result in results)
{
    Console.WriteLine(result);   // Skipped: Image field. Needs the setting 'ImageField'.
}
```

- Only `Item` is required. It needs a parent and children. A check whose setting is empty is skipped, and says which one it needs.
- `ItemSourceContract.CheckNames` has the names, so a test project can show one test for each check with `RunAsync`.
- A new rule goes here once more than one source has to follow it. Make sure that a wrong source fails the new check.

## Settings

| Setting | Content |
|---|---|
| `Item` | Path of an item with a parent, children and the fields below |
| `ItemWithoutChildren` | Path of an item without children |
| `Language`, `Site`, `Database` | Used in every request. Empty means the current one of the source |
| `SecondLanguage` | Another language of the item, in which `TextField` has another value |
| `SecondSite` | Another site that has the same item, in which `TextField` has another value |
| `LanguageWithoutVersion` | A language in which the item has no version, and no fallback |
| `TextField`, `RichTextField`, `CheckboxField`, ... | Names of fields that have a value |
| `Expected` | The values of these fields. Use the same ones for two sources to compare them |

`Expected` compares what a model gives, written as a text:

| Field | Text |
|---|---|
| Text, rich text | The value |
| Number | `12.5` |
| Date | `2026-12-30T12:00:00Z` |
| Image | The alternative text |
| Internal link | The link text |
| External link | The address |
| Several target items | The item names, with a comma and a space between them |
| One target item | The item name |

## Run them against a real GraphQL endpoint

The tests of `Axlis.ORM.GraphQL` run the checks against made-up responses. These have the format of an endpoint, but do not prove that an endpoint accepts the queries. To use a real one, write a file outside of the repository, because it has your API key:

```json
{
  "GraphQL": { "Endpoint": "https://example.com/graphql", "ApiKey": "...", "Language": "en" },
  "Contract": {
    "Item": "/sitecore/content/Sample/Home",
    "TextField": "Title",
    "Expected": { "Title": "Welcome" }
  }
}
```

Then set `AXLIS_CONTRACT_SETTINGS` to the path of the file:

```
AXLIS_CONTRACT_SETTINGS=/path/to/settings.json dotnet test tests/Axlis.ORM.GraphQL.Tests --filter RealEndpoint
```
