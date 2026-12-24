# Server and data architecture

The detail behind the rules in [`CLAUDE.md`](../../CLAUDE.md) for `SoapAndSoul.Data` (EF Core) and `SoapAndSoul.Api`
(minimal APIs, MCP, language models, photos). Shared rules and calculations are in [`domain.md`](domain.md); the
supplier sites («Ціни з сайтів») are in [`../design/packs.md`](../design/packs.md) «In the code».

## Data

- `SoapAndSoul.Data` — EF Core (ingredients have no `Line`: `GET /api/ingredients?line=` lists the ingredients of the line's categories), on SQLite in every environment (`ConnectionStrings:Sqlite`). Guid ids (client-generated, v7), `Version` concurrency token,
  soft delete via query filters. `Mapping.cs` maps entity ↔ DTO; recipes replace their item set from the DTO, ingredients their packs (`IngredientPack`, auto-included, no soft delete, ids never generated; the ingredient's `Version` covers them; a stored site pack keeps its source while its quantity and price are unchanged, an edited one becomes the owner's own, an own or new pack takes a valid incoming source).
  `RecipeBatch` rows record batches made; `RecipeDto.IsDraft`/`LastBatch`/`CreatedAt` are derived or server-owned
  (`Apply` never writes them), so load `Items` and `Batches` wherever a `RecipeDto` is built (`RecipeService.Documents()`).
- Startup (`Api/DatabaseStartup.cs`), before the seeding: with `Vfs=unix-dotfile` (production) a lock folder older than 3 minutes is removed; the
  journal mode is set to `DELETE` and checked (EF Core would create the file in WAL mode, which production's network share cannot hold);
  migrations run only when some are pending, for at most 2 minutes (a killed migration leaves a lock row that EF waits on forever). Recovery: [`../deploy/azure.md`](../deploy/azure.md#recovery).
- Every save runs in an explicit transaction (`AutoTransactionBehavior.Always` in `SoapAndSoulDbContext`). Without WAL a commit waits for open reads (with the
  default file locks of development and tests; `unix-dotfile` lets one connection in at a time), and
  Microsoft.Data.Sqlite retries a busy `COMMIT` but not the implicit commit of a single statement, which failed at once with «database is locked».

## API

- `SoapAndSoul.Api` — minimal APIs in `Features/`, thin over `Services/` (`IngredientService`, `RecipeService`
  return `SaveOutcome<T>`), which the MCP tools share. Upserts are `PUT /api/{ingredients|recipes}/{id}`;
  a stale `Version` returns `409` with the current copy. Deleting an ingredient is a soft delete that hides it (and its items) from recipes; `POST /api/ingredients/{id}/restore` brings it back with its places.
  Batches: `PUT|DELETE /api/recipes/{id}/batches/{batchId}` (idempotent; a batch with only a count never touches the recipe's `Version`, one with minutes/weight writes `TimeMinutes`/`Weight` and bumps it, and undo restores them; a line without a weight (candles) ignores the weight and its recipes keep `Weight` null whatever a save sends);
  `POST /api/recipes/{id}/restore` undoes a delete.

## Ingredient query

- `GET /api/ingredients` (`IngredientService.QueryAsync`, one `IngredientQuery`), every parameter optional but one of `line` or `take` (neither is a 400, so no request reads the whole table by accident; an undefined `line` is a 400): `line` (its categories; omitted = every line), `category` (repeatable key, narrows, intersected with `line`; an unknown key is a 400), `stock` (`toorder`, `instock` or `orderable`, names only; anything else is a 400 «Невідома наявність: …»), `q` (name, typo-tolerant like `FuzzyMatcher`, case-insensitive including Cyrillic, trimmed, at most 100 characters), `skip` (≥ 0) and `take` (1–200; omitted = the whole list of the line, as before). A page (`take`) is ordered by name (`UkrainianComparer`, then id); the plain list of a line keeps category order, then name (`ListAsync`, which the drafts and MCP use, is that query). No recipes are read. Filtering and sorting run in memory on a light projection; only the page is loaded in full. `StockState` and the limits (`IngredientListing.MaxSearch`/`MaxTake`) are in `Domain/Shopping`, which the client uses too (sent as lowercase names). The body is `IngredientDto[]`, the number of matches before `skip`/`take` is the `X-Total-Count` header (same origin, so no CORS). An out-of-range value is a 400.

## MCP, language models and drafts

- `Mcp/`: MCP server at `/mcp` (Streamable HTTP, stateless; `Mcp:ApiKey` bearer, or `Mcp:AllowAnonymous` in
  development; neither → off). Tools edit whole
  documents through the services and `SelectionEngine`; errors are `McpException`s with readable messages; `update_ingredient`'s `color`: omitted keeps, `"none"` clears.
  Line-dependent words in tool descriptions come from `Categories.Lines` through `[LinesDescription("…{lines}…")]`, never hard-coded. An `[Obsolete]` `CategoryKey` (`Decor`) is left out of the tools' category enums (`McpSetup.WithoutObsoleteKeys`), so an assistant is not offered a key no line uses.
- `Llm/`: `ILlmClient` (JSON-schema structured output), provider by `Llm:Provider` (`None`, `Anthropic` via the
  official SDK, `claude-opus-5-5`, `fallbacks: "default"`). Add providers there, not in features.
- `Drafts/RecipeDraftBuilder.cs` + `POST /api/recipe-drafts`: dictated text + catalog → `RecipeDraftDto`;
  ids not in the line's catalog are dropped. `GET /api/features` tells the client whether voice is available.

## Photos and static files

Photos go through `IImageStorage` (`Images:Provider`: `Local` → `App_Data/images`, `AzureBlob` → private
container via managed identity); both are streamed by the app at `/images/{name}`.
Client files are served by `MapStaticAssets()`; do not re-add `UseBlazorFrameworkFiles()` (it breaks `_framework` routing).

## Seeding and migrations

Development seeds sample data into `src/SoapAndSoul.Api/App_Data/soapandsoul.db` (delete it to reset).
All environments seed the supplier catalog (`Data/Catalog/CatalogSeed.cs` + embedded `aromasoap.json`, frozen: it only seeds fresh databases, `Database:SeedCatalog`;
ids derive from the product URL, so only never-seen entries are inserted; new entries get their `color`, existing rows get it once,
by the `IngredientColor` migration itself (the frozen list in `Data/Migrations/IngredientColorBackfill.cs`; never edit it), after which null means «Без кольору»;
the colour rules are `Api/Sites/NameColors.cs`, which also colours products a refresh adds). Catalog entries are a reference
(`InStock = false`, one chosen pack each with its source: site, product URL, `RefreshedAt` = the scrape date; the `IngredientPacks` migration attached sources to existing rows from the frozen `Data/Migrations/IngredientPackSourceBackfill.cs`, never edit it); the picker lists the groups «В наявності», «Треба замовити» and «Можна замовити» (stock is set by the row's pill, in the ingredient form and in «Комора»), user-created ingredients start in stock. «Комора» and «Довідник» are one list; the difference is the stock state («Треба замовити», «В наявності», «Можна замовити»). Later prices and products come from the sites (`Api/Sites/`: `design/packs.md` «In the code»); the Python scraper is gone.
An entry whose unit its category no longer allows (the CO2 extracts, kept in drops in the file) is converted on load by `CatalogSeed` to the first allowed unit `Units.Convert` reaches (3 крап → 0,15 мл; the pack's quantity is already in the purchase unit), never by editing the file; the rows already stored are converted by the migration that narrowed the units (`CategoryUnits`; `domain.md`, «Adding a line or a category»).
Migrations are applied at API startup.
