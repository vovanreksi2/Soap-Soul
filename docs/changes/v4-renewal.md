# v4 renewal — what changes and why

The app is being updated to the owner's "Soap and Soul v4" prototype
([`docs/design/soap-and-soul-v4.html`](../design/soap-and-soul-v4.html)), which is built around two scenarios:
**brew a batch** of an existing recipe and **invent a new recipe**. The main device is a tablet in the workshop;
the phone layout keeps working.

The work goes in stages. Every stage ends with an architecture review (how the change interacts with the rest of
the system), tests, updated documentation, a section in this file, and the owner's approval before the next stage.

| Stage | Scope | Status |
|---|---|---|
| 1 | UX/UI review of v4: consistency, clarity, simplicity | Approved |
| 2 | Data model and API | Waiting for approval |
| 3 | Recipe list | Planned |
| 4 | Recipe screen | Planned |
| 5 | Brewing mode | Planned |
| 6 | Final review: independent check for scope, over-engineering and bugs; happy-path testing | Planned |

Baseline before the renewal: `dotnet build` with 0 warnings; 104 tests green (Domain 40, API 51, UI 13).

## Stage 1 — UX/UI review

### Owner decisions

- The recipe list keeps the swipe actions; there is no «⋯» on list cards (the recipe screen gets «⋯»).
- Per-line vocabulary: soap «Зварити / Варіння / Варили / Партію зварено», perfume «Змішати / Змішування /
  Змішували / Партію змішано». Kept in one place so a future line (e.g. candles) adds its own words there.
- No manual draft switch: «Чернетка» is cleared by the first recorded batch only.
- No «Новий рецепт» chooser sheet: «Новий рецепт» creates an empty recipe; variants come from the swipe «Варіант»
  and from «⋯» → «Створити варіант» on the recipe screen.
- The «Дорожчі спершу» sort is dropped; «Дублювати» becomes «Варіант» (a draft copy named «… — варіант», without the
  photo and batch history).

### What was done

- **Design review** ([`docs/design/v4-ux-review.md`](../design/v4-ux-review.md)): v4 was rendered on the three target
  screens and compared with the running app. Verdict: build both scenarios, but with fewer concepts — one stock flag
  instead of `inStock` + `ranOut`, an automatic «Чернетка» tag instead of a manual status, one name for the copy
  («Варіант»), one vocabulary (about 15 near-synonyms dropped). It also lists defects of v4 to fix while
  implementing: the phone list header overflows, cards are twice as tall as today, a failed «Партію зварено» loses
  the batch, brewing progress is lost on exit, the mold is treated as a consumable, toasts cover controls on phones,
  several targets are below 44 px.
- **Architecture review** ([`v4-technical-plan.md`](v4-technical-plan.md)): how each recommendation interacts with
  Domain, Data (both database providers), API, MCP, voice drafts and the client state. Main decisions: batches are
  separate records, so brewing never changes the recipe's `Version` (no conflict with the open editor); recording a
  batch is an idempotent `PUT` with a client id (safe retry on workshop Wi-Fi); recipe delete is undone through a
  restore endpoint on top of the existing soft delete. The «Зварити» entry points move to stage 5, where the brewing
  screen they open is built.
- **Docs**: the v4 prototype is in `docs/design/`; README and CLAUDE.md point to it, the review and this log.

### Tests

No code changed in this stage. Baseline run: `dotnet build` with 0 warnings, 104 tests green
(Domain 40, API 51, UI 13).

## Stage 2 — data model and API

The server side of v4, with no visible change in the app yet (the screens come in stages 3–5).

### Owner decisions

- The move to the free Azure SQL database is confirmed, so the one-time copy from the old database is removed.

### What was done

- **Batches made.** New `RecipeBatch` records (recipe, pieces, time set by the server, soft delete).
  `PUT /api/recipes/{id}/batches/{batchId}` records one (1–999 pieces); the batch id comes from the client, so a
  retry after a lost response records it once. `DELETE` on the same path undoes it. Both return the recipe and
  never change its `Version`, so an open recipe editor never gets a conflict because of brewing.
- **Drafts.** A recipe created in the app or through MCP is a draft until its first batch; undoing that batch makes
  it a draft again. Existing recipes are not drafts. There is no switch: the server owns the flag and ignores it in
  saved documents.
- **Recipe document.** `RecipeDto` gains `CreatedAt`, `IsDraft` and `LastBatch` (all read-only), and
  `NextBatchSize()`: the last batch's count, otherwise the recipe's `BatchSize`. One query helper in `RecipeService`
  loads the composition and the batches for every response (list, get, save, conflict, restore, batches).
- **Undo a delete.** `POST /api/recipes/{id}/restore` brings a deleted recipe back with its batches.
- **MCP.** `list_recipes` / `get_recipe` show `isDraft`, `lastBrewedAt`, `lastBatchPieces`; `batchSize` and
  `costPerBatch` use the next batch's count. `update_recipe` no longer takes `batchSize`; `create_recipe` keeps it as
  the first batch's count.
- **Voice drafts** no longer ask for or show the batch size («Партія»): it is chosen when brewing.
- **Database.** Migration `RecipeBatches` for SQLite and SQL Server (`Recipes.IsDraft` with default `false`, table
  `RecipeBatches`). Sample data: recipes created weeks ago with batches as in the prototype, one draft per line,
  «Крафт-коробка» out of stock.
- **Removed:** `DatabaseImport`, its startup call and tests, the old Basic-tier database and the `Database__ImportFrom`
  setting in `infra/main.bicep`, and the related docs. Deployments never delete resources, so the old database has
  to be deleted once by hand (command in [`docs/deploy/azure.md`](../deploy/azure.md#moving-to-the-free-database)).

### Architecture review

Confirmed: every response path loads the batches, saved documents cannot change server-owned fields, both migrations
match and leave existing recipes as non-drafts, and nothing of the import is left. Fixed after the review:

- a late retry of a batch that was already undone no longer brings it back (undo is final);
- only a duplicate insert of the same batch is treated as "already recorded"; other database errors are no longer
  hidden;
- an empty batch id (and an empty recipe id) is rejected, since the database would give it a new id on every retry;
- undoing a batch of a deleted recipe changes nothing;
- deleted batches are no longer loaded with every save.

Left for later stages, as planned: the recipe editor copies `IsDraft`, `LastBatch` and `CreatedAt` from save results
(stage 4, before any screen reads them from the editor). A save that races a batch can return the batch state from
just before it; the next load corrects it.

### Tests

`dotnet build` with 0 warnings; 125 tests green (Domain 45, API 67, UI 13). New: draft on create (the document's
values ignored), batch record / retry once / undo to the previous batch and then to the draft, `Version` unchanged,
an editor with the old version keeps the batch, late retry after undo, 400 for counts outside 1–999, for another
recipe's batch and for an empty id, 404 for unknown and deleted recipes, conflict copy with the last batch, restore
(with its batches, idempotent, 404 when unknown), sample data (one draft per line, distinct creation times,
out-of-stock ingredient), MCP views (draft, last batch, cost per batch) and `update_recipe` without `batchSize`,
`BatchValidator` and `NextBatchSize()`; draft builder tests check the schema has no `batchSize`. Removed: the import
tests.
