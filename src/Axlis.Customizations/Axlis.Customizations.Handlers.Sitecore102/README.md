# Axlis.Customizations.Handlers.Sitecore102

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

Sitecore request handler customizations for [Axlis.Customizations](https://github.com/marioarce/Axlis), compiled against **Sitecore 10.2.x** (`Sitecore.Kernel` + `Sitecore.Web`, both `[10.2.0,10.3.0)`).

Targets `net48`. This is a Sitecore-version-gated package by design — a future Sitecore 10.3/10.4/etc. line ships as a sibling package (`Axlis.Customizations.Handlers.SitecoreXXX`), not a wider version range on this one.

## What's in here

- `MissingMediaRequestHandler` — a replacement for the stock Sitecore media request handler (`Sitecore.Resources.Media.MediaRequestHandler`) that answers a media request it cannot serve with an **in-place plain-text 404** and never with a redirect. No code path in the handler uses `Response.Redirect` or `Response.End`, both of which end a request by throwing `ThreadAbortException` (documented ASP.NET behaviour), so a missing-media request cannot surface one.

| Media request | Response |
|---|---|
| Cannot be parsed as a media request | The handler returns `false` without writing anything. This package adds no behavior for this case. |
| Does not resolve with security enforced (the media does not exist, **or the requesting user may not read it**, or a language/version does not match) | `404`, `text/plain`, body `Not Found`, `Cache-Control: no-cache`. No redirect. |
| Resolves, but has no content (for example a media item without a blob) | The same `404`. |
| Resolves with content | Passed to the stock handler **unchanged** — caching, conditional requests, resizing and streaming behave as they did before. |

## Behavior change — read before installing

**Media that the requesting user is not allowed to read returns `404`, not a login redirect.** From the handler's point of view a media item hidden by security and a media item that does not exist are indistinguishable when security is enforced, and this package deliberately answers both the same way. If your site relies on an unauthenticated request for protected media being redirected to a login page, this package changes that, and you should not install it without a plan for it.

The reason for a `404` is available in debug logs only (see the checklist) and is never written to the response.

## Install

This package depends on `Sitecore.Kernel` and `Sitecore.Web`, which are not on nuget.org. Add Sitecore's public feed to your own `nuget.config` (or global NuGet sources) before restoring:

```xml
<packageSources>
  <add key="sitecore" value="https://nuget.sitecore.com/resources/v3/index.json" />
</packageSources>
```

```
dotnet add package Axlis.Customizations.Handlers.Sitecore102
```

## Manual setup (required — installing the package registers nothing)

The handler is selected by IIS/ASP.NET from the real `Web.config`, **not** from Sitecore's `App_Config/Include` layering, so a Sitecore config patch cannot register it.

A commented snippet ships as `content/Setup/WebConfigHandlerSnippet.xml.template` inside the package (inert — the `.template` suffix keeps it from being picked up by anything). In short:

1. Find the entry in your `Web.config` that registers `Sitecore.Resources.Media.MediaRequestHandler` — match it by its `type`. Look in `<system.webServer><handlers>` and, if your `Web.config` also has one, `<system.web><httpHandlers>`.
2. Change **only** its `type` attribute. Do **not** add a second entry, and keep that entry's existing `verb`, `path`, `name`, `preCondition` and any other attributes as they are — they are your installation's own, and this package does not restate them.

```
Before: type="Sitecore.Resources.Media.MediaRequestHandler, Sitecore.Kernel"
After:  type="Axlis.Customizations.Handlers.MissingMediaRequestHandler, Axlis.Customizations.Handlers.Sitecore102"
```

3. Make sure `Axlis.Customizations.Handlers.Sitecore102.dll` is in the site's `bin` folder.

**Rollback:** restore the original `type`.

## Verify (manual — see "Testing" below)

Do this on a real Sitecore 10.2.x instance before deploying, and record the result **before** step 1 of setup (the baseline) so you have something to compare against:

1. **Baseline, handler not yet registered.** For each case below, request the media URL with a client that shows the raw response (for example `curl -i`, no redirect following) and write down the status code, any `Location` header, and what the Sitecore log and your error monitoring record: (a) media that exists and is readable, (b) a media path that does not exist, (c) a media item with no content, (d) media the anonymous user may not read.
2. **Register the handler**, then repeat all four requests.
3. **Readable media is unchanged.** (a) returns the same status, content type and caching headers as in the baseline, and a conditional request (`If-None-Match` / `If-Modified-Since`) still yields `304`.
4. **The three non-servable cases return the in-place 404.** (b), (c) and (d) return `404`, `text/plain`, body `Not Found`, with **no** `Location` header.
5. **No `ThreadAbortException`** is recorded for (b), (c) or (d), in the Sitecore log or in error monitoring.
6. **Media that is not stored in the database still serves.** If your site has file-system-backed media, or a custom media provider, request one and confirm `200`. The handler decides "has content" with `MediaData.HasContent`; this step is what proves that decision matches your installation.
7. **Debug logging.** Set the `Axlis.Customizations.Handlers.MissingMediaRequestHandler` logger to `Debug` and confirm each 404 logs a reason (`NotFound`, `NotAccessible`, `NoContent`, or `Unclassified`).

## Known limitations

- **Two lookups on every served request.** To decide whether to answer in place, the handler resolves the media itself and then delegates to the stock handler, which resolves it again. The result is correct and the second lookup is normally a cache hit, but it is extra work on every media request. Measure it on your own traffic.
- **"Has content" is `MediaData.HasContent`.** Anything that serves media content by a route this property does not reflect would be answered with a `404`. Verification step 6 exists to catch that.
- **The reason is not in the response.** A restricted item and a missing item look identical to the client; this is intentional.
- **Sitecore 10.2.x only**, by the version range above.

## Non-goals

- Rendering a site's own 404 page (a loopback or `Server.Transfer` mode). This handler writes a minimal plain-text 404 only.
- Changing how media that resolves with content is served, cached, resized or streamed.
- Catching or resetting `ThreadAbortException` raised by other code.

## Testing

The decision logic and the response contract are pure and live in [`Axlis.Customizations.Abstractions`](../Axlis.Customizations.Abstractions/README.md) (`MediaAvailabilityClassifier`, `MissingMediaResponseDefaults`), where they are covered by automated tests. The handler itself is inherently coupled to Sitecore's media pipeline, `SecurityDisabler`, and `HttpContext`, none of which run outside a real Sitecore instance, and there is no Sitecore FakeDb (or equivalent) in this project's toolchain. This package is therefore verified manually per the checklist above before each release.

See the [Axlis repository](https://github.com/marioarce/Axlis) for full documentation.
