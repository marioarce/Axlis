# Axlis.ORM.Core

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

Domain model and ORM core for [Axlis.ORM](https://github.com/marioarce/Axlis), the Sitecore Headless GraphQL ORM.

Targets `netstandard2.0` + `net8.0`. On `netstandard2.0` it has the model classes, field types and built-in templates, without `ItemConverter` and the types that read GraphQL responses.

## Install

```
dotnet add package Axlis.ORM.Core
```

## What's included

**Domain model**
- `Item` — de-branded Sitecore item with `Id`, `Name`, `Path`, `Version`, `Fields`, `Template`, `Parent`, `Children`
- `ItemTemplate` / `ItemTemplateField` — template and field metadata
- `IItemReader` / `ItemFieldValues` — for writers of an item source that has the item at hand: an `Item` with a reader gets each part on first use and keeps it

**Field types**
- `TextField` — single-line, multi-line, rich text (`Value`)
- `ImageField` — `Value` with `AlternativeText` and `Sources.Small`, the address of the image
- `MultilistField` — `Ids`, `As<T>()` for the items as models
- `ItemReferenceField` — `Value` with `Id`, `Name`, `Path`, `Url` and more, `AsItem<T>()` for the item as a model
- `HyperlinkField` — `Value` with `Href`, `Text`, `Linktype`, `Title`, `Target`, `Anchor`, `Class`, `Querystring`
- `BooleanField` — `Value`
- `FileField` — `Src`
- `IntegerField`, `NumberField`, `DateField`, `NameValueListField` — `Value`

`TextField`, `BooleanField` and the four above convert to plain .NET types, so a property can be a `string` or an `int`. See the [Templates Guide](https://github.com/marioarce/Axlis/blob/main/docs/orm/Templates.md).

**ORM base classes**
- `ExtendedItem` — base class for all strongly-typed template POCOs; exposes `Axes`, `GetCacheKeyValue()`, and `GetField<TField>()`. Missing parents and children are loaded by the item's own loader (`Item.Loader`).
- `BaseItem` — lightweight base wrapping a raw `Item`; for non-Axes use cases.
- `AxesAdapter` — Synthesis-style `Parent`, `Children`, `Siblings`, `GetChildren<T>`, `GetDescendants<T>`, `ClosestParent<T>`. The typed ones return only items of the template of `T`; `IsOfTemplate<T>()` checks one item
- `page.As<BaseTitle>()` — the same item as a model of another class, such as one of a base template. Nothing is read again, except base templates that are not known yet. `null` if the item is not of the template of `T`, or if its base templates could not be loaded

**Conversion**
- `ItemConverter` — maps `GraphQLItemData` JSON responses to `Item` graphs, including nested parents and children

**Built-in templates**
- `DictionaryEntry`, `DictionaryFolder` — `/sitecore/templates/System/Dictionary/*`
- `Folder` — `/sitecore/templates/Common/Folder`

## Defining a template

```csharp
[SitecoreTemplate("{6D1CD897-1936-4A3A-A511-289A94C2A7B1}")]
public class ArticlePage : ExtendedItem
{
    [SitecoreField("Title")]
    public TextField Title => GetField<TextField>("Title");

    [SitecoreField("Hero Image")]
    public ImageField HeroImage => GetField<ImageField>("Hero Image");
}
```

See the [Templates Guide](https://github.com/marioarce/Axlis/blob/main/docs/orm/Templates.md) and the [Axlis repository](https://github.com/marioarce/Axlis) for full documentation.
