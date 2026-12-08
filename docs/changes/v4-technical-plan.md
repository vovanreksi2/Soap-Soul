# v4 renewal — technical plan (stages 2–5)

Result of the architecture review of [`docs/design/v4-ux-review.md`](../design/v4-ux-review.md) and the owner's
decisions (see [`v4-renewal.md`](v4-renewal.md)). It says how each change fits the existing system and what each
stage touches. Paths are relative to the repository root.

## Key decisions

| Topic | Decision | Reason |
|---|---|---|
| Record a batch | `PUT /api/recipes/{id}/batches/{batchId}`, body `BatchRequest(int Pieces)` (1–999). The batch id is a client Guid v7 kept for the brewing session; the server sets the time. Returns the updated `RecipeDto`; 404 for an unknown or deleted recipe. | Idempotent: a retry after a lost response cannot record the batch twice. Same upsert pattern as the rest of the API. |
| Storage | New `RecipeBatch : TrackedEntity` (`RecipeId`, `Pieces`, `CreatedAt` = brew time; soft delete; cascade from `Recipe`). `Recipe` gets `IsDraft`. No denormalised `LastBrewedAt`/`BrewCount` columns. | Undo is removing one row; derived values cannot drift. |
| Recipe `Version` | _Superseded by «UX fixes: amounts, brewing time, labour, undo, persistence» in `v4-renewal.md`:_ a batch with only a count never writes the recipe row; one with minutes or weight does (and bumps the version). | An open recipe editor never gets a 409 because of brewing. |
| Derived values | `LastBatch` = newest live batch. DTO `IsDraft` = `entity.IsDraft && LastBatch is null`. `NextBatchSize()` = `LastBatch?.Pieces ?? BatchSize` (the stored `BatchSize` stays as the seed). | "First batch clears the draft, undo restores it" and "each batch updates the default count" without extra state. |
| Undo a batch | `DELETE /api/recipes/{id}/batches/{batchId}` (soft delete), returns the `RecipeDto`. | Draft status, default count and sort order recompute themselves. |
| Undo a recipe delete | `DELETE` stays (soft delete); new `POST /api/recipes/{id}/restore` (idempotent, bumps `Version`). The client shows «„Назва“ видалено» + «Повернути» for 8 s. | The server always matches the screen; no pending-delete state on the client. |
| `IsDraft` | Migration default `false` (existing recipes are not drafts); the server sets `true` when a recipe is created (app and MCP) and ignores the DTO value on input. | One rule that clients cannot get wrong. |
| «Нещодавні» sort | `RecipeDto` exposes the existing `CreatedAt` (read-only). Domain `RecentAt()` = newer of the last batch and `CreatedAt`. | The column exists; ids imported from the old database are not guaranteed to be v7. |
| New `RecipeDto` fields | Appended with defaults: `CreatedAt`, `IsDraft`, `LastBatch` (`RecipeBatchDto(Guid Id, DateTimeOffset BrewedAt, int Pieces)`). | Existing positional constructors keep compiling. |
| Voice drafts | `BatchSize` is removed from `RecipeDraftDto`, the LLM schema and prompt, `RecipeDraftApplier` and the voice sheet. | The batch size is chosen when brewing. |
| Per-line words | One `LineDefinition` per line in `Domain/Catalog/Categories.cs` (slug, label, icon, base category, capacity unit and label, categories, and `Words(Make, Session, Past, Done)`): soap «Зварити / Варіння / Варили / Партію зварено», perfume «Змішати / Змішування / Змішували / Партію змішано». `LineLabel`, `LineIcon`, `BaseOf`, `CapacityUnit`, `For`, the client's `Lines` and the ingredient form's capacity label read from it; an unknown line throws. | Today four "soap, otherwise perfume" shortcuts would silently give a new line perfume values; with one entry per line, adding a line (e.g. candles) is the enum value plus one entry. No behaviour change. |
| Brewing route | `/{line}/recipes/{id}/brew` (own page). «Вийти» and «Партію зварено» go back in history when opened from the app, otherwise to the recipe. | The Android back gesture works. |
| Brewing session | Scoped client service: pieces, ticked ids, batch id and start time per recipe, in memory; expires 12 h after it started; cleared when the batch is saved. | _Superseded:_ the session is kept in localStorage (this device), so a reload mid-brew loses nothing. |
| Mold in brewing | Domain `Brewing/BrewPlan`: `Amortized` categories (the mold) are shown in the count band, never in the checklist, never get «Закінчилось». Bottles stay in the checklist (they are consumed). | Matches the meaning of the flag; unit-testable. |
| Numbers | `Formatting.BatchAmount(perPiece, unit, pieces)` (g → kg from 1000; «12 крап × 6 ≈ 3,6 мл»); `Formatting.DaysAgo(at, now)` by local calendar days. | Pure functions, unit-tested. |
| Shopping list | Domain `ShoppingList.Build(ingredients, recipes)` on the client: out-of-stock ingredients used by recipes, in sections «Для рецептів» (used by a non-draft recipe) and «Лише для чернеток»; rows list the recipe names; the badge counts the first section. | Same pattern as costs and filters; no endpoint to keep in sync. |
| Stock flips | `CatalogState.SetInStockAsync` saves the ingredient and retries once on a 409; the control is disabled while saving. | No new endpoint; ingredient versions never touch recipe versions. |
| MCP | Views gain `IsDraft`, `LastBrewedAt`, `LastBatchPieces`; `BatchSize` and `CostPerBatch` use `NextBatchSize()`. `update_recipe` loses `batchSize`; `create_recipe` keeps it as the seed. No batch tool. | Minimal; nothing in v4 needs a tool. |

