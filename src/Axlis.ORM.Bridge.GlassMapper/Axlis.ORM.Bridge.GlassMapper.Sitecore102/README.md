# Axlis.ORM.Bridge.GlassMapper.Sitecore102

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

Lets Glass Mapper return [Axlis.ORM](https://github.com/marioarce/Axlis) model classes, so that a Sitecore site can move from Glass Mapper to Axlis class by class. Controllers, views and the classes that are not converted yet stay as they are.

The bridge is temporary. When the last class is converted and nothing asks Glass Mapper for items anymore, remove it together with Glass Mapper.

Targets `net48`, **Sitecore 10.2.x** and **Glass Mapper 5.8.178 or later** (`Glass.Mapper.Sc.102.*`, before 6.0).

> **Status: preview.** Use the [check page](https://github.com/marioarce/Axlis/tree/develop/samples/Axlis.ORM.Bridge.GlassMapper.Samples) to try it on your site.

## Install

`Sitecore.Kernel` is not on nuget.org. Add the feed of Sitecore to your `nuget.config`:

```xml
<add key="sitecore" value="https://nuget.sitecore.com/resources/v3/index.json" />
```

```
dotnet add package Axlis.ORM.Bridge.GlassMapper.Sitecore102
```

The package brings `App_Config/Include/Axlis/Axlis.ORM.Bridge.GlassMapper.config`. If your project does not take files from packages, add it yourself:

```xml
<configuration>
  <sitecore>
    <services>
      <configurator type="Axlis.ORM.Bridge.GlassMapper.BridgeConfigurator, Axlis.ORM.Bridge.GlassMapper.Sitecore102" />
    </services>
    <pipelines>
      <glassMapper.createResolver>
        <processor type="Axlis.ORM.Bridge.GlassMapper.AddBridgeSteps, Axlis.ORM.Bridge.GlassMapper.Sitecore102" />
      </glassMapper.createResolver>
      <glassMapper.getGlassLoaders>
        <processor type="Axlis.ORM.Bridge.GlassMapper.AddConvertedClasses, Axlis.ORM.Bridge.GlassMapper.Sitecore102" />
      </glassMapper.getGlassLoaders>
    </pipelines>
  </sitecore>
</configuration>
```

Loading converted classes needs no code. The configurator also registers the services of [`Axlis.ORM.SitecoreApi.Sitecore102`](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.ORM.SitecoreApi/Axlis.ORM.SitecoreApi.Sitecore102/README.md), unless your site did already.

## What it does

A converted class is a class that derives from `ExtendedItem`. When the site starts, the bridge finds all of them and gives Glass Mapper a normal configuration for each, made from `[SitecoreTemplate]` and `[SitecoreField]`. It creates the objects itself, and leaves everything else to Glass Mapper.

| Need | Who answers |
|---|---|
| Create the object | The bridge |
| Missing items, languages without a version, `EnforceTemplate`, the cache | Glass Mapper |
| `InferType` | The bridge, if a converted class fits. Glass Mapper, if not. |
| `Editable`, `RenderImage`, `RenderLink`, edit frames and saving | Glass Mapper, with the configuration |

With `InferType`, a converted class with the template of the item is used if it fits the requested type. If several fit, the first by full name is used, and a warning in the log names them. Base templates do not count, as in Glass Mapper.

## Values that Glass Mapper makes

A converted class can keep a property with a type that only Glass Mapper knows: its `Image`, `Link` and `File`, a class that is not converted yet, or a type with a converter of your project.

```csharp
using Axlis.ORM.Bridge.GlassMapper;

[SitecoreField("Image")]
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

`GlassBridge.Read` runs the converter that Glass Mapper chose for the property, so the value is the same as before. `SetOverride` keeps it, so that code can change a link or an image in place.

- **A model without an item**, for example in a unit test, returns the default value.
- **An item from another source**, such as GraphQL, causes an `InvalidOperationException` that names the property.
- **Such a property needs Glass Mapper until the end.** Replace the calls before you remove it.

## Warnings in the log

They start with `Axlis.ORM.Bridge.GlassMapper:`.

| Warning | What to do |
|---|---|
| A class still has a Glass Mapper configuration | Remove its `SitecoreGlassMap` or its Glass Mapper attributes. The bridge ignores them. |
| An ID is not an ID | Correct the attribute that is named |
| Several classes have the same template | Ask for the class itself, or give only one class the template |
| Some types of an assembly cannot be read | An assembly that it needs is missing in `bin`. A class that was not found at start still works when it is asked for, but not with `InferType`. |

## Limits

- A converted class needs a public constructor without parameters. Parameters for a constructor cause an exception.
- Only public properties with the Axlis `[SitecoreField]` are known to Glass Mapper. Properties without a public setter are not saved.
- Rich text cannot be saved, as in Glass Mapper, which allows it only with its setting for raw text.
- A new name for an item cannot be saved through a converted class.
- An object in the Glass Mapper cache reads its fields when they are used, with the user who loaded it first. Do not use this cache for items that not every visitor may read.
- A class that is also a search document has to be tested by hand.
- If your site has its own class in place of `CreateConcreteTask`, it must derive from it.

See the [Axlis repository](https://github.com/marioarce/Axlis) for full documentation.
