# Axlis.Customizations.Abstractions

![Axlis Banner](https://raw.githubusercontent.com/marioarce/Axlis/refs/heads/main/assets/banner.png)

Shared, Sitecore-free contracts and constants for the [Axlis.Customizations](https://github.com/marioarce/Axlis) family — Sitecore field type, Shell control, and request handler customizations.

Targets `netstandard2.0` + `net8.0`. Zero third-party dependencies — safe to reference from any project tier, including non-Sitecore tooling.

## What's in here

- `AxlisControlConstants` — the `controlSources` markup prefix (`Axlis`) and the query-source token (`query:`) shared across every customization in the family.
- `MediaAvailability`, `MediaAvailabilityClassifier` — pure decision logic that maps the outcome of media lookups (resolved with security, resolved ignoring security, has content) to `Available` / `NotFound` / `NotAccessible` / `NoContent` / `Unclassified`. `Unclassified` is the zero value, so a default value can never be mistaken for servable media. Used by `Axlis.Customizations.Handlers.Sitecore102`, which performs the Sitecore lookups and passes the results in, so this logic is unit-tested without a Sitecore instance.
- `MissingMediaResponseDefaults` — the status code (`404`), content type (`text/plain`) and body (`Not Found`) of the in-place response written for a media request that cannot be served.

This package is deliberately thin today: it holds only what's genuinely Sitecore-independent. `Axlis.Customizations.Controls.Sitecore102`'s `QueryableTreeList` still depends directly on `Sitecore.Web`/`Sitecore.Kernel` for its own parsing (see that package's README) — nothing was reimplemented here just to keep this package "busy." Expect this package to grow real logic as future customizations (`Axlis.Customizations.{xyz}`) find genuinely shared, Sitecore-free needs.

## Install

```
dotnet add package Axlis.Customizations.Abstractions
```

See the [Axlis repository](https://github.com/marioarce/Axlis) for full documentation.