## Interaction findings to respect

- **Load batches everywhere a `RecipeDto` is built** (`RecipeService` list, get, save and the conflict path): one
  query helper with `.Include(Items).Include(Batches).AsSplitQuery()`; `ToDto` filters deleted batches itself
  because `IgnoreQueryFilters` disables the batch filter. SQLite cannot order by `DateTimeOffset` in SQL, so the
  newest batch is picked in memory.
- **`Mapping.Apply` never writes server-owned fields** (`IsDraft`, batches), so a stale PUT cannot undo a batch.
- **`RecipeEditor`** copies the server-owned fields (`IsDraft`, `LastBatch`, `CreatedAt`) from save results and from
  `CatalogState.Changed`, and is flushed before navigating to brewing (edits of the last second would be missing).
- **List card markup**: today the whole card is one button; «Зварити» must be a sibling button, not nested. The
  `.swipe` class stays (UI tests locate rows by it).
- **Toasts** need an action (undo), 8 s, a 44 px button and `pointer-events: auto`; undo callbacks capture
  `CatalogState`, not a page that may be gone. On phones toasts sit at the bottom, above the floating button,
  cost bar and brewing footer.
- **«Купити» spans both lines**, so the other line is loaded after the first render (the soap catalog is ~1 MB).
- **Sample data**: recipes get creation times in the past and batches after them, otherwise «Нещодавні» ties.
- **`DatabaseImport`** does not know the new table; it is removed in stage 2 if the move to the free database is
  confirmed, otherwise it copies batches too.

## Stages

Stage order changed after the review: every «Зварити» entry point (list card, cost bar) and the removal of the
batch stepper move to stage 5, together with the brewing route they open.

### Stage 2 — data model and API

- Domain: new `RecipeDto` fields, `RecipeBatchDto`, `BatchRequest`; `RecipeDraftDto.BatchSize` removed; batch
  validation; `NextBatchSize()`.
- Data: `Recipe.IsDraft`, `RecipeBatch` entity, query filter, cascade; `Mapping.ToDto` fills the derived fields;
  migration in **both** `SoapAndSoul.Data` and `SoapAndSoul.Data.SqlServer`; sample data with batches and drafts.
