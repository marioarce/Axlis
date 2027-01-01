# Axlis.Migration

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

The engine for moving Sitecore model classes to [Axlis.ORM](https://github.com/marioarce/Axlis). Targets `net8.0`. It does not reference Axlis.ORM or Sitecore.

This is an early version. It holds the template catalog, a scan of existing code, the mapping between the two, and the plan and progress of a migration. Converting code comes later.

## Code scan

`CodeScanner` reads the `.cs` files and the model types of the Razor views of a project, and counts its Glass Mapper, Synthesis and Axlis models, their property types, their own logic and the calls to the old library. What it cannot decide is in `Unclear`, with file and line.

```csharp
var report = CodeScanner.ScanFolder("src");
var glassModels = report.Models.Count(model => model.Library == ModelLibrary.Glass);
```

[Axlis.Cli](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.Cli/README.md) runs the same scan from the command line, and its README lists what the scan can and cannot see.

## Mapping

`ModelMapper` links the models of a scan to the templates of a catalog, and `MappingFile` keeps the result together with the decisions of people:

```csharp
var file = MappingFile.Load("axlis-migration.json");
var confirmed = file.Models.Where(model => model.State == MappingState.Confirmed).Select(model => model.Model);
var report = CodeScanner.ScanFolder("src", confirmed);

var result = ModelMapper.Map(report, TemplateCatalog.Load("templates.json"), file.Models);
new MappingFile(file.Source, file.Catalog, result.Models).Save("axlis-migration.json");
```

- Only complete evidence gives a match. Everything else is a suggestion with a reason. The README of Axlis.Cli has the rules.
- The same models always give the same bytes, sorted by name.
- Loading fails with a `MappingFormatException` that names the entry, for example after a merge that went wrong.

## Plan and progress

`MigrationPlanner` works on a scan and a mapping file. It keeps no state of its own:

```csharp
var plan = MigrationPlanner.CreatePlan(report, file, batchSize: 10);
var next = plan.Batches.FirstOrDefault();

var status = MigrationPlanner.GetStatus(report, file);
Console.WriteLine($"{status.Converted} of {status.Total}");
```

A model comes after the models that it needs. The README of Axlis.Cli has the rules.

## Snapshot comparison

`SnapshotComparer` compares two snapshots of what Glass Mapper returns for the models of a project, one from before a conversion and one from after it:

```csharp
var result = SnapshotComparer.Compare("before.json", "after.json");
```

A file that is not a valid snapshot gives a `SnapshotFormatException` that says where it is wrong. The README of Axlis.Cli has the rules.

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

### From serialized items

`SerializedItemsSource` reads the items that a project keeps in source control:

```csharp
var catalog = await new SerializedItemsSource("src").ReadAsync();
catalog.Save("templates.json");
```

- It reads the YAML files of Unicorn, Sitecore CLI and TDS, and the older `.item` files of TDS, in the folder and all its subfolders. It does not read Sitecore CLI packages or `.dat` resource files.
- It leaves out other files, other items, and fields of templates that the folder does not have.
- It fails with a `CatalogFormatException` that names the item and the file when the section of a field is missing, or when the same item is in two files. Point it at a smaller folder if a project has the same items twice, for example for two tools.

### From a running site

`Export-TemplateCatalog.ps1` exports the same templates with Sitecore PowerShell Extensions. It is in the `scripts` folder of the package. It only reads items. Run it as an administrator, because items that the user cannot read are missing from the result.

```powershell
.\Export-TemplateCatalog.ps1 -Root "master:/sitecore/templates/Project"
```

It offers `templates.json` as a download, or returns the text with `-AsText`. Load and save the file once to get the final sorting and layout:

```csharp
TemplateCatalog.Load("templates.json").Save("templates.json");
```

The script has not been run on a real Sitecore site yet.
