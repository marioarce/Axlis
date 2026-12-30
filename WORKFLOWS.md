# WORKFLOWS.md — Axlis (Repository-Wide SOPs)

Four standard operating procedures for the recurring task categories in this repo. These are repo-wide; each project also has its own `WORKFLOWS.md` with narrower, project-scoped procedures. Follow `CLAUDE.md` at the same directory level for the standards referenced below (coding style, de-branding, GitFlow).

---

## SOP 1 — Adding a New Field Type or Built-In Template

**When to use:** A new Sitecore field type needs a typed wrapper (like `TextField`, `ImageField`), or a new built-in template (like `DictionaryEntry`, `Folder`) needs to ship in `Axlis.ORM.Core`.

1. **Branch.** `git checkout develop && git pull && git checkout -b feature/<issue>-<short-description>`.
2. **Contract first (`Axlis.ORM.Abstractions`).** If this is a new field *type* (not just a new built-in template), add the interface under `Fields/` (e.g. `INewField : IBaseField`). Keep it `netstandard2.0`-safe — no `net8.0`-only members.
3. **Implementation (`Axlis.ORM.Core`).**
   - Field types: add the class under `FieldTypes/`, deriving from `BaseField`, following the existing constructor pattern that takes an `ItemTemplateField`.
   - Built-in templates: add the class under `Templates/<Category>/`, deriving from `ExtendedItem`, decorated with `[SitecoreTemplate("{guid}")]`, with properties using `[SitecoreField]` + `GetField<TField>(name)`.
4. **Wire conversion if needed.** If the new field type requires new GraphQL data (new scalar, new sub-object), extend `GraphQLFieldData` and the corresponding `ConvertField` mapping in `ItemConverter.cs` — see [`src/Axlis.ORM.Core/ItemConverter.md`](src/Axlis.ORM.Core/ItemConverter.md) before touching this file, it's a fragile zone.
5. **Tests.** Add a test class under `tests/Axlis.ORM.Core.Tests/FieldTypes/` (or `Templates/`) mirroring the existing pattern (`BooleanFieldTests.cs`, `MultilistFieldTests.cs`, etc.). Cover: normal value, null/missing field (must return the `Empty` sentinel, never throw), and — for reference-style fields — the lazy-target-loading flag (`isTargetItemLoaded` / `isTargetItemsLoaded`).
6. **XML docs.** Every new public type/member needs a doc comment — the build fails on missing docs (`GenerateDocumentationFile`).
7. **De-branding sweep.** Grep the diff for the banned terms in root `CLAUDE.md` §2 before committing.
8. **Build + test gate.** `dotnet build Axlis.ORM.sln --configuration Release` (0 warnings/errors) then `dotnet test Axlis.ORM.sln --configuration Release`.
9. **Commit + PR.** Conventional Commit with issue scope, e.g. `feat(#N): add DateField type with timezone-safe parsing`. PR → `develop`, body includes `Closes #N`.

---

## SOP 2 — Modifying or Fixing a Bug in the Data Pipeline

**When to use:** A bug report or change request touches any part of the request path: `SitecoreFacade` → `SitecoreItemCacheManager` → `ISitecoreService` → `IGraphQLTransport` → `ItemConverter`.

This is the highest-blast-radius category of change in the repo — a regression here silently corrupts data for every downstream consumer, since the ORM is a pure pass-through data layer with no business logic to catch bad output.

1. **Branch.** `feature/<issue>-<short-description>` from `develop` (or `fix/<issue>-...` locally if you prefer, but the PR still targets `develop` per GitFlow).
2. **Reproduce with a failing test first.** Identify which layer actually owns the bug before touching code:
   - Wrong/missing data in the typed POCO → likely `ItemConverter` or a field type's constructor.
   - Cache returning stale or wrong item → `SitecoreItemCacheManager` (check key normalization: ID vs. path, case-sensitivity — it uses `StringComparer.OrdinalIgnoreCase` in indexing).
   - Wrong item for a valid path/ID, or unhandled GraphQL error → `SitecoreService` / `HttpGraphQLTransport`.
   - Add the failing test in the matching `*.Tests` project (`Axlis.ORM.Core.Tests`, `Axlis.ORM.GraphQL.Tests`, or `Axlis.ORM.Tests`) *before* the fix, so the diff proves the bug existed and is now closed.
3. **Fix at the correct layer — do not patch symptoms downstream.** Example: if `ItemConverter` mis-maps a field, fix `ItemConverter`, don't add a workaround in `SitecoreFacade.MapToTyped<T>`.
4. **Respect the exception-bubbling contract.** Do not add a `try/catch` in `Core` or `GraphQL` layers to "handle" the bug quietly — `SitecoreFacade` is the only layer that swallows and converts to `null`/`AxlisResult`. See root `CLAUDE.md` §3.
5. **Check both API flavors.** If the bug is reachable via `ISitecoreFacade`, verify both the Clean (`Get*Async<T>`) and Rich (`Get*WithResultAsync<T>`) methods are fixed and tested — they share the same underlying call but are separate code paths in `SitecoreFacade`.
6. **Regression-test the fragile zones explicitly if touched.** If the change touches `ItemConverter`, `SitecoreItemCacheManager`, or `AxesAdapter`/lazy-loading, follow the "Verification" checklist in that module's `.md` spec, not just a generic unit test.
7. **De-branding + build/test gate** — same as SOP 1, steps 7–8.
8. **Commit + PR.** `fix(#N): <imperative summary>`, e.g. `fix(#41): prevent duplicate cache write when path and ID collide`.

