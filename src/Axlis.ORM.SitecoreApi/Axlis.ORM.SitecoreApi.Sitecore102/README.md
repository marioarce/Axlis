# Axlis.ORM.SitecoreApi.Sitecore102

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

Reads items for the [Axlis.ORM](https://github.com/marioarce/Axlis) model classes through the Sitecore API, for sites on .NET Framework 4.8. The same model classes work in a headless application, where `Axlis.ORM` reads them with GraphQL.

Targets `net48` and **Sitecore 10.2.x** (`Sitecore.Kernel` `[10.2.0,10.3.0)`). Other Sitecore versions get their own package with the same namespace, so a Sitecore upgrade changes the package reference and no code.

> **Status: preview.** The package compiles against Sitecore 10.2.0. It has not run on a real site yet. Use the [check page](https://github.com/marioarce/Axlis/tree/develop/samples/Axlis.ORM.SitecoreApi.Samples) to try it on yours.

## Install

`Sitecore.Kernel` is not on nuget.org. Add the feed of Sitecore to your `nuget.config`:

```xml
<add key="sitecore" value="https://nuget.sitecore.com/resources/v3/index.json" />
```

```
dotnet add package Axlis.ORM.SitecoreApi.Sitecore102
```

Besides `Sitecore.Kernel`, the package needs only `Axlis.ORM.Core` and `Axlis.ORM.Abstractions`. It brings no shared library in another version than Sitecore does.

## Set up

Register the services in a configurator:

```csharp
using Axlis.ORM.SitecoreApi;
using Microsoft.Extensions.DependencyInjection;
using Sitecore.DependencyInjection;

public class AxlisConfigurator : IServicesConfigurator
{
    public void Configure(IServiceCollection serviceCollection) => serviceCollection.AddAxlisORMSitecoreApi();
}
```

Then add the configurator with a file in `App_Config/Include`. The package adds no configuration itself.

```xml
<configuration>
  <sitecore>
    <services>
      <configurator type="MySite.AxlisConfigurator, MySite" />
    </services>
  </sitecore>
</configuration>
```

## Use

```csharp
public class ArticleController : Controller
{
    private readonly ISitecoreFacadeSync _sitecore;

    public ArticleController(ISitecoreFacadeSync sitecore) => _sitecore = sitecore;

    public ActionResult Index()
    {
        var article = _sitecore.GetItemByPath<ArticlePage>("/sitecore/content/Home/Article");
        var danish = _sitecore.GetItem<ArticlePage>(new ItemRequest("/sitecore/content/Home/Article") { Language = "da-DK" });
        // ...
    }
}
```

If you have a Sitecore item already, `SitecoreApiItemSource.Wrap` makes an item for the models from it:

```csharp
var item = source.Wrap(Sitecore.Context.Item);
var article = item == null ? null : new ArticlePage(item);
```

`SitecoreApiItemSource.Unwrap` is the way back, for code that needs the Sitecore item of a model:

```csharp
Sitecore.Data.Items.Item? sitecoreItem = SitecoreApiItemSource.Unwrap(article?.InnerItem);
```

It returns `null` for an item that does not come from the Sitecore API.

`SitecoreApiItemSource` also implements `IItemSource`. Its asynchronous methods do their work on the thread of the caller and return a completed task.

## What you get

| Part of the request | If it is not set |
|---|---|
| `Database` | The current database, then the current content database |
| `Language` | The current language |
| `Site` | The current site, if there is one |
| `Version` | The latest version |

- **A name that does not exist** throws `ArgumentException`. Without a Sitecore context, for example in a scheduled job, `Database` and `Language` must be set, or the call throws `InvalidOperationException`. There is no silent fallback to `web`.
- **`null`** means that the item does not exist, that the user may not read it, or that it has no version in the language. Children and referenced items without a version in the language are left out for the same reason. The parent is always there, because folders often exist in one language only.
- **Other exceptions are not hidden.** `ISitecoreFacade` returns `null` for errors, because it calls a network. Here an exception is a real fault.
- **Fields are read when you use them**, and each one is read once. `ItemRequest.Shape` makes no difference.
- **Rich text** goes through the `renderField` pipeline without editing markup, so the steps of your project run too.
- **Links** have the address in `Value.Href`. It is empty if the target does not exist. The text stays empty if the editor left it empty. It is not replaced by the name of the target.
- **Referenced items:** use `AsItem<T>()` or `As<T>()`. They read only what you use. `ItemReferenceField.Value` copies all fields of the target, so it reads all of them.

## Do not share models between users or requests

A model reads its parts later with the user, site, language and database from when it was made. So it gives the same result on another thread or after a switch. It also means that a model must not outlive the request:

- Do not keep models in static fields or in a cache.
- Do not pass a model that one user got to another user. The other user would see what the first one may read.

## Not supported yet

- Queries and search
- Writing to Sitecore
- Helpers for views, and editing in the Experience Editor
- `ISitecoreFacade`, the asynchronous facade with cache and diagnostics. It targets .NET 8 only.

See the [Axlis repository](https://github.com/marioarce/Axlis) for full documentation.
