# Templates Guide

Axlis uses hand-written POCO classes — one per Sitecore template — that derive from `ExtendedItem`. They are plain C# classes with no IL weaving, no reflection overhead beyond the initial `Activator.CreateInstance`, and no code generation required (though [SitecoreTemplate] / [SitecoreField] attributes are codegen-ready for a future generator).

---

## Defining a template

```csharp
using Axlis.ORM.Attributes;
using Axlis.ORM.Core;
using Axlis.ORM.Core.FieldTypes;

[SitecoreTemplate("{6D1CD897-1936-4A3A-A511-289A94C2A7B1}")]
public class ArticlePage : ExtendedItem
{
    [SitecoreField("Title")]
    public TextField Title => GetField<TextField>("Title");

    [SitecoreField("Body")]
    public TextField Body => GetField<TextField>("Body");

    [SitecoreField("Hero Image")]
    public ImageField HeroImage => GetField<ImageField>("Hero Image");

    [SitecoreField("Tags")]
    public MultilistField Tags => GetField<MultilistField>("Tags");
}
```

### Rules
- Inherit from `ExtendedItem` (which inherits `BaseItem : IBaseItem`).
- Decorate the class with `[SitecoreTemplate("guid")]` — use the raw Sitecore template GUID.
- Each field property calls `GetField<TField>("Sitecore field name")` and returns the field type.
- Field names are **case-insensitive** at lookup time.
- Properties are usually `get`-only: the underlying `Item` holds the data. See below for settable ones.

---

## Field types

| Type | Use for | Key members |
|---|---|---|
| `TextField` | Single-line text, multi-line text, rich text | `Value` (`string?`) |
| `ImageField` | Image | `Value` with `AlternativeText` and `Sources.Small`, the address of the image |
| `MultilistField` | Multilist, Treelist, Checklist | `Ids`, `As<T>()` for the items as models |
| `ItemReferenceField` | Droptree, Droplink | `Value` with `Id`, `Name`, `Path`, `Url` and more, `AsItem<T>()` for the item as a model |
| `HyperlinkField` | General Link | `Value` with `Href`, `Text`, `Linktype`, `Title`, `Target`, `Anchor`, `Class`, `Querystring` |
| `BooleanField` | Checkbox | `Value` (`bool`) |
| `FileField` | File | `Src` |
| `IntegerField` | Integer | `Value` (`int?`) |
| `NumberField` | Number | `Value` (`decimal?`) |
| `DateField` | Date, Datetime | `Value` (`DateTime?`) |
| `NameValueListField` | Name Value List | `Value` (`NameValueCollection`) |

All field types inherit `BaseField` and expose `FieldName`, `RawValue`, and `IsEmpty`. `InnerField` has everything that the source returned, for example `InnerField.Width` and `InnerField.Height` of an image.

### Accessing field values

```csharp
var article = await _facade.GetItemByPathAsync<ArticlePage>("/content/articles/my-article");

string? title   = article?.Title.Value;
string? imgSrc  = article?.HeroImage.Value?.Sources.Small;
bool    isEmpty = article?.Title.IsEmpty ?? true;

// The referenced items, as models of a class you choose
foreach (var tag in article?.Tags.As<TagItem>() ?? [])
    Console.WriteLine(tag.Name);
```

---

## Properties with plain .NET types

A property can have a plain type instead of a field type. This helps when existing code already uses the class:

```csharp
public string? Title => GetField<TextField>("Title");
public bool IsActive => GetField<BooleanField>("IsActive");
public int Columns => GetField<IntegerField>("Columns");
public decimal? Price => GetField<NumberField>("Price");
public DateTime? StartDate => GetField<DateField>("StartDate");
```

- The conversion never throws. Without a usable value, `int?`, `decimal?` and `DateTime?` give `null`, and `int`, `decimal` and `DateTime` give their default.
- `NumberField` also converts to `double` and `float`.
- Numbers use a point as the decimal separator, whatever the culture of the server.
- A date that ends in `Z` is in UTC. Any other date has `DateTimeKind.Unspecified`.

### Settable properties

`SetOverride` keeps a value in the object, and `TryGetOverride` reads it:

```csharp
public string? Title
{
    get => TryGetOverride(out string? value) ? value : GetField<TextField>("Title");
    set => SetOverride(value);
}
```

The value belongs to that one object. The item, other objects of the same item and Sitecore do not change. `null` is a value too.

### Field IDs

`[SitecoreField("Title", FieldId = "{...}")]` can record the ID of the field, for tools. Fields are still read by name.

---

## Inheriting templates

Model inheritance is straightforward:

```csharp
[SitecoreTemplate("{...}")]
public class BasePage : ExtendedItem
{
    [SitecoreField("Page Title")]
    public TextField PageTitle => GetField<TextField>("Page Title");
}

[SitecoreTemplate("{...}")]
public class ArticlePage : BasePage
{
    [SitecoreField("Body")]
    public TextField Body => GetField<TextField>("Body");
}
```

---

## Built-in templates

Axlis ships with commonly used Sitecore system templates in `Axlis.ORM.Core`:

| Class | Sitecore template |
|---|---|
| `DictionaryEntry` | `/sitecore/templates/System/Dictionary/Dictionary entry` |
| `DictionaryFolder` | `/sitecore/templates/System/Dictionary/Dictionary` |
| `Folder` | `/sitecore/templates/Common/Folder` |

---

## Template IDs

The `[SitecoreTemplate]` attribute accepts either:
- A raw GUID string: `"{6D1CD897-1936-4A3A-A511-289A94C2A7B1}"`
- The template name (used for documentation; not currently used for runtime lookup)

A static `TemplateId` convention is recommended for use with `Axes.GetChildren`:

```csharp
[SitecoreTemplate("{6D1CD897-1936-4A3A-A511-289A94C2A7B1}")]
public class ArticlePage : ExtendedItem
{
    public static readonly string TemplateId = "{6D1CD897-1936-4A3A-A511-289A94C2A7B1}";

    // ... fields
}

// Usage with Axes
var articles = page?.Axes.GetChildren(i =>
    string.Equals(i.InnerItem?.Template?.Id, ArticlePage.TemplateId,
        StringComparison.OrdinalIgnoreCase));
```

---

## Codegen readiness

The `[SitecoreTemplate]` and `[SitecoreField]` attributes are designed so a future Roslyn source generator or CLI tool can:
- Discover all template classes in an assembly via reflection on `[SitecoreTemplate]`.
- Enumerate fields via `[SitecoreField]` without parsing source code.
- Generate typed accessor classes or client-side stubs.

No generator exists today — all templates are hand-written. The attribute contract is stable and will not change.
