# Axlis.Cli

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

The `axlis` command line tool of the [Axlis](https://github.com/marioarce/Axlis) packages. It needs .NET 8 or later.

This is an early version. It has one command.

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

`--json` writes the same report as JSON, with a `schemaVersion`. It also has all models with their file and line.

| Exit code | Meaning |
|-----------|---------|
| 0 | The scan is complete, also when it lists unclear code |
| 1 | The scan failed, for example because a file could not be read |
| 2 | The arguments are not valid |
