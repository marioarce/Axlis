# Axlis snapshot page

A page that writes what Glass Mapper returns for the models of a Sitecore 10.2 site. Take one snapshot before you convert the classes and one after it. The two files show what the conversion changed. Only administrators can use the page.

It references Sitecore and Glass Mapper only, no Axlis package, because the first snapshot is made before the site has Axlis. The page saves nothing in Sitecore, but the getters of your classes run.

**The file has content of the site.** Use a test site, keep the file out of source control and of shared folders, and delete the page after the migration.

## Install

1. In the root of the repository, run `dotnet build samples/Axlis.Migration.Snapshot.GlassMapper.Sitecore102 -c Release`. This works on any machine.
2. Copy everything in `samples/Axlis.Migration.Snapshot.GlassMapper.Sitecore102/bin/site` to the root folder of the site.
3. Log in to Sitecore as an administrator, and in the same browser open `https://<your site>/AxlisSnapshot.aspx`.

## Two runs

1. **Before the conversion:** choose the mapping file, `axlis-migration.json`, take the snapshot and download it.
2. Convert the classes, and deploy the new build with the bridge.
3. **After the conversion:** choose the first file as the earlier snapshot. The page takes the models, items and settings from it. Download the second file.

The page also says whether the second file is the same as the first one. Two runs without a change in between give the same file.

The file has no class names, so the page lists the class it loaded for each model, and counts the Axlis classes. A second run with none of them has tested no converted class, and the page says so. A run that loads no model gives an error and no file, and so does a text to replace that is in no model name.

## What is in the file

- For each model, the items with its template below the root: half of the number from those with the most filled fields, the rest from those with the fewest. A model without an item is listed on the page, because it is not tested.
- Every public property with a getter and without parameters. A getter that throws gives its error, and the page goes on.
- Models inside models two levels deep, and lists up to 50 elements. Below that, the file has `cut`. A model that is already open further up is `cut`, too.
- IDs as upper case text, the form in which an Axlis class gives its ID.

## Converted classes

A class that derives from `ExtendedItem` has members of its own, such as `Id`, `Name`, `Path` and `Axes`. They are left out, except those that the earlier snapshot has for the model.

The run stops after 4 minutes and names the model. Take fewer items, or name the models for each run.

## Check with the sample classes

With the [bridge check page](../Axlis.ORM.Bridge.GlassMapper.Samples/README.md) on the site and its test items created, choose `bridge-samples.axlis-migration.json` and the root `/sitecore/content/AxlisGlassBridge`. Its classes have another namespace after their conversion, so for the second run, replace `.Before.` with `.After.`. The two files have to be the same.
