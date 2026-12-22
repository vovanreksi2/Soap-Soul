# CLAUDE.md

Guidance for Claude Code in this repository. UI text and domain terms are Ukrainian; code, comments and all documentation are English only.

This file is loaded whole into every session, so it holds only the most critical rules (under 10 KB, `ClaudeMdTests`
fails above that). Anything more goes into a doc under `docs/`, listed in `docs/README.md` (linked from here only when a critical rule needs it).

## Process

- Every change or task goes through `.claude/skills/deliver-change`: plan, architect, implement with tests, PR, independent reviewer; the owner decides.
  Small fixes (typos, broken links in docs) go through the reviewer only. Any other skip only when the owner waives it for that task.
- UI: the `ui-ux-pro-max` skill is used only at the plan stage, and only when a change builds a new design (a new screen, component or visual pattern). Only the owner's decisions (in docs, in `docs/design/vocabulary.md`, or given for the task) outrank it; anything else may be departed from on its advice if the plan states the reason and the owner is told.
- At the plan stage check the docs the change touches (`docs/README.md`) and update them if needed; a new doc gets a line there.
- Branch name: `claude/<task number>-<short description>`, e.g. `claude/42-picker-tag-filters`.
- Never skip or weaken a test.

## UI wording

Text a person sees (UI, toasts, errors, MCP or voice output, prototypes) uses the words in `docs/design/vocabulary.md`:
read it before writing a string. A new concept gets a row there in the same change; a replaced word goes to «Retired words»
(`VocabularyTests` fails on a retired word in `src/`).

## Commands

```bash
dotnet build                                   # whole solution (warnings are errors)
dotnet test                                    # Domain + API + UI tests (Playwright install: docs/testing.md)
dotnet run --project src/SoapAndSoul.Api       # app at http://localhost:5068 (API + Blazor client)
dotnet publish src/SoapAndSoul.Api -c Release -o out
dotnet tool restore
dotnet ef migrations add <Name> --project src/SoapAndSoul.Data
```

- The database is SQLite everywhere; production is one file on a network share: never WAL, never more than one instance (`docs/deploy/azure.md#the-sqlite-file`).
- A model change needs a migration (`MigrationTests`). Migrations are applied at API startup.
- Never edit the frozen seed data and backfills: `Data/Catalog/aromasoap.json`, `CatalogSeed.IdFor`, `Data/Migrations/IngredientColorBackfill.cs`, `IngredientPackSourceBackfill.cs` (`docs/architecture/server.md#seeding-and-migrations`).
- Tests: `When_<condition>_Then_<outcome>`; `TestCatalog.Unique` names (a database per class); never reach the network (`FakeSite`). Details: `docs/testing.md`.

## Architecture rules

- `SoapAndSoul.Domain` is shared by client and server and stays free of EF, ASP.NET and Blazor.
- Never branch on a line («soap, otherwise perfume»): list lines from `Categories.Lines` (the `CosmeticLine` enum order is not the display order). An ingredient belongs to its category, not to a line. Adding a line or category: `docs/architecture/domain.md`.
- Extension points: a new `ISelectionRule`; a new `ILlmClient` provider in `Api/Llm`; one `ISiteReader` class per supplier site; line words in MCP tool descriptions via `[LinesDescription]`.
- Recipes and ingredients are saved as whole documents (`PUT /api/{ingredients|recipes}/{id}`, `Version`, `409` with the current copy), deleted softly. Load `Items` and `Batches` wherever a `RecipeDto` is built (`RecipeService.Documents()`). `GET /api/ingredients` never reads the whole table by accident: `docs/architecture/server.md#ingredient-query`.
- The client uses `IRecipeStore`/`IIngredientStore`/`IImageStore`/`IRecipeDraftService` only, so an offline store can be added.
- `InvariantGlobalization` is on: format numbers with `Domain/Text/Formatting`, sort with `UkrainianComparer`.
- Client files are served by `MapStaticAssets()`; never re-add `UseBlazorFrameworkFiles()` (it breaks `_framework` routing). `index.html` references `_framework/blazor.webassembly.js` without fingerprint placeholders.

## UI rules

- Escape goes only through `Services/EscapeStack`; never add an `@onkeydown` for Escape. Give every sheet's main button `data-main`. Details: `docs/architecture/client.md#keyboard`.
- Styles: Nocturne variables, Phosphor icons (`ph ph-*`), no hard-coded colours (`--color-warn` for problems such as «Немає: …», never the accent). `nocturne.css` is not edited casually. Layout and tokens: `docs/architecture/client.md#layout`, `docs/design/nocturne-design-system.md`.
- A line's colour comes only from `.line-tone` + `Lines.HueStyle(line)`; never `color-mix` a line colour with an opaque neutral (`CssGuardTests`). `docs/architecture/client.md`, «Line colours».
- Boolean ARIA states must be strings: `aria-pressed="@(on ? "true" : "false")"`.

## Security

- API keys live only in Key Vault (set by hand with `infra/set-secrets.sh`, never by the template or pipeline): `docs/deploy/azure.md`.
- A colour reaches a `style` attribute or the picture only after `Palette.IsValid`, never via `MarkupString`; a photo URL goes only into `<img src>`, never an inline `background-image`.
- The server fetches only product pages that pass `PackSource.IsUrl` for the reader's site.

## Where to read more

- [`docs/README.md`](docs/README.md): index of every doc, history docs marked.
- [`docs/architecture/domain.md`](docs/architecture/domain.md), [`server.md`](docs/architecture/server.md), [`client.md`](docs/architecture/client.md): architecture detail.
- [`docs/testing.md`](docs/testing.md): test infrastructure. [`docs/deploy/azure.md`](docs/deploy/azure.md): deployment.
- [`docs/design/vocabulary.md`](docs/design/vocabulary.md): words. [`docs/design/packs.md`](docs/design/packs.md): packs and «Ціни з сайтів». [`docs/design/v4-picker.md`](docs/design/v4-picker.md): picker and ingredient form. [`docs/design/ingredients-screen.md`](docs/design/ingredients-screen.md): «Комора».
- Design prototypes are exports of the Claude Design canvas: a link to it means its current version; read it again and compare before working from a page (`docs/design/README.md`). `vocabulary.md` wins over a prototype's wording.
- The renewal log, with the owner's decisions: [`docs/changes/v4-renewal.md`](docs/changes/v4-renewal.md).
