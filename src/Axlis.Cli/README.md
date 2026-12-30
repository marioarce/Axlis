# Axlis.Cli

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

The `axlis` command line tool of the [Axlis](https://github.com/marioarce/Axlis) packages. It needs .NET 8 or later.

This is an early version. It has two commands: `scan` counts the models of a project, and `map` finds their templates.

## `axlis migrate scan`

Shows how much work it is to move the Glass Mapper or Synthesis models of a project to `Axlis.ORM`:

```
axlis migrate scan <folder> [--json]
```

It reads the `.cs` files of the folder and its subfolders, and the `@model` or `@inherits` line of the Razor views (`.cshtml`). It changes nothing. The project does not have to build, and its packages, Sitecore and Visual Studio are not needed. The report has:

- **Models**: classes and interfaces for each library. Models that already use `Axlis.ORM` are counted as `Axlis`.
- **Property types**: how many model properties have each type. A type that is not in the folder is marked with "type not found".
- **Own logic**: models with methods or calculated properties, which a conversion has to keep. Generated code does not count.
- **Calls to the old library**: how often the code calls each method, such as `IMvcContext.GetDataSourceItem`.
- **Unclear**: code that the scan cannot decide about, with file, line and reason. It is listed and not guessed, so check these places.

### How models are found

- **Synthesis and Axlis**: by their base class or interface.
- **Glass Mapper**: by its attributes, by a `SitecoreGlassMap<T>`, and by the types that the code asks Glass Mapper for, also through generic methods and classes of the project. Their base classes and the classes in their properties are models too.
- **Razor views**: the class in a view that inherits from `GlassView<T>`, directly, through a base class of the project or through its `web.config`, is a Glass Mapper model. With only `@model`, it counts if it has a Glass Mapper model as its base. Otherwise it is listed as unclear, because controllers pass their own view models the same way.

### Limits

- Only the `@model` or `@inherits` line of a Razor view is read, so calls inside views are not counted. Web Forms files (`.ascx`, `.aspx`) and code in an inactive `#if` block are not read.
- Classes that are registered in another way, for example by name in a configuration file, are not found.
- `bin`, `obj` and `node_modules`, folders with NuGet packages, links to other folders and folders that start with a dot are skipped.

### Output for programs

`--json` writes the same report as JSON, with a `schemaVersion`. It also has all models with their file and line, their base models, the template ID in the code, and the properties that read a field.

## `axlis migrate map`

Finds the Sitecore template of each Glass Mapper or Synthesis model:

```
axlis migrate map <folder> --catalog templates.json [--file axlis-migration.json] [--json]
axlis migrate map confirm <model> <template ID or path> [--file axlis-migration.json]
axlis migrate map skip <model> [--file axlis-migration.json]
```

It compares the models of the scan with a template catalog. The README of [Axlis.Migration](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.Migration/README.md) shows how to make one. `map` writes only the mapping file and never changes code. Keep the mapping file in source control, because it holds the decisions of your team.

| State | Set by | Meaning |
|-------|--------|---------|
| `matched` | Tool | The code and the catalog give one answer |
| `suggested` | Tool | There is a hint. A person has to choose the template |
| `unmatched` | Tool | There is no candidate |
| `confirmed` | Person | A person chose the template, with `map confirm` |
| `skipped` | Person | This model is not converted, set with `map skip` |

A model is `matched` in two cases only:

1. The code has the ID of the template: in `[SitecoreType]`, in a `SitecoreGlassMap<T>`, or in the attribute that Synthesis generates.
2. Exactly one template has the name of the model, and all its properties are fields of that template or its base templates.

Everything else is a suggestion with a reason and the best candidates. Names are compared without case, spaces and signs. A name that fits only without an ending such as `Model` or `ViewModel` is a suggestion.

- An interface has an entry only if no class of the project implements it. Classes that already use `Axlis.ORM` have none.
- Properties that Glass Mapper fills from the item, such as `Id`, `Url` or `[SitecoreChildren]`, do not count for or against a template.
- Classes that may be models are listed under "May be a model", without an entry. `confirm` and `skip` accept every class and interface of the folder, by its name with the namespace.
- A new run keeps what people decided and computes everything else again. It reports a decision whose class or template is gone.
- The paths in the mapping file start at the folder of the file.
- For a folder with the name `confirm` or `skip`, write `./confirm`.

### Limits

- Of a `SitecoreGlassMap<T>`, only the template ID, field names, field IDs and imported maps are read. Other ways to configure Glass Mapper in code are not.
- An ID or a field name is read from constants and static fields of the folder. If the value is somewhere else, the model is a suggestion.

## Exit codes

| Exit code | Meaning |
|-----------|---------|
| 0 | The command is complete, also when it lists something to check |
| 1 | The command failed, for example because a file could not be read |
| 2 | The arguments are not valid |
