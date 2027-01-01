# Axlis.Cli

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

The `axlis` command line tool of the [Axlis](https://github.com/marioarce/Axlis) packages. It needs .NET 8 or later.

This is an early version. Its commands prepare the migration of a project, and only `convert --apply` changes code:

1. `catalog` lists the templates of the project.
2. `scan` counts the models.
3. `map` finds the template of each model.
4. `plan` puts the models in batches, in the order to convert them.
5. `convert` rewrites the classes of a batch.
6. `check` compares the converted classes with the catalog.
7. `status` shows how far the migration is.
8. `compare` shows whether the converted classes give the same values as before.

## `axlis migrate catalog`

Writes the template catalog from the serialized items of a project:

```
axlis migrate catalog <folder> [--output templates.json]
```

It reads the YAML files of Unicorn, Sitecore CLI and TDS, and the older `.item` files of TDS, in the folder and its subfolders. Links to files or folders are not followed. It prints how many templates and fields it wrote, the fields without a type, and the base templates that the folder does not have. `check` cannot be certain about the fields of a template with a missing base template. The standard template of Sitecore does not count for this.

Without any template the command fails and writes nothing. An existing file is replaced only when it is a catalog. To read a running site instead, use the script in [Axlis.Migration](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.Migration/README.md).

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
- `bin`, `obj` and `node_modules`, folders with NuGet packages, links to files or folders, and folders that start with a dot are skipped.

### Output for programs

`--json` writes the same report as JSON, with a `schemaVersion`. It also has all models with their file and line, their base models, the template ID in the code, the properties that read a field, and the properties with another model as their type.

## `axlis migrate map`

Finds the Sitecore template of each Glass Mapper or Synthesis model:

```
axlis migrate map <folder> --catalog templates.json [--file axlis-migration.json] [--json]
axlis migrate map confirm <model> <template ID or path> [--file axlis-migration.json]
axlis migrate map skip <model> [--file axlis-migration.json]
```

It compares the models of the scan with a template catalog. `catalog` makes one, and so does the script in [Axlis.Migration](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.Migration/README.md). `map` writes only the mapping file and never changes code. Keep the mapping file in source control, because it holds the decisions of your team.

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
- An interface that is only a base has none either: another model derives from it, no property returns it, no view is typed to it, and no code asks the old library for it. A `SitecoreGlassMap<T>` does not count as asking. `map` says how many it left out. An entry that a person confirmed or skipped stays.
- Properties that Glass Mapper fills from the item, such as `Id`, `Url` or `[SitecoreChildren]`, do not count for or against a template.
- Classes that may be models are listed under "May be a model", without an entry. `confirm` and `skip` accept every class and interface of the folder, by its name with the namespace.
- A new run keeps what people decided and computes everything else again. It reports a decision whose class or template is gone.
- If a confirmed or skipped class has a new name, rename its entry in the file. Delete the entry if the class is gone.
- The paths in the mapping file start at the folder of the file.
- For a folder with the name `confirm` or `skip`, write `./confirm`.

### Limits

- Of a `SitecoreGlassMap<T>`, only the template ID, field names, field IDs and imported maps are read. Other ways to configure Glass Mapper in code are not.
- An ID or a field name is read from constants and static fields of the folder. If the value is somewhere else, the model is a suggestion.

## `axlis migrate plan`

Puts the models that are not converted yet in batches. The first batch is what to do next:

```
axlis migrate plan [--file axlis-migration.json] [--size 10] [--json]
```

It scans the folder that the mapping file names, and writes nothing. The plan is new on every run, so a converted class drops out of it.

- A model comes after its base models and after the models that its properties have as their type. A converted class then refers only to converted classes. An interface stands for the classes that implement it, unless the model itself has that interface.
- Models that need each other in a circle stay in one batch, also above the limit of `--size`.
- A class with a template and the classes that derive from it stay in one batch too, because converting the base alone would leave their properties empty. A base class without a template comes first and does not tie them.
- A class below a converted class is not converted while it has a `[SitecoreType]` or properties without code, unless it has its own `[SitecoreTemplate]` of Axlis.ORM.
- Models of the same folder stay together where the order allows it.
- **Not ready**: a model of the batch still needs a template. Settle it with `map confirm` or `map skip`.
- **Review by hand**: models with their own code.
- **Named directly**: properties of other models that have a class of the batch as their type, and not an interface. The old library would try to create the converted class itself.
- **Can hold any model**: interfaces that models of the batch have themselves and also use as a property type, with the number of properties. Such a property can return a class that is not converted yet, so it needs the old library until the last class with the interface is converted.
- **Skipped, but needed**: skipped models that a planned model refers to. These references need the old library until the end.

## `axlis migrate convert`

Rewrites Glass Mapper classes to `Axlis.ORM` classes:

```
axlis migrate convert [<model> ...] [--file axlis-migration.json] [--apply] [--json]
```

Without a model it takes the next batch of the plan. It shows the changes as a diff, and writes them only with `--apply`. Commit your code first, so that you can see and undo the changes. The converted classes need a reference to `Axlis.ORM.Core` in their project, which `convert` does not add. A date property calls `Sitecore.DateUtil.ToServerTime`, so that a UTC date is in the time of the server, as with Glass Mapper. Such a class needs Sitecore, so a later move to .NET 8 has to replace the call.

A property keeps its type and reads the field in its getter:

```csharp
[SitecoreTemplate("{8F0C0A11-0000-0000-0000-000000000001}")]
public class Banner : ExtendedItem
{
    [SitecoreField("Title", FieldId = "{8F0C0A11-0000-0000-0000-000000000002}")]
    public virtual string Title
    {
        get => TryGetOverride(out string value) ? value : GetField<TextField>("Title");
        set => SetOverride(value);
    }
}
```

- **All or nothing**: a class that has one part that cannot be converted does not change. The report names each reason. A property that stayed as it is would compile and stay empty.
- A setting of `[SitecoreType]` that changes how an item is read or created, such as `EnforceTemplate`, `Cachable` or `BranchId`, blocks the class. `TemplateId`, `AutoMap` and the settings for code first do not.
- Only the converted parts of a file change. Comments, layout, line endings and encoding stay.
- A class and the classes that derive from it are converted in the same run.
- A second run changes nothing.

An `#if` inside a class blocks it, and so does a generic base class that `baseClasses` would have to replace.

If a class had a `SitecoreGlassMap<T>`, delete the map class after the conversion. The report names it.

### The class of an interface

Glass Mapper makes its own object for an interface, so often nothing asks for the class that a project has for it. Such a class is a model, as if code asked for it, when all of these are true:

- It implements a model interface, and no other model interface of the class derives from that one.
- It is not abstract or generic, and has a public constructor without parameters.
- It is the only such class of the interface, or the only one with the name of the interface without the `I`.

The class then has the entry in the mapping file, with a reason that names the interface, and the interface has none. It takes the template ID of the interface when it has no Glass Mapper attribute of its own. A decision that you made about the interface goes to the class. With several classes and no name that fits, the interface stays, its entry lists the classes, and you name one in `implementations`.

### A class for an interface

Glass Mapper can return an interface that no class implements, and `Axlis.ORM` needs a class. For such an interface with a template, `convert` writes a new file with a converted class:

```csharp
[SitecoreTemplate("{8F0C0A11-0000-0000-0000-000000000001}")]
public class CallToAction : ExtendedItem, ICallToAction
{
    // the properties of ICallToAction and of the interfaces below it
}
```

- A type of a property is written as the interface writes it where that means the same type in the new file, and with its full name where not. A type that the folder does not have, written with a part of its namespace, has no known full name. It blocks an interface whose class goes to another namespace.
- The name is that of the interface without the `I`, in its namespace and folder. To choose another one, name the class in `implementations`. A class of that name in another namespace goes to the folder that has most files of the namespace.
- The base class is the `to` of an entry in `baseClasses` that implements an interface below this one, and the most derived one of several. Without one it is `ExtendedItem`.
- A class of that name that implements the interface and that Axlis cannot create blocks the interface.
- The rules of a converted class apply to each property. One that is no field of the template stays a plain property that nothing fills, and the report says so. A method blocks the interface, and so do two properties of the same name with other types.
- `convert` never replaces a file. A project file that lists its files one by one is named in the report, so that you can add the new file.
- The interface does not change. Code that asks Glass Mapper for it still gets the object of Glass Mapper, with the same values.
- A class counts for the most derived interfaces that it has, not for the interfaces below them. So a property with a base interface is read through Glass Mapper, unless `implementations` names a class. An interface that only classes of derived interfaces implement gets no class by itself, and `implementations` gives it one.

### Values that Glass Mapper goes on to make

Some types have no form in `Axlis.ORM`: the `Image`, `Link` and `File` of Glass Mapper, classes that are not converted yet and lists of them, `Guid`, enums, dictionaries and the types of your own converters. The same goes for a value with a class, single or a list, on a field type that `Axlis.ORM` does not know, such as a list field of your project, and the report names that type. Such a property keeps its type and asks Glass Mapper for the value, so it is the same as before:

```csharp
[SitecoreField("Image", FieldId = "{8F0C0A11-0000-0000-0000-000000000003}")]
public virtual Image Image
{
    get
    {
        if (!TryGetOverride(out Image value))
        {
            SetOverride(value = GlassBridge.Read<Image>(this));
        }

        return value;
    }
    set => SetOverride(value);
}
```

- The property has to be public. One that is not blocks its class.
- A property with an interface that several classes implement, or only classes of derived interfaces, is read this way too, unless `implementations` names one.
- Such a property needs Glass Mapper. `status` counts the calls, and the old library can go only when none is left.
- When the class of a value is converted later, the report says which classes to convert again. Only the code that `convert` wrote is replaced, and code that you changed stays. Without a model, and with nothing left in the plan, `convert` looks at all classes that still call `GlassBridge.Read`.

### Field types of your project

A value of a field type that `Axlis.ORM` does not know keeps coming from Glass Mapper. The report of `convert` names each such type once, with the number of its fields among the classes of the run. If you know that a type stores its value like a known one, say so in the mapping file:

```json
"fieldTypes": [ { "type": "My List", "like": "Treelist" } ]
```

`convert` and `check` then treat a field of that type like one of the known type, in any letter case. `catalog` and `map` keep the type as it is in Sitecore. A `like` that is no known type is an error, and the message lists the known ones.

Say it only when the stored value has the same form, for example IDs separated by `|` for a `Treelist`. Axlis cannot check this. A class that was converted earlier gets the Axlis form when `convert` looks at it again.

### The bridge

As long as the site has Glass Mapper, the projects with converted classes need the package [`Axlis.ORM.Bridge.GlassMapper.Sitecore102`](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.ORM.Bridge.GlassMapper/Axlis.ORM.Bridge.GlassMapper.Sitecore102/README.md). It lets Glass Mapper return converted classes, and it has `GlassBridge.Read`. `convert` does not add it. Run its [check page](https://github.com/marioarce/Axlis/tree/develop/samples/Axlis.ORM.Bridge.GlassMapper.Samples) on your site first.

### Your own base class

A converted class derives from `ExtendedItem`. If your models have a base class of their own, write its replacement, derived from `ExtendedItem`, and name it in the mapping file. When your models have properties that Glass Mapper fills from the item, the replacement has to have them:

```csharp
public class ProjectItem : ExtendedItem, ILegacyBase
{
    // Old code uses the ID as a Guid, so the replacement does too.
    public new virtual Guid Id
    {
        get => TryGetOverride(out Guid value) ? value : Guid.TryParse(base.Id, out var id) ? id : Guid.Empty;
        set => SetOverride(value);
    }

    public virtual string Url
    {
        get => TryGetOverride(out string value) ? value : Path; // Give what your old base class gave.
        set => SetOverride(value);
    }
}
```

Each member needs the name and the type of the old one. A property that could be set needs a setter that is as accessible. A member that a model overrides has to be `virtual`.

```json
"baseClasses": [ { "from": "Site.Models.OldBase", "to": "Site.Models.ProjectItem" } ]
```

When a property has an interface as its type and several classes implement it, name the one to create. The class does not have to exist yet:

```json
"implementations": [ { "interface": "Site.Models.IStyle", "class": "Site.Models.Style" } ]
```

### What can behave differently

| Glass Mapper | Converted class |
|--------------|-----------------|
| Fills every property when it creates the object | Reads the field when the property is used |
| Replaces the initial value of a property | The initial value is removed |
| Fills each object once | An override set in memory stays with the object, also in a cache |
| A list field that the item does not have is `null` | It is an empty list |
| Reads a date with its ticks | Reads a date to the second |
| Text that is no date in a date field gives `DateTime.MinValue`, also for `DateTime?` | `DateTime?` gives `null` |
| Text that is no number in a number field throws an exception | It is `0`, or `null` for a type with `?` |

## `axlis migrate check`

Compares the `Axlis.ORM` classes of the folder with the template catalog:

```
axlis migrate check [--file axlis-migration.json] [--json]
```

It finds what the compiler cannot see, also in classes that you wrote by hand, and changes nothing. It does not build the project. It exits with 1 when there is an error, so you can use it in a build pipeline.

| Finding | Level |
|---------|-------|
| The template ID of a class is not in the catalog | Error |
| A field is not in the template or its base templates | Error |
| The field has another name now. Fields are read by name, so the property is empty | Error |
| The field class does not fit the field type, such as `BooleanField` on a text field | Error |
| `[SitecoreField]` and `GetField` name different fields | Error |
| A property with `[SitecoreField]` and no code | Error |
| A property without code, when the template has a field with its name | Error |
| A class that derives from an `Axlis.ORM` class and was not converted | Error |
| Code asks the old library for a converted class, or an old class has a property of its type | Warning |
| Two classes have the same template | Information |
| A class reads fields, but no template is known for it | Information |

The template of a class comes from `[SitecoreTemplate]`, otherwise from the mapping file. Only `GetField` calls with a name that is written in the code are compared.

Fields whose name starts with `__`, such as `__Updated`, are not reported as missing, because an export often lacks the standard template. When the catalog lacks base templates of a class, a missing field is a warning, not an error. The standard template of Sitecore does not count for this, because its fields are of Sitecore and not of the project.

A base class without a template is compared with the templates of the classes that derive from it. A field is missing only when none of them has it, and it is reported once, for the class that has the member.

## `axlis migrate status`

Counts how far the migration is:

```
axlis migrate status [--file axlis-migration.json] [--json]
```

- **Converted** are the `Axlis.ORM` classes with `[SitecoreTemplate]`. New classes that were never old models count too, because the code does not show the difference.
- The percentage is for all models except the skipped ones.
- **Calls to the old library** are those in C# files. Calls inside views are not counted, so check the views before you remove the library.
- **Calls to GlassBridge.Read** are values that Glass Mapper still makes. The old library can go only when none is left.
- `plan` and `status` say when the mapping file is out of date.

## `axlis migrate compare`

Compares two snapshots of what Glass Mapper returns for the models of a project:

```
axlis migrate compare <before.json> <after.json> [--json]
```

The [snapshot page](https://github.com/marioarce/Axlis/tree/develop/samples/Axlis.Migration.Snapshot.GlassMapper.Sitecore102) writes them on a test site: the first before the conversion, the second after it, with the new build and the bridge. Both hold content of the site, so keep them out of source control.

- The values are compared by model, item and property, at every level. The report groups the differences by model and property, shows three items for each and counts the rest. A long text is shortened around the first difference.
- A property that only the first file has is a difference: the conversion lost it. One that only the second file has is not, and is counted.
- An error that is the same in both files is no difference. It is listed, because the value is not tested.
- Models and items that only one file has are differences.
- Files that were made with another database, language or site are not compared.
- It exits with 0 without differences and with 1 otherwise. It does not decide that a difference is fine. Some are expected for a converted property: see [What can behave differently](#what-can-behave-differently).

## Exit codes

| Exit code | Meaning |
|-----------|---------|
| 0 | The command is complete, also when it lists something to check |
| 1 | The command failed, for example because a file could not be read, or `check` found an error |
| 2 | The arguments are not valid |