- API: `RecipeService` query helper, `IsDraft` on create, record/undo batch, restore; three routes in
  `RecipeEndpoints`; MCP views and tools; voice draft builder without `batchSize`.
- Client (only what the build needs): voice sheet hint and review rows without «Партія».
- Tests: new API tests (draft on create, batch record/idempotency/undo, `Version` untouched, restore, 404/400,
  PUT keeps `LastBatch`), MCP view test, Domain `NextBatchSize`; update draft, metadata and import tests.

### Stage 3 — recipe list

- Domain: `LineDefinition` with the per-line words, `Formatting.DaysAgo`, `RecentAt`, `OutOfStock`, `ShoppingList`.
- Client: sorts «Нещодавні» (default) → «За назвою» → «Дешевші спершу»; card with «Чернетка», «Варили …» or the
  description, «Немає: …»; swipe «Варіант» / «Видалити» with undo; «Купити» button (icon + badge on phones) and the
  shopping sheet (tick «Куплено» to put an item back in stock); toasts with actions; `--color-warn` token.
- Tests: Domain (shopping list, days ago, recent order); UI (variant, delete + undo, shopping list, recent sort).

### Stage 4 — recipe screen

- «⋯» menu («Створити варіант», «Видалити», «Скасувати»); «Чернетка» tag; last-batch line; cost bar «Не обрано: …»;
  «Немає в наявності» captions; picker without the stock toggle; ingredient form «В наявності | Немає», «Зберегти»,
  a concrete delete confirmation; 44 px targets from 720 px; an untouched new recipe is discarded on leaving.
- Tests: UI (menu, variant, draft tag, discard), Domain (`MissingRequired`).

### Stage 5 — brewing mode

- Domain `BrewPlan` and `Formatting.BatchAmount`; `BrewPage` with count, totals, checklist, «Закінчилось»,
  «Партію зварено» (stays open and retries with the same batch id on failure; then the toast with «Повернути»);
  brewing session service; wake lock that is requested again when the page becomes visible; «Зварити» on cards
  (hidden for empty recipes) and in the cost bar; the batch stepper removed.
- From stage 4: «Зварити» on the recipe screen saves pending edits before opening the brewing page, and «Не обрано: …»
  moves under it; `CatalogState` takes the recipe returned by the batch request.
- Tests: Domain (`BrewPlan`, `BatchAmount`); UI (record + undo, ticks survive «Вийти», «Закінчилось» → «Купити»,
  failed save + retry stores one batch).
- As built: the session service is `Client/Services/Brewing.cs` (it also records the batch and owns the undo, so
  «Повернути» works after the page is gone; undo brings the session back under a new batch id). «Вийти» goes back in
  history only when the app opened the page (`Brewing.Open`); opened by its address, it goes to the recipe. The card's
  «Зварити» is icon-only at every width (a label cut the names short in the tablet grids) and shows only when the
  checklist would not be empty. A new recipe opens its name for typing only right after it was created
  (`RecipeActions.TakeJustCreated`), so coming back from brewing does not open it again; `?new=true` stays in the
  address for the discard. The page, not the service, navigates after a batch is recorded.

## Adding a cosmetic line later (e.g. candles)

Not part of v4. After the stage 3 refactor a new line needs:

- a `CosmeticLine` value and its `CategoryKey` values (`Domain/Catalog/Enums.cs`); both are stored as strings of up
  to 32 characters, so no migration;
- one `LineDefinition` entry in `Categories.Lines` (slug, label, icon, base category, capacity unit and its form label,
  words, categories);
- the MCP parameter descriptions that name the lines («Product line: Soap or Perfume.» in `Mcp/IngredientTools.cs`
  and `Mcp/RecipeTools.cs`);
- optionally sample data (`SeedData.cs`; the supplier catalog has soap only) and tests;
- a check of the phone list header with three line buttons (below 380px they already show icons only).

Pairing rules such as soap's fragrance-versus-essential-oil exclusion (`Categories.ExclusiveWith`) stay separate.
