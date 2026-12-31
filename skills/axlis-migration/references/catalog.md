# The template catalog

The catalog is a JSON file with the templates of the project and their fields. Mapping and checking compare the code with it, so it has to be as new as the templates.

## From serialized items

Use this when the repository has the templates as Unicorn, Sitecore CLI or TDS files. Name the folder that holds them: the tool `migrate_catalog`, or `axlis migrate catalog <folder>`.

Report what the result lists: fields without a type, and base templates that the folder does not have. A missing base template makes the check less certain.

## From a running site

Use this when the templates are not in the repository. Ask a person to run the script `Export-TemplateCatalog.ps1` of the `Axlis.Migration` package with Sitecore PowerShell Extensions, as an administrator. It only reads items. Its use is described in the [README of Axlis.Migration](https://github.com/marioarce/Axlis/blob/develop/src/Axlis.Migration/README.md). Do not connect to a site yourself for this.
