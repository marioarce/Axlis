# Axlis.ORM.SitecoreApi check page

A page that checks [`Axlis.ORM.SitecoreApi.Sitecore102`](../../src/Axlis.ORM.SitecoreApi/Axlis.ORM.SitecoreApi.Sitecore102/README.md) on a real Sitecore 10.2 site. It reads items with the Sitecore API and with the package, compares them, and shows one row for each check. It creates and changes nothing in Sitecore, and it needs no configuration. Only administrators can see it.

## Run it

1. In the root of the repository, run `dotnet build samples/Axlis.ORM.SitecoreApi.Samples -c Release`. This works on any machine.
2. Copy everything in `samples/Axlis.ORM.SitecoreApi.Samples/bin/site` to the root folder of the site. That is one page and five `Axlis.ORM*` assemblies for the `bin` folder. The site restarts.
3. Log in to Sitecore as an administrator.
4. In the same browser, open `https://<your site>/AxlisSitecoreApiCheck.aspx`.
5. Afterwards, delete the page and the five assemblies again.

The page checks `/sitecore/content/Home`. You can choose items and a second site:

```
/AxlisSitecoreApiCheck.aspx?item=/sitecore/content/Home/Article|/sitecore/content/Home/News&site=other-site
```

Choose an item that has rich text with internal links, images, links and lists, and one that is not translated into all languages. Each kind of field is checked only if it has a value.

The rows that start with "Shared:" are the checks from [`Axlis.ORM.Contracts`](../../tests/Axlis.ORM.Contracts/README.md), which every item source must pass. They need an item with children. The page picks one filled field of each kind and the languages itself, and shows its choice in the row "Shared: settings".

## Read the results

| Result | Meaning |
|---|---|
| Passed | The package returns what Sitecore returns |
| Failed | Something is different, or there was an exception. The details show both values. |
| Skipped | There was nothing to check this with |
| Info | A measurement |

Known difference: Sitecore's own address of a link field and the one of the package can differ for an internal link with a query text or an anchor.
