# Axlis.Migration

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

The engine for moving Sitecore model classes to [Axlis.ORM](https://github.com/marioarce/Axlis). Targets `net8.0`. It does not reference Axlis.ORM or Sitecore.

This is an early version. It holds the template catalog and a scan of existing code. Converting code comes later.

## Template catalog

Source code alone may not tell which Sitecore template a class represents. The catalog is a JSON file that lists the templates with their IDs, base templates and fields:

```json
{
  "schemaVersion": 1,
  "templates": [
    {
      "id": "11111111-1111-1111-1111-111111111111",
      "name": "Banner",
      "path": "/sitecore/templates/Project/Sample/Banner",
      "baseTemplateIds": [],
      "fields": [
        {
          "id": "22222222-2222-2222-2222-222222222222",
          "name": "Title",
          "type": "Single-Line Text",
          "section": "Content",
          "shared": false,
          "unversioned": false
        }
      ]
    }
  ]
}
```

```csharp
var catalog = TemplateCatalog.Load("templates.json");
var banner = catalog.FindTemplate(new Guid("11111111-1111-1111-1111-111111111111"));

// Own fields first, then the fields of the base templates.
var fields = catalog.GetAllFields(banner!.Id);

// Base templates that the catalog does not have. Their fields are missing from the list above.
var missing = catalog.GetMissingBaseTemplateIds(banner.Id);

catalog.Save("templates.json");
```

- The same templates always give the same bytes, so the file can be compared and kept in source control. Templates are sorted by path and ID, and fields by section, name and ID. Base templates keep the order they have in Sitecore.
- IDs are lower case, with hyphens and no braces. The file is UTF-8 without a byte order mark, with `\n` line endings.
- `fields` holds only the fields that the template defines itself.
- An empty `type` means that Sitecore stores no type for the field. Commands that need the type list such a field as unclear and do not guess.
- Loading fails with a `CatalogFormatException` for an unknown `schemaVersion`, an ID that appears twice, a missing property or an unknown property.

A source of templates implements `ICatalogSource`.

## Code scan

`CodeScanner` reads the `.cs` files of a project and counts its Glass Mapper, Synthesis and Axlis models, their property types, their own logic and the calls to the old library. What it cannot decide is in `Unclear`, with file and line.

```csharp
var report = CodeScanner.ScanFolder("src");
var glassModels = report.Models.Count(model => model.Library == ModelLibrary.Glass);
```

[Axlis.Cli](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.Cli/README.md) runs the same scan from the command line, and its README lists what the scan can and cannot see.