---

## SOP 3 — Cutting an Axlis.ORM Release

**When to use:** `develop` has accumulated enough merged work to ship a new `Axlis.ORM` package version to NuGet.org / GitHub Packages.

1. **Confirm `develop` is green.** CI (`ci.yml`) must be passing on the latest `develop` commit.
2. **Create the release branch from `develop`.** `git checkout develop && git pull && git checkout -b release/vX.Y.Z`.
3. **Bump versions in `Directory.Build.props`.** Update `AxlisORMVersion` (and `AxlisVersion` if the broader ecosystem version also moves). This is the single source of truth for all four packages' `PackageVersion` — do not hand-edit individual `.csproj` files.
4. **Update `CHANGELOG.md`.** Move `[Unreleased]` entries into a new `[X.Y.Z] — <date>` section, following Keep a Changelog format already used in this file.
5. **Full local verification.**
   ```bash
   dotnet restore Axlis.ORM.sln
   dotnet build Axlis.ORM.sln --configuration Release
   dotnet test Axlis.ORM.sln --configuration Release
   ```
   All three must be clean before proceeding — this mirrors exactly what `release.yml`'s `build-and-test` job will run.
6. **De-branding sweep across the full diff since the last tag**, not just this branch's commits — releases are the last line of defense before the code is public/downloadable as a package artifact.
7. **Documentation pass.** Confirm `docs/orm/*.md` and package `README.md`s reflect the current public API (this repo has shipped with stale naming before — `docs/orm/Caching.md` referenced pre-rename `AddAxlis()`/`AddAxlisGraphQL()` well after the `*.ORM.*` rename; now fixed, but re-check on every release, don't ship known-stale docs).
8. **PR `release/vX.Y.Z` → `main`.** Body includes release notes summarizing the changelog section. Requires review + passing status checks (branch protection).
9. **Merge triggers automation.** On merge to `main`: tag `vX.Y.Z` → `release.yml` runs `build-and-test` → `pack` → `publish` (NuGet.org + GitHub Packages via `dotnet nuget push --skip-duplicate`) → release branch auto-deleted per WORKFLOW.md.
10. **Verify published packages.** Confirm all four packages (`Axlis.ORM`, `Axlis.ORM.GraphQL`, `Axlis.ORM.Core`, `Axlis.ORM.Abstractions`) appear at the new version on both NuGet.org and GitHub Packages before announcing the release.

---

## SOP 4 — Cutting an Axlis.Customizations Release

**When to use:** `develop` has accumulated enough merged work to ship a new `Axlis.Customizations` package version (`Axlis.Customizations.Abstractions`, `Axlis.Customizations.Controls.Sitecore102`, and/or `Axlis.Customizations.Handlers.Sitecore102`) to NuGet.org / GitHub Packages.

This family is versioned and released **independently** from `Axlis.ORM` — do not reuse the `v*` tag pattern, which is reserved for `Axlis.ORM` and triggers `release.yml`, not this SOP's workflow.

1. **Confirm `develop` is green.** CI (`ci.yml`'s `build-customizations` job) must be passing on the latest `develop` commit.
2. **Create the release branch from `develop`.** `git checkout develop && git pull && git checkout -b release/customizations-vX.Y.Z`.
3. **Bump the version in `Directory.Build.props`.** Update `AxlisCustomizationsVersion` — the single source of truth for every package in this family's `PackageVersion`. Do not touch `AxlisORMVersion`/`AxlisVersion` as part of this release.
4. **Update `CHANGELOG.md`** with a new dated section for the Customizations family (or a dedicated changelog file, if the two families' histories start to read confusingly interleaved).
5. **Full local verification.**
   ```bash
   dotnet restore Axlis.Customizations.sln
   dotnet build Axlis.Customizations.sln --configuration Release
   dotnet test Axlis.Customizations.sln --configuration Release
   ```
   This mirrors `release-customizations.yml`'s `build-and-test` job. Note `dotnet test` only exercises `Axlis.Customizations.Abstractions.Tests` — `Axlis.Customizations.Controls.Sitecore102` and `Axlis.Customizations.Handlers.Sitecore102` have no automated tests by design (no Sitecore FakeDb; see their READMEs). Before tagging, also complete each of those packages' **manual verification checklist** against a real Sitecore 10.2.x instance — this is a real release gate, not optional.
6. **De-branding sweep across the full diff since the last `customizations-v*` tag.** Confirm no client names, internal type or assembly names, or other client-specific strings remain (root `CLAUDE.md` §2) — this family was ported from a prior client engagement, so this check matters here even more than for `Axlis.ORM`.
7. **Documentation pass.** Confirm all three package `README.md`s (Abstractions, Controls.Sitecore102, Handlers.Sitecore102) and the root `README.md`'s Axlis.Customizations section reflect the current API and manual setup steps.
8. **PR `release/customizations-vX.Y.Z` → `main`.** Body includes release notes. Requires review + passing status checks.
9. **Merge triggers automation.** On merge to `main`: tag `customizations-vX.Y.Z` → `release-customizations.yml` runs `build-and-test` → `pack` → `publish` (NuGet.org + GitHub Packages) → release branch auto-deleted.
10. **Verify published packages.** Confirm all three packages appear at the new version on NuGet.org and GitHub Packages before announcing.

---

## SOP 5 — Cutting an Axlis.Sitecore.Context Release

**When to use:** `develop` has accumulated enough merged work to ship a new `Axlis.Sitecore.Context` package version (`Axlis.Sitecore.Context.Abstractions` and/or `Axlis.Sitecore.Context.Sitecore102`) to NuGet.org / GitHub Packages.

This family is versioned and released **independently** from `Axlis.ORM` and `Axlis.Customizations` — do not reuse either family's tag pattern (`v*` or `customizations-v*`); this family's tag pattern is `sitecore-context-v*`, which triggers `release-sitecore-context.yml`, not `release.yml` or `release-customizations.yml`.

1. **Confirm `develop` is green.** CI (`ci.yml`'s `build-sitecore-context` job) must be passing on the latest `develop` commit.
2. **Create the release branch from `develop`.** `git checkout develop && git pull && git checkout -b release/sitecore-context-vX.Y.Z`.
3. **Bump the version in `Directory.Build.props`.** Update `AxlisSitecoreContextVersion` — the single source of truth for both packages' `PackageVersion`. Do not touch `AxlisORMVersion`/`AxlisCustomizationsVersion`/`AxlisVersion` as part of this release.
4. **Update `CHANGELOG.md`** with a new dated section covering this family's changes since the last `sitecore-context-v*` tag, following the same shared-timeline convention as the `[0.3.0]`/`[0.4.0]` entries (a top-level dated section can cover a single family's release even though the ecosystem version number and this family's own `PackageVersion` are tracked independently — see the "Note on versioning" under `[0.2.0]` for why that divergence is intentional and not a bug).
5. **Full local verification.**
   ```bash
   dotnet restore Axlis.Sitecore.Context.sln
   dotnet build Axlis.Sitecore.Context.sln --configuration Release
   dotnet test Axlis.Sitecore.Context.sln --configuration Release
   ```
   This mirrors `release-sitecore-context.yml`'s `build-and-test` job. Note `dotnet test` only exercises `Axlis.Sitecore.Context.Abstractions.Tests` — `Axlis.Sitecore.Context.Sitecore102` has no automated tests by design (no Sitecore FakeDb; see its README). Before tagging, also complete that package's **manual verification checklist** (its README's "Manual setup" step 4) against a real Sitecore 10.2.x instance — this is a real release gate, not optional. The `samples/Axlis.Sitecore.Context.Samples` project (Windows Visual Studio only — see its README) is the fastest way to run that checklist end-to-end: it has a working thread-safety demo page that exercises both packages against a real Sitecore instance in one request.
6. **De-branding sweep across the full diff since the last `sitecore-context-v*` tag.** Confirm no reference to the original client/program this package's propagation mechanism was ported from, or any of its internal type/assembly names, remains anywhere — code, comments, docs, or this changelog entry (root `CLAUDE.md` §2). This family was ported from a prior client engagement, so this check matters here even more than for `Axlis.ORM`.
7. **Documentation pass.** Confirm both package `README.md`s (`Abstractions`, `Sitecore102`), `docs/sitecore-context/Architecture.md`, and the root `README.md`'s `Axlis.Sitecore.Context` section reflect the current public API and manual setup steps. If the Samples project changed, confirm its own `README.md` still accurately describes what's verified and how to deploy it.
8. **PR `release/sitecore-context-vX.Y.Z` → `main`.** Body includes release notes. Requires review + passing status checks.
9. **Merge triggers automation.** On merge to `main`: tag `sitecore-context-vX.Y.Z` → `release-sitecore-context.yml` runs `build-and-test` → `pack` → `publish` (NuGet.org + GitHub Packages) → release branch auto-deleted.
10. **Verify published packages.** Confirm both packages appear at the new version on NuGet.org and GitHub Packages before announcing.

---

## Cross-Cutting Gate (applies to every SOP above)

Before any PR is marked ready, per `CONTRIBUTING.md`:

- [ ] `dotnet build --configuration Release` — 0 warnings, 0 errors.
- [ ] `dotnet test --configuration Release` — all green.
- [ ] All public APIs have XML doc comments.
- [ ] De-branding sweep clean (see root `CLAUDE.md` §2) — this is checked on **every** PR, not just releases.
- [ ] Commit/PR title follows Conventional Commits with issue scope.
- [ ] PR body includes `Closes #<N>`.
