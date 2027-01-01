# Axlis.ORM.Bridge.GlassMapper check page

A page that checks [`Axlis.ORM.Bridge.GlassMapper.Sitecore102`](../../src/Axlis.ORM.Bridge.GlassMapper/Axlis.ORM.Bridge.GlassMapper.Sitecore102/README.md) on a real Sitecore 10.2 site. It loads the same items through Glass Mapper with a class before and after its conversion, and compares them. Only administrators can use it.

**Use a test site.** The page creates its own items, changes them, and publishes them from `master` to `web`. It touches only folders with the name `AxlisGlassBridge`, in `/sitecore/content`, `/sitecore/media library` and `/sitecore/templates/User Defined`.

## Run it

1. In the root of the repository, run `dotnet build samples/Axlis.ORM.Bridge.GlassMapper.Samples -c Release`. This works on any machine.
2. Copy everything in `samples/Axlis.ORM.Bridge.GlassMapper.Samples/bin/site` to the root folder of the site.
3. Only if the site does not have Glass Mapper, copy everything in `bin/site-glass`, too. It starts Glass Mapper, and a site must not start it twice.
4. Log in to Sitecore as an administrator.
5. In the same browser, open `https://<your site>/AxlisGlassBridgeCheck.aspx` and choose "Create test items and run". Every run creates the items again.
6. Afterwards, choose "Delete test items", and delete the files again.

## What it checks

| Group | Check |
|---|---|
| Class, Values, Dates | The converted class comes back, with the values of the Glass class. Dates in UTC and without a time zone. |
| Lists | Converted classes in a list of a class that is not converted |
| InferType | From an interface, from a base class and from the class itself |
| Base class | A replacement for a base class of a project, in `BaseClass.cs`: its members, its children and parent, and a model made by hand |
| Glass values | The same image, link, file, ID, class that is not converted and list of it. A change in a link stays. |
| Missing items | `null` in the same cases: no item, no version, another template |
| Lazy loading | Every option of Glass Mapper |
| Page | A controller and a view that are the same for both classes give the same HTML |
| Editing | The same HTML in editing mode: a text of the model, through an interface and of a nested item, an image, a link and an edit frame |
| Saving | Only the changed text is different in Sitecore. Rich text gives the same result. |
| Cache | The same object again, and the new content after a publish |
| Time | A measurement |
