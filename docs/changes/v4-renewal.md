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
| 2 | Data model and API | Approved |
| 3 | Recipe list | Approved |
| 4 | Recipe screen | Approved |
| 5 | Brewing mode | Approved |
| 6 | Final review: independent check for scope, over-engineering and bugs; happy-path testing | Approved |
| — | Look: the lavender → rose gradient | Merged |
| 7 | Photo cards in the picker and form, photo tiles in landscape | Merged (PR #16) |
| — | Hallmark audit fixes: contrast, focus, motion, copy | Merged (PR #17) |
| — | Brewing picture: the product draws itself while ingredients are ticked (stage 1: soap and perfume; stage 2: candles and the jar; stage 3: ingredient colour) | Done |
| — | Ingredient packs («Фасовка») and «Ціни з сайтів» | Done |
| — | UI polish, line colours on every screen, ingredients shared across lines | Done |
| — | «Комора» in three groups, the picker in its look, tag filters (#42) | Merged (PR #88, #89) |
| — | Category units per specification, «Додаткові матеріали» (#77, #82) | Done |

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

## Stage 3 — recipe list

### What changed for the user

- **Cards** show what matters for brewing: a «Чернетка» tag on recipes never made; «Варили 5 дн. тому · 6 шт»
  («Змішували …» for perfume) once a batch exists, otherwise the description; the cost per piece; and «Немає: …» in
  the warning colour when an ingredient is out of stock. The component count and weight were dropped from the card.
- **Sort**: «Нещодавні» is the default (the newer of the last batch and the creation time, so a new variant is at the
  top), then «За назвою», then «Дешевші спершу». «Дорожчі спершу» is gone.
- **Swipe** keeps its two actions. «Дублювати» became **«Варіант»**: a draft copy named «… — варіант», without the
  photo and batch history, that opens at once with the name selected; the toast says «Створено варіант».
- **Delete** no longer asks first: the recipe disappears and the toast «„Назва“ видалено» offers **«Повернути»** for
  8 seconds (the recipe screen keeps its confirmation until stage 4).
- **«Купити»** in the list header (an icon with a count on phones): out-of-stock ingredients that recipes use, from
  both lines, with the names of those recipes. Ingredients only drafts use are listed under «Лише для чернеток» and are
  not counted. Ticking «Куплено» puts an ingredient back in stock; ticked rows stay until the sheet is closed, so
  unticking undoes it.
- **Toasts** with an action are larger (44 px button) and stay 8 s; on phones all toasts appear at the bottom, above
  the «Новий рецепт» button, where the thumb reaches them. «Рецепт створено» is no longer shown.
- The voice hint lists «опис» again.

### How it is built

- **One definition per line** (`LineDefinition` in `Categories.Lines`): slug, label, icon, base category, capacity
  unit and its form label, categories, and the words for making a batch. Everything that used to say "soap, otherwise
  perfume" reads it, and an unknown line throws instead of silently getting perfume values. Adding candles later is
  the enum value plus one entry (see the technical plan).
- **Domain**: `Formatting.DaysAgo` (local calendar days: 23:50 yesterday is «вчора»), `RecipeDto.RecentAt()`, and
  `ShoppingList` (`Build`, `Count` for the badge, `OutOfStock` for a recipe). The list and the sheet compute them from
  the cached catalog; nothing new is stored.
- **Client**: `RecipeActions` (variant; delete with undo through `POST /api/recipes/{id}/restore`) lives for the whole
  app, so «Повернути» works after leaving the page. `ToastService` takes an optional action.
  `CatalogState.SetInStockAsync` retries once on a conflict. The other line is loaded in the background after the
  first one is on screen, for the «Купити» count.
- **Styles**: `--color-warn` replaces three hard-coded colours; the card's main button sits inside the swipe row so
  the stage 5 «Зварити» button can be its sibling, not nested.

### Architecture review

Confirmed: undo is safe (the toast closes before the action runs, so a double tap restores once, and the action does
not depend on the page), variants validate, the stock retry is correct, other screens are unaffected, and nothing in
scope is missing or over-built. Fixed after the review:

- the card inherited the design system's `.card` padding and column layout (106 px tall, and the stage 5 button would
  have gone below); the class is gone;
- the phone header overflowed at 360 px and below; below 380 px the line buttons show icons only (their names stay
  for screen readers), and the title can shorten;
- the «Купити» sheet now follows the other line when it finishes loading, keeping ticked rows;
- on the recipe screen, phone toasts sit above the cost bar instead of overlapping it;
- ingredients are looked up by id (the soap catalog has about a thousand entries and every card looks up its items);
- «вчора» / «сьогодні» use the time zone's rules for the day of the batch (daylight saving);
- undo, delete and background loading report any failure instead of showing the app's error bar; a double tap on
  «Варіант» makes one variant, and items whose ingredient was deleted elsewhere are left out of it;
- a stock conflict where the other copy already has the wanted value is not retried;
- the technical plan's "adding a line" checklist now names the MCP parameter descriptions.

Noted for stage 4: discarding an untouched new recipe must keep the rule "unnamed and without ingredients", or new
variants (which also open with `?new=true`) would be discarded.

### Tests

`dotnet build` with 0 warnings; 147 tests green (Domain 60, API 67, UI 20). New Domain tests: one definition per line
with its words and an unknown line throwing, the shopping list (sections, badge count, order, recipe names, empty,
out-of-stock items of a recipe), «Нещодавні» order, and calendar days including midnight and the autumn clock change.
New UI tests: variant (draft, no photo or batches, name selected), delete and undo from the toast, undo after opening
another recipe, card tag / last batch / «Немає», the recent sort and the sort cycle, the shopping list across both
lines putting an ingredient back in stock, and the phone header fitting at 390, 360 and 320 px. Updated: card cost,
no «Рецепт створено» toast; replaced: duplicate and delete-with-confirmation.

## Stage 4 — recipe screen

### What changed for the user

- **«⋯» instead of the trash icon.** The menu, titled with the recipe name, offers «Створити варіант» («Копія-чернетка
  без фото й історії варіння»; «змішування» for perfume), «Видалити» and «Скасувати». «Видалити» no longer asks first:
  it returns to the list, where the toast offers «Повернути»; browser Back does not lead to the deleted recipe.
  «Створити варіант» saves what is on screen, then opens the variant with its name selected, as the swipe does.
- **Under the title**: a «Чернетка» tag (not a button) on recipes never made, or «Варили 5 дн. тому · 6 шт», worded
  as on the card.
- **Cost bar**: «Не обрано: екстракт, пакування» names the empty required slots (up to two lines). The batch stepper
  stayed until stage 5, which replaced it with «Зварити».
- **Out of stock**: an item whose ingredient is not in stock says «Немає в наявності» in the warning colour, on its own
  line.
- **Picker**: the unlabelled stock toggle is gone. Stock is set in the ingredient form or by «Купити».
- **Ingredient form**: «Наявність: В наявності | Немає» (was «Лише в довіднику», wrong for something bought and used
  up); «Зберегти» instead of «Оновити»; deleting asks «„Назва“ зникне з довідника і з 2 рецептів.».
- **Tablet**: item steppers and the remove button are 44 px from 720 px up.
- **A new recipe left untouched is discarded**: tapping «Новий рецепт» and going back no longer leaves an empty
  «Новий рецепт» in the list. Untouched means still named «Новий рецепт» (or blank), with no ingredients, description,
  photo or batch, both on screen and on the server. Variants have a name, so they stay.
- «Рецепт оновлено» is no longer shown on leaving; the save indicator already says «Збережено».

### How it is built

- **Domain**: `Categories.MissingRequired(recipe, lookup)` for «Не обрано», and `Formatting.LastBatch` for the
  last-batch line (shared by the card and the screen).
- **Client**: `RecipeActions` gained `CreateAsync` (moved from the list page) and `DiscardIfUntouchedAsync`; `DeleteAsync`
  reports success. `IRecipeStore.GetRecipeAsync` reads one recipe for the discard check. `RecipePage` reuses its
  instance when the id changes (a variant opens from its source): `LeaveAsync` saves the old recipe and discards it if
  it was new and untouched, once. `RecipeEditor` keeps the server-owned fields (version, draft status, last batch,
  creation time) when edits were made during a save, so stage 5's batches are not lost by a later save.
- **Accessibility**: boolean ARIA states (`aria-pressed`, `aria-checked`, `aria-selected`) now render as
  "true"/"false"; Blazor rendered `true` as an empty attribute and dropped `false`.
- No API or database change.

### Architecture review

Confirmed: delete saves pending edits first, so «Повернути» brings back the latest copy, and a failed delete keeps
the screen open; the variant flow survives the shared page instance; removing the picker toggle removed no capability;
no API or MCP change; 44 px targets are right; no hard-coded colours. Fixed after the review:

- **should-fix**: the discard judged only the screen's copy, and `DELETE` has no version check. A new recipe left open
  on the phone and filled in on the tablet would have been deleted when the phone left it. The server's copy is now
  read first and must be untouched and of the same version.
- **should-fix**: leaving or deleting while a photo was uploading discarded the recipe and then showed «Цей рецепт
  видалили на іншому пристрої». A recipe with an upload in flight is not discarded, and a finished upload is not
  written into a deleted recipe.
- a second route change during the async load (e.g. Back while leaving) could load the wrong recipe; only the latest
  load continues, and nothing loads into a closed page;
- Back after a delete or a discard opened «Рецепт не знайдено»; those navigations replace the history entry;
- the delete toast used the unsaved name (blank while the name was invalid); it uses the saved name;
- «Не обрано» was cut to one line on phones; out-of-stock captions wrapped badly at 320 px;
- the voice button's `aria-pressed` had the same Blazor problem; the ingredient confirmation used «…» instead of „…“.

Noted for stage 5: «Зварити» must save pending edits before opening the brewing page.

### Tests

`dotnet build` with 0 warnings; 158 tests green (Domain 63, API 67, UI 28). New Domain tests: `MissingRequired`
(order, unknown ingredients, a full perfume) and `LastBatch` in both lines' words. New UI tests: «⋯» delete with undo
from the list, undo bringing back an edit made just before the delete, the menu's variant and «Скасувати» with the
status line, discarding an untouched new recipe (in-app back and browser Back), keeping a new recipe that was named
and left at once or filled in elsewhere, «Не обрано» with the out-of-stock caption and the draft tag, the ingredient
delete confirmation, and 44 px controls on a tablet. Updated: the picker test now sets stock through the form
(«Немає» → «В наявності», «Зберегти»).

## Stage 5 — brewing mode

The owner asked for stages 5 and 6 to run without a stop in between, with one approval after stage 6.

### What changed for the user

- **«Зварити»** (perfume «Змішати») is on every card that has something to add, and on the recipe screen's cost bar,
  where it replaces the batch stepper; «Не обрано: …» moved under it. On the card it is an icon (_from 720 px the label is shown too, see the last section_; the label is read
  out by screen readers): a labelled button cut the recipe names short in the tablet's two- and three-column grids.
  A recipe with nothing on the checklist (empty, or only a mold) has no «Зварити».
- **The brewing screen** has its own address, so the Android Back gesture works:
  - «Вийти» (56 px) and the heading «Варіння» («Змішування») with the recipe name; no «Екран не згасне» label, but
    the screen stays on;
  - «Скільки штук» (56 px stepper, starts from the last batch's count, 1–999), «Разом 504 г» and «Собівартість партії»;
  - the mold in the count band («Форма: Прямокутник · по 84 г на штуку»): it is reused, so it is not ticked off and
    never «Закінчилось»; bottles stay on the checklist because they are used up;
  - one row per ingredient in slot order: tick it when added; the amount for the whole batch in large print and how it
    adds up («12 крап × 6 ≈ 3,6 мл»); «Немає в наявності» on items not in stock;
  - «Закінчилось» (cart icon, constant label, pressed state in the accent colour) marks the ingredient out of stock,
    so it goes to «Купити»; pressed again, it is back. No toast: the row shows it.
  - «Додано 2 з 5» / «Усе додано» with a progress bar, and «Партію зварено» («Партію змішано»).
- **Nothing is lost**: the count and the ticks are kept per recipe until the batch is recorded (in memory, for 12 h),
  so «Вийти», Back or opening another recipe lose nothing. A changed count is not saved to the recipe unless a batch
  is recorded.
- **Recording**: the button shows a spinner. If saving fails («Не вдалося записати партію»), the screen stays and the
  next tap sends the same batch, which the server records once. On success the screen closes and the toast says
  «Партію записано: 6 шт» with «Повернути», which removes the batch (the draft tag and the order come back) and
  brings back the count and ticks.
- Toasts on the brewing screen sit above its footer at every width, clear of the title and the count band.

### How it is built

- **Domain**: `Brewing/BrewPlan` (checklist in slot order; `Amortized` categories go to the count band; deleted
  ingredients are left out) and `Formatting.BatchAmount` (g → кг and мл → л from 1000; drops also in мл from 1 мл).
- **Client**: `Services/Brewing` keeps the sessions, records the batch (`CatalogState.RecordBatchAsync`, which puts the
  returned recipe in the list) and owns the undo, so «Повернути» works after the page is gone. `Pages/BrewPage` reads
  the recipe from `CatalogState` on every render (stock and deletions elsewhere show at once) and does the
  navigation. The wake lock (`soapAndSoul.keepAwake` in `app.js`) is asked for again when the page becomes visible.
  `RecipeEditor` follows `CatalogState.Changed` for the draft status and last batch only, when the version is the
  same, so an undo from the toast shows on an open recipe without touching its edits. «Зварити» on the recipe screen
  saves pending edits first and stays if they cannot be saved. `Stepper` gained `Max`.
- No API or database change: the batch endpoints are from stage 2.

### Architecture review

Confirmed: errors from the batch endpoints are handled (404 → the recipe leaves the list; network, 400 and server
errors keep the screen for a retry with the same id); the editor's subscription is released on every path and never
overwrites edits; the page releases its subscription and the wake lock; nothing is left of the batch stepper in the
client, MCP or tests; every planned item is built. Fixed after the review:

- **medium**: a slow «Партію зварено» followed by Back or «Вийти» moved her again when the answer came (back in
  history from the list, or over the recipe she was now editing), and a second tap in the gap before the page closed
  could navigate twice. Navigation now belongs to the page, happens once, and not after the page is gone; the toast
  still appears.
- **low–medium**: a slow batch answer could replace a newer copy of the recipe in the list (edited meanwhile); the newer
  content is kept and only the draft status and last batch are taken.
- **low–medium**: dropping `?new=true` from the address (so coming back from brewing did not open the name for
  typing) also lost the discard of an untouched new recipe after a reload. The address keeps it; the name opens for
  typing only right after the recipe was created.
- **low**: the wake lock could be asked for twice and one never released; «Зварити» showed for a recipe with only a
  mold; «Повернути» on a deleted recipe said nothing, and an older toast's «Повернути» could bring back a session over
  a newer batch; a typed count above 999 stayed on screen while 999 would be recorded; the toast jumped from above
  the brewing footer to the next page's position (now shown after the page has changed).

### Tests

`dotnet build` with 0 warnings; 174 tests green (Domain 71, API 67, UI 36). New Domain tests: `BrewPlan` (slot order,
the mold in the band, deleted ingredients, bottles on the checklist) and `BatchAmount` (кг, л, drops with мл, pieces).
New UI tests: brewing from the card with count, totals, ticks, record, the card's last batch and undo bringing back
the draft and the session; «Зварити» in the cost bar saving the last edit first, and «Вийти» keeping the count and
ticks without saving them; «Закінчилось» there and back with the mold in the band, and «Вийти» to the recipe when
opened by address; a lost response with a retry recording one batch; a slow record after leaving not moving her;
the count limit; no «Зварити» for empty and mold-only recipes; perfume words; a reloaded new recipe still discarded.
Updated: the first recipe-screen test no longer uses the batch stepper.

## Stage 6 — final review and happy-path testing

Two independent agents checked the whole renewal (`f5f5e02..` the end of stage 5), neither of them the one that built
it: a reviewer read the diff against the v4 prototype, the UX review and the owner's decisions, looking for missing
or extra scope, over-engineering and bugs; a tester ran the happy paths in Chromium on a phone (390×844), a narrow
phone (320×640) and a tablet in both orientations (800×1280, 1280×800).

### Review: verdict

Nothing high or medium. Every owner decision is respected (swipe kept, no «⋯» on cards, no draft switch, no chooser,
«Варіант» without photo or batches, candles not built); `DatabaseImport`, «Дорожчі спершу» and the picker's stock
toggle are gone without leftovers; both migrations match; batches never touch the recipe's `Version`; MCP and voice
drafts carry the new fields; ARIA states are strings; no horizontal overflow at any of the four sizes. Fixed:

- **Card «Зварити» is a secondary button** (accent icon), as the UX review asked: «Новий рецепт» stays the only
  primary button on the list.
- **Amounts to weigh out keep a decimal**: from 10 the shared number format drops decimals, so 84 г × 150 showed
  «13 кг» (400 g off) and 2,5 г × 7 «18 г». Batch amounts and «Разом» now read «12,6 кг» and «17,5 г»; one helper does
  the г/мл → кг/л switch for both.
- **A new recipe with only its time or weight set is kept** on leaving (it was discarded as untouched).
- **Brewing** lost a recording flag that repeated the page's own guard and the idempotent `PUT`.
- The landscape tablet note («about 7 rows») was wrong: about 6 rows fit under the count band.

### Happy paths: results

All eight paths pass where they were run: brewing from a card with undo; «Новий рецепт» through the slots to the
first batch («Чернетка» cleared); variant by swipe and by «⋯»; delete with «Повернути» surviving a reload;
«Закінчилось» → «Купити» → «Куплено»; perfume words; resuming brewing after «Вийти» and browser Back; search, sort
and filter. Fixed from the findings:

- **Toasts no longer cover controls on tablets**: from 720px they sat top-right, over «Купити», the line switch,
  «Збережено» and «⋯» while «Повернути» was on offer. They now sit bottom-left (above the cost bar on the recipe
  screen), clear of the floating «Новий рецепт».
- **Variant names are readable in the list**: «Чернетка» moved from beside the name to the second line, so
  «… — варіант» is no longer cut off.
- **Brewing on a short phone** (320×640) showed about two rows under the count band and clipped names behind the
  amounts. Below 700px of height the count band scrolls away with the list (the footer stays), and below 380px of
  width the amount goes under the name.

Not changed, for the owner to decide (none is a regression of this renewal):

- _Resolved later:_ item steppers move by 5 г / 5 мл (since the PWA rewrite): a 1 г pigment cannot be nudged by one; typing works. The step now depends on the value (see the last section).
- «Разом» and the weight metric are the mold capacity × pieces, as in v4; when the amounts add up to more than the
  mold nothing warns about it.
- «Партію зварено» records with rows unticked, and «Зварити» stays on with a required slot empty («Не обрано: …» is
  shown); undo is there.
- An edit made less than about a second before the tab is closed can be lost (the flush on hide works; a closed tab
  cancels the request). The brewing session lives in memory, so a reload loses the ticks (the count comes back from
  the last batch).
- An untouched variant is kept, unlike an untouched new recipe (it has a name of its own).
- Some tablet targets are under 44 px (line switch 36 px, title rename, picker tabs 40 px); the 320px recipe screen
  wraps long ingredient names onto several lines.
- `GET /api/recipes` without `?line=` shows a 500 page in development only (minimal APIs throw on a missing parameter
  there); production returns 400.

### Tests

`dotnet build` with 0 warnings; 180 tests green (Domain 76, API 67, UI 37). New: `BatchAmount` and `Weight` keep a
decimal (12,6 кг, 17,5 г, 156,4 г, 1,5 л); a new recipe with only its time set survives leaving. Toast placement,
the draft tag and the short-phone brewing layout were checked on screenshots at 390×844, 320×640, 800×1280 and
1280×800.

## Look — the lavender → rose gradient

Between stages 6 and 7, outside the staged plan. The v4 design offers two looks: «Спокійний», Nocturne as it is
(outlined primary actions, one accent), and «Виразний», where a second hue, rose, joins the lavender accent.

### What changed

- The app took «Виразний» (`0e2f5b9`, 2026-12-06): a glow behind the screens (`--glow`), lifted surfaces with a light
  edge (`--surface-lift`, `--lift`), primary actions filled with the gradient (`--grad`), a tonal «Зварити» on cards,
  gradient selected states (`--grad-soft`), thumbnails, progress and bottom bars.
- A lighter ground (`a5db17e`, 2026-12-07): `--color-bg` #1f2231 instead of Nocturne's #161826. Cards keep
  Nocturne's surface and stand out by a stronger lavender wash, a lavender edge and a deeper shadow.

### How it is built

CSS only, in the last section of `app.css`, so it wins at equal specificity; Nocturne's own tokens are unchanged.
Rose (`--color-rose`) is decoration only: problems stay `--color-warn`. Text keeps at least 4.5:1 on every new
surface. Where this departs from the Nocturne guide (filled primary actions, a second hue) is listed in
[`nocturne-design-system.md`](../design/nocturne-design-system.md).

## Stage 7 — photo cards in the picker and form, photo tiles in landscape

Designs: [`v4-picker.md`](../design/v4-picker.md), [`v4-recipe-landscape.md`](../design/v4-recipe-landscape.md).

### What changed

- **Picker** (every width): rows with a 64 px photo on a phone; from 720 px a grid of photo cards
  (`repeat(auto-fill, minmax(156px, 1fr))`) in a wide dialog (its own sheet class, up to 1180 px, full height).
  The footer is outside the scroll area: thumbnails and names of this category's selection, «Обрано: N», the
  out-of-stock warning («Немає в наявності: … — буде в «Купити»») and «Готово» (moved from the header). «Довідник»
  marks items in stock. The card is a checkbox (Space/Enter toggle); a tap on the photo zooms, on the text toggles,
  the pencil edits. Tabs are 44 px.
- **Long lists**: `<Virtualize>` is gone. The list shows 60 matches and «Показати ще» adds 60 more; the limit resets
  when the tab or query changes. Nobody scrolls thousands of items: they search or, later, filter.
- **Ingredient form**: photo first (2:1 band on a phone, square 240/300 px column on a tablet, dialog 760/900 px).
  `PhotoPicker` has an inline mode with «Камера» and «Галерея» as `<label for>` on the same inputs as the Android fix
  (`capture="environment"`); «Камера» is hidden with a mouse. A cross clears the photo, saved with «Зберегти». The
  recipe photo keeps its chooser.
- **Recipe screen from 1024 px** (CSS only, one markup): left column unchanged and fixed (scrolls on its own only if
  it does not fit), only the ingredients scroll, the page never does. Photo tiles in category order without
  headings: 4:3 photo (`<img>`), name, cost, 48 px stepper or a locked pill for mold and bottle, «Немає» flag,
  × (44 px), a dashed tile for an empty required category, and below the grid «Додати» with one chip per non-`Single`
  category. «Ще …» and the row thumbnail are hidden. Below 1024 px the screen is exactly as before.

### Decisions

- The ⇄ badge exists only on `Single` categories (mold, bottle, base); no new replace logic: the picker keeps the
  selection rules (`SingleInCategoryRule`) and closes after a single pick.
- Zoom stays and is the same on phone and tablet: the photo opens the viewer, the name area opens the picker
  (recipe tile) or toggles (picker card). The badge is its own button (36 px visual, 44+ px hit area); buttons are
  never nested.
- Chips always list every non-`Single` category, even when a dashed tile also shows one, so the row does not jump.
- The picker and the form change at every width; the recipe screen only from 1024 px.
- On rotation the open picker, its tab, inline edits and a typed amount survive; the ingredient scroll position
  resets (the scrolling element changes).

### Tests

`dotnet build` with 0 warnings; 206 tests green (Domain 76, API 67, UI 63). The 40 existing UI tests are unchanged;
23 are new: `TabletLandscapeTests` 12 (scrolling, long description, tile order and badges, chips, zoom and picker taps,
swap, target sizes, out-of-stock flag, perfume, rotation, below-1024 theory), `PickerTests` 7 (footer count and
warning, «В наявності» mark, 60 + «Показати ще», keyboard, grid columns, phone rows) and `IngredientFormTests` 4
(photo first, tablet column, upload, × clears). Screens were also checked on screenshots at 1280×800 and 390×844.

### Review fixes

- **Picker card**: the card is a plain container; the name and meta are a native `<button role="checkbox">` stretched over it, and
  the photo and the pencil are sibling buttons (never nested). No key handler: Space no longer scrolls the list, and the
  checkbox name is the ingredient and its meta only.
- **Photo markup**: `Thumb` renders `<img src>` with the icon fallback (optional zoom, optional tap on the placeholder) and is used
  by the picker, the landscape tiles and the row; no component puts a photo URL into an inline `background-image` any more.
- **Form photo**: «Камера»/«Галерея» sit over visually hidden, focusable inputs (same `<label for>` + `capture` mechanism) with a
  focus ring; the upload spinner also covers an existing photo.
- **Landscape tiles**: a tile without a photo opens the picker on tap, the «Немає» flag lets taps through, the chip's swap icon
  has an `aria-label`, and the duplicated conflict check is one helper. The test of the hidden «Ще …» button now matches a
  real element.
- Tests after the fixes: 210 green (Domain 76, API 67, UI 67); `dotnet build` has 0 warnings.

## Hallmark audit fixes

A Hallmark audit of `docs/` (2026-12-07) found polish-level issues in the prototype and in the app. Both are fixed;
the prototype page was changed on the canvas and exported again.

### What changed

- **Field edges**: steppers, inputs and the description use `--field-edge` (neutral-600, at least 3:1 on the ground
  and on the surface) instead of Nocturne's fainter divider; the search field keeps its edge at rest. The batch
  steppers use accent-600.
- **Focus**: a stepper shows a 2 px accent outline while its input has keyboard focus.
- **Disabled**: «Закінчилось» and the microphone show it by fill, ink and `cursor: not-allowed` instead of opacity.
- **Hit area**: the recipe title reaches 44 px through `::after`, without moving the layout.
- **Motion**: the brewing progress bar scales (`transform: scaleX` from `--done`) instead of animating `width`, and
  has no transition under reduced motion.
- **Contrast**: ghost buttons use accent-400, 4.5:1 over the glow.
- **Numbers**: prices, amounts and stepper inputs use tabular figures.
- **Tokens and overflow**: shadows mix `--shade` instead of literal black; `html` and `body` clip sideways overflow.
- **Copy**: the brewing label is sentence case, without tracked capitals. Dashes and dot-joined fragments in hints and
  captions became sentences: the form's photo hint is two lines, the price hint reads «Вкажіть покупку, і ми
  порахуємо ціну за одиницю», drops add «(1 мл = 20 крап)», the picker footer reads «Немає в наявності: <назви>.
  Буде в «Купити».»
- **Prototype only**: §5.10's side notes; «Купити» and «Немає в наявності» instead of «у списку покупок» and
  «Закінчилось · …»; toasts and the last-batch line without chains of dots; no eyebrow; colour literals moved into
  tokens; the device scales down to fit a narrow window (`zoom`).

### Left as it is

- The gradient look, which the audit flags: the owner chose it.
- « — варіант» in a variant's name: agreed vocabulary.
- Dashes inside full sentences: toasts, validation messages, «Можна диктувати частинами — додане не зітреться».
- Tracked capitals in Nocturne's own `.card-kicker` and `.table th`: the app does not use them, and Nocturne is not
  edited.
- In the prototype: «Перевірений» and «Бракує: …» (the review's vocabulary wins) and the brewing overlay over the
  simulated status bar.

### Tests

The UI tests of the form's photo hint and the picker footer follow the new wording. `dotnet build` with 0 warnings; 210 tests green
(Domain 76, API 67, UI 67). The prototype was checked with `sloplint --render` on its screens; what it still reports is
listed above.

## Brewing picture, stage 1 — engine, soap and perfume

Design: [`v4-brewing-art.md`](../design/v4-brewing-art.md), prototype
[`soap-and-soul-v4-brewing.html`](../design/soap-and-soul-v4-brewing.html). The change is planned in three stages, one pull
request each: (1) the picture engine with soap and perfume, no database change; (2) the «Свічки» line and the jar;
(3) ingredient colour.

### Owner decisions

- _Superseded:_ after «Партію зварено» / «Партію змішано» the screen closes and the toast offers «Повернути» (see the last section). Earlier: the screen stayed open with the finished piece, «Готово» and «Повернути».
- The finished picture shows every layer of the recipe, not only what was ticked.
- «Вийти» on the finished screen is «Готово»; Back shows the same toast once; a batch recorded after the user left shows the
  toast at once. While finished, ticks and the stepper are disabled; «Закінчилось» is not.
- The progress bar is removed; «Додано N з M» / «Усе додано» stays as text.
- No separate finish setting: the line's `ArtShape` implies it.

### What was done

- **Domain**: `ArtRole` and `ArtShape`; every category has an `Art` role and a Ukrainian `Caption`; `LineDefinition.Shape`;
  `LineWords.Finished` («Мило готове», «Парфуми готові»); `Brewing/BrewArt.cs` turns the plan and the ticks into layers
  and a caption, independent of tick order.
- **Client**: `Components/BrewPicture` (inline SVG per shape, layers switched by `data-on` in CSS, `aria-live` caption);
  `BrewSession.LastTicked` and `Toggle`; `Brewing.UndoAsync` is public and returns the restored session; `Stepper` has a
  `Disabled` parameter; `BrewPage` has the picture band (phone), a bigger band (from 720 px) and a left column with the
  picture and the count (from 1024 px), and the finished flow. The bar CSS is gone; the new «Brewing picture» section of
  `app.css` uses Nocturne tokens and named OKLCH tokens for kraft, cream and steel, and stops animations under
  `prefers-reduced-motion`.
- **Not ported** from the prototype: the «Екран не згасне» chip, `.brew-alert`, «Ще є», the mold on the checklist,
  `@container` queries, `.vivid`, the per-line noun in the note.
- **No database change.**

### Tests

Domain: `BrewArtTests` (captions and roles per line, one fill that is the base, order independence, the reused mold shown at
the start and an unticked bottle not, caption from the last tick and its fallback, the finished state). UI: layers and
caption after ticks, the finished screen (every layer, locked ticks and stepper, batch recorded), «Повернути», «Готово»,
«Вийти» and Back showing the toast once, perfume. The two existing `BrewingTests` that expected the screen to close right
after recording now click «Готово».

## Brewing picture, stage 2 — the «Свічки» line and the jar

Design: [`v4-brewing-art.md`](../design/v4-brewing-art.md) («The jar and candles»).

### Owner decisions

- «Свічки» is appended last, after Мило and Парфуми; soap stays first and the default. The `CosmeticLine` enum order equals the
  order of `Categories.Lines`.
- Words: «Виготовити», «Виготовлення», «Виготовляли», «Партію виготовлено», finished «Свічка готова».
- Line: slug `candle`, icon `ph-fire`, base Wax, capacity in grams («Вага свічки (г)»), shape `Jar`; finishing lights the candle.
- Categories: Container («Ємність», `ph-cylinder`), Wick («Ґніт», `ph-line-vertical`), Wax («Віск», `ph-drop-half-bottom`),
  Dye («Барвник», `ph-palette`), Fragrance («Запашка», `ph-drop`, a «6–10 %» hint only), Decor («Декор», `ph-flower-lotus`),
  Packaging («Пакування», `ph-package`). The container is not amortized: it stays on the brew checklist.
- No database migration (enums are strings(32)); `MigrationTests` is unchanged.
- Out of scope: a fragrance-percentage rule, a supplier catalog for candles, ingredient colour (stage 3).

### What was done

- **Domain**: `CosmeticLine.Candle`, the `CategoryKey` values `Container`, `Wick`, `Wax`, `Dye`, `Decor`, `ArtShape.Jar`, the art
  roles `Wick` and `Decor` (the order of `ArtRole` sets the order of the `data-on` tokens), the `Categories.Lines` entry.
- **API/MCP**: tool descriptions are built from `Categories.Lines` by `[LinesDescription]` instead of «Soap or Perfume» and
  «mold/bottle». `RecipeDraftBuilder` was already line-agnostic.
- **Client**: the Jar SVG in `BrewPicture` (ghost, glass, wick, wax, dye, decor, label, wisps, flame with glow and flicker; no
  flame without a wick); named colour tokens in the «Brewing picture» section; on phones only the selected line keeps its
  label in the header (three labels did not fit at 390 px); the manifest and README mention candles.
- **Seed**: sample candle ingredients and two recipes for a fresh development database.

### Tests

Domain: candle words, order and categories, a full candle has nothing missing (theory over the lines), the container stays on
the checklist, its capacity sets the weight and the wax amount, the candle `BrewArt` layers. API: a candle ingredient and recipe
round-trip, a container without capacity is rejected, MCP `list_categories` for Candle, a candle built through MCP, tool
descriptions from the line definitions. UI: a candle batch from the list to «Свічка готова», «Готово» and «Виготовляли сьогодні · N шт»;
no wick, no flame; with reduced motion a lit candle has no flicker; the phone header test covers all three lines and the size of the line buttons (at least 44×40 px).

### Owner decision: later with percentages

The container capacity sets both the candle weight and the wax amount, and the required fragrance (grams) goes on top: 170 g of
wax plus 14 g of fragrance in a 170 g container, so «Разом» understates what is poured. This matches soap (the mold sets the
base, drops go on top). The rules were not changed: the owner postponed it to the percentages work (#41, `docs/changes/ingredients-rework.md` decision 16).

## Brewing picture, stage 3 — ingredient colour

### Owner decisions

- Only categories whose art role is drawn with colour have one: Fill, Tint, Inclusion, Decor (SoapBase, Pigment, Extract,
  PerfumeBase, Wax, Dye, Decor). A perfume's fragrance tint keeps its default.
- Any well-formed `#RRGGBB` is valid and stored upper case; the form offers a palette of 12 soft colours plus «Без кольору»,
  and a saved colour of another value shows as «Свій колір».
- A colour reaches a `style` attribute only after `Palette.IsValid` (a leading `#` and exactly six ASCII hex digits).
- The supplier catalog gets colours from a keyword map; existing rows get them from the `IngredientColor` migration itself (a frozen list), once.
  Seeding never overwrites a user's choice afterwards (null = «Без кольору»).
- MCP: `color` on `create_ingredient` and `update_ingredient`; `"none"` clears it on update.
- An installed app that has not reloaded yet drops `Color` when it saves an ingredient. Accepted.

### What was done

- **Domain**: `Palette` (`Colors`, `UsesColor`, `IsValid`), `IngredientDto.Color`, the validator's
  Ukrainian messages, `ArtLayer.Colors` filled by `BrewArt.For` for valid colours only.
- **Data**: `Ingredient.Color` (`HasMaxLength(7)`), migration `IngredientColor` in both projects, `CatalogSeed.Entry.Color`,
  the migration applies a frozen (id, colour) list (`Migrations/IngredientColorBackfill.cs`, one `UpdateData` per row; a missing row
  updates nothing), so the fill is atomic with the column; the development seed gives its sample ingredients colours.
- **API/MCP**: `color` parameters, `IngredientView.Color`, `CategoryView.HasColor`; descriptions list the categories and palette.
- **Client**: «Колір на картинці» swatches in `IngredientSheet` (buttons with string `aria-pressed`, 44 px hit area), custom
  properties on the `BrewPicture` root.
- **Catalog**: `aromasoap.json` has `color` on 154 of 2413 entries (111 pigments, 24 soap bases, 19 extracts); `tools/aromasoap/scrape.py` has the map and `--colors-only`.

### Tests

Domain: `Palette.IsValid` accepts and rejects (including `#AABBCC\n`, full-width and Arabic-Indic digits), the palette is
valid and unique, `UsesColor` per role, the validator per category, `BrewArt` uses a colour and ignores a malformed one. API:
upper-case round trip, 400 for a malformed colour and for a colour on a mold, MCP create / keep / `"none"` / invalid, catalog
colours are valid palette colours on colour categories, reseeding never refills a cleared colour, a database migrated up to the migration before `IngredientColor` and then to the
latest gets the catalog colours and keeps non-catalog rows null. `MigrationTests` covers both providers. UI: the palette shows for a pigment and not for a mold, a chosen swatch
is saved and pressed on reopening, a custom colour is one more swatch that stays after another is picked and can be chosen again, the jar's tint takes the first dye with a colour, the picture root carries the colour once ticked.

## Ingredient packs («Фасовка»), part 1

Design and rules: `docs/design/packs.md` (mockup: the Claude Design page «Фасовки інгредієнта»). Part 2 («Ціни з сайтів»: a site reader,
«Оновити», «Оновити ціни», undo of a refresh, new products in «Довідник», replacing the Python scraper) is the next section.

### Owner decisions

- Two changes: this one is packs only (model with the source columns, migration, form, cost, «Купити», MCP, seed).
- The chosen pack is the one bought and the one the cost uses; exactly one per ingredient.
- Editing the quantity or price of a site pack by hand makes it the owner's own (its source is cleared). A pack no longer on the site
  keeps `Gone` («немає на сайті»); nothing set it in part 1 (part 2 does).
- A site pack removed with «Прибрати фасовку» is not remembered (it comes back with the next refresh), so packs are a plain child table
  replaced from the DTO, like recipe items.

### What was done

- **Domain**: `IngredientDto.Packs` (`PackDto`, `PackSourceDto`) replaces `PurchaseQuantity`/`PurchasePrice`; `ChosenPack()`;
  `CostCalculator.UnitPrice(IngredientDto)` uses the chosen pack; `IngredientValidator` (1–30 packs, quantity and price above zero, exactly
  one chosen, unique ids) and `PackSource` (plain lower-case host, https URL on that host or `www.` of it, no credentials or port);
  `Formatting.PackQuantity`, `PackSuffix`, `PackSourceLine`, `PackSourceStatus`. `IngredientDto` compares its packs by value.
- **Data**: table `IngredientPacks` (cascade, no soft delete, ids never generated); `Ingredient.Packs` is auto-included. `Mapping.Apply`
  replaces the set and applies the source rule (stored site pack with the same quantity and price keeps its source, a changed one loses it,
  an own or new pack takes a valid incoming source so «Повернути» after a save re-attaches it). Migration `IngredientPacks` in both projects:
  create table, copy every purchase into one chosen pack (pack id = ingredient id, deleted rows included; portable SQL), attach the source
  to catalog rows still holding the catalog's quantity and price from a frozen list (`Migrations/IngredientPackSourceBackfill.cs`, one portable
  `UPDATE` per entry, numeric comparison with a tolerance), then drop the old columns. `CatalogSeed` gives each new entry one chosen pack with its source.
- **API/MCP**: `IngredientView.Packs` (`PackView`); `create_ingredient` makes one own pack; `update_ingredient`'s `purchasePrice`/`purchaseQuantity`
  change the chosen pack. A client from before the packs gets `400` on `Packs` until the app updates itself.
- **Client**: field «Фасовка» in `IngredientSheet` (tiles, editor under the chosen one, «+», «Прибрати фасовку», grey source line); «Купити» rows
  name the pack («Лаванда французька · 50 мл», nothing for «1 шт»).

### Tests

Domain: cost from the chosen pack (drops, molds), the validator, pack and grey-line texts. API: a database migrated from before the packs
(chosen packs, ids, sources only for unedited catalog rows, deleted rows), every catalog URL is a valid source, seeded entries have a pack,
the source rule (kept, cleared on edit, re-attached, gone flag), refused sources and pack sets, restore brings packs back, MCP. UI: a new
ingredient opens with an empty pack, tap = choose, tap the chosen = editor, add/edit/remove saved with «Зберегти», no removal of the last pack,
the grey line and its link, hiding on edit, «немає на сайті», three columns of 44 px tiles at 390, 768 and 1280 px, the pack in «Купити».
Existing tests changed on purpose: the form's «Додати» button is matched exactly (the «+» tile is «Додати фасовку»).

## UX fixes: amounts, brewing time, labour, undo, persistence

Owner decisions are in the task; this is what was built, in the order of the commits.

### What was done

- **Amounts.** `Domain/Catalog/Amounts.cs` replaced `Units.Step()`: the fine step depends on the value (drops and pieces 1,
  otherwise a table by range), `Up`/`Down` snap to the step of their range, `Min` is the smallest amount, `Presets` offers the typical
  amount and the amounts used in other recipes of the line (at most five). The `Stepper` buttons are 48 px filled; the amount is a
  button that opens `AmountSheet` (photo, name, unit price, the amount typed or stepped with −/+ fine and coarse, «Швидко:» chips,
  «Готово»). A typed value ≤ 0 becomes the minimum. «Обов’язково» and the «Склад» counter are gone (the dashed empty slots, «Не обрано: …» and the `Required` flag stay).
  On phones an item is a row (56 px photo, name, stepper, «×» in the photo's corner), from 720 px a flex row with a 64 px photo, from 1024 px the tiles.
- **Brewing.** No finished screen: the last tick draws the finished picture (`BrewArt.Finished` = everything ticked) and the
  caption «Усе додано. Залишилось натиснути «<Words.Done>»» («Партію зварено» for soap); that button records the batch, leaves the screen and shows «Партію записано: N шт» with «Повернути».
  The timer starts at the first tick, counts only while the screen is open and the app visible (`soapAndSoul.onVisibility`), shows
  «Виготовлення · 12 хв» (`LineWords.Session`) and is kept in the session. When everything is ticked «Час» (showing the same measured minutes as the title; a typed value wins) and «Вага 1 шт» appear.
  The measured time is recorded whenever the timer ran (at least one tick; minimum 1 minute when recording); the weight only when everything is
  ticked. They are sent as `BatchRequest.Minutes`, `PieceWeight` and written to the recipe (`TimeMinutes`, `Weight`; the recipe's `Version` bumps).
  Undo removes the batch and restores the recipe's time and weight only if it is the latest batch and the recipe still holds what the batch wrote.
- **Labour.** One hourly rate (`AppSettings`, one row, `GET|PUT /api/settings`, `Version` conflict): labour per piece = rate × time ÷ pieces of
  the last batch. `CostCalculator.PieceCost` gives materials, labour and total; the list and the recipe screen show the total, the cost bar
  «Матеріали X грн · Робота Y грн» when the rate is above 0. The labour of a batch scales with the count (per-piece labour × pieces): it is an estimate from
  the last batch, and the measured time corrects it. MCP: `costPerPiece` is the total, plus `materialsPerPiece` and `labourPerPiece`.
- **Undo.** `RecipeUndo` (Domain) restores only what the action changed and later edits did not. Toasts: «Прибрано: <назва>», «Замінено: <стара> → <нова>»,
  «Фото замінено», the automatic «Запашки прибрано» / «Ефірні олії прибрано», the voice draft, «Куплено: N»,
  «Видалено: <назва>», «Збережено: <назва>» (wording as in `docs/design/vocabulary.md`). Ingredient delete is a soft delete that only hides it and its items in recipes; `POST /api/ingredients/{id}/restore` brings
  them back (an item that now breaks a rule, such as a second single item, is dropped). `ConfirmSheet` is gone.
- **Persistence.** `DeviceStorage` (localStorage) keeps brewing sessions (12 h, loaded paused), the last line and the sort per line.
  Damaged, unknown or expired values are ignored.
- **Other.** `LineWords.MakeIcon` (pot, eyedropper, flame) on the card and the cost bar button; the card button shows its word from 720 px;
  «Купити» has a primary «Готово» in a footer; the chips for extra ingredients lose the ⇄ mark.

### Review fixes

- The amount panel got its styles (`.amount-*` in `app.css`, after the design's `.pop*`); its «−» buttons are labelled with the step `Down` really takes (`Amounts.FineBelow`), and an empty field keeps the previous value.
- «Час» / «Вага 1 шт» share the width of the count card (`min-width: 0`, `width: 100%` on the inputs).
- `RecipeUndo` also restores `Name`, `Description` and `TimeMinutes` (a voice draft writes them) and takes out an added item whatever its amount now; `Amounts.Down` never raises a value.
- The automatic notices are tracked undo toasts (dismissed when the screen is left); unticking an ingredient in the picker offers «Прибрано: <назва>» with «Повернути».
- The amount button's accessible name carries the value and unit.
- A save that conflicts (e.g. an undone batch bumped the version while an edit was pending) is merged three-way by `Domain/Selection/RecipeMerge` (base = the last saved copy: local changes win, server-only changes are taken, items are merged per ingredient) and saved again; only a field or item changed on both sides to different values keeps «Рецепт змінили на іншому пристрої».

### Design notes and deviations

- The photo of an item is 56 px on phones and 64 px from 720 px; the remove hit area is 36 px on phones, 44 px from 720 px (it overhangs the photo's corner).
- The list header has the gear next to «Купити»; below 720 px the three line buttons are icon-only (the label stays as `aria-label`).
- Undo toasts of the recipe screen are dismissed when it is left, because their action edits that screen's editor (an exception to «toast actions must not depend on the page»).
- The save of an ingredient is undone by saving its previous values with the version it was saved at; a later change makes it a conflict and an error toast.
- The timer is persisted on every change and every 30 s while the brewing screen is open.

### Not verified here

Real-device behaviour of the wake lock and of page visibility (screen off, another app) on Android; the voice draft's undo has no UI test (the
voice provider is off in tests) and relies on the same `RecipeUndo` path that the Domain tests and the other toasts cover.

## Ingredient packs («Фасовка»), part 2: «Ціни з сайтів»

Rules: `docs/design/packs.md` («Refresh»). Wording: `docs/design/vocabulary.md` (the owner's exception for «Оновити ціни» / «Оновити»).
Mockup: the Claude Design page «Фасовки інгредієнта» (the grey line with «Оновити», the «Налаштування» frame).

### Owner decisions

1. Editing a site pack's quantity or price by hand makes it the owner's own (part 1): a refresh never touches own packs.
2. A pack no longer on the site stays and says «немає на сайті» (`Gone`); the mark goes when it is back.
3. A full refresh adds new products of the site to «Довідник» (`InStock = false`) and new sizes of a known product as tiles; the chosen pack
   never changes by a refresh (only its price, if it is a site pack).
4. «Оновити ціни» and «Оновити» are allowed for prices (a vocabulary exception); saves still say «Збережено».
5. The Python scraper is ported to C# (`Api/Sites/AromasoapReader`) and `tools/aromasoap` is deleted; `aromasoap.json` stays as the frozen seed.
6. «Повернути» restores everything the refresh changed: prices, «немає на сайті» marks, added tiles, new «Довідник» entries (unless used in a
   recipe or saved since). The «оновлено» dates stay.
7. A site pack removed with «Прибрати фасовку» is added again by the next refresh (no memory of removals).
8. Anyone can start a refresh (the API has no authentication); one refresh applies at a time.
9. The 5-minute pause is a reuse of the last read: a site is read at most once per 5 minutes (`Sites:PauseMinutes`), a failed read included,
   simultaneous refreshes share one read. No refusal, no 429, no new string.
10. Molds sold in sets keep part 1's rule: one pack «1 шт» priced per piece from the smallest set, so the 401 seeded set prices keep matching.

11. (Review of the first version.) A new «Довідник» entry also stays on undo if it was saved after the refresh (e.g. marked «В наявності»).
12. A catalog ingredient whose last site pack was removed by hand is found again by its id (`CatalogSeed.IdFor(url)`): the next refresh adds its
    site sizes back as tiles (not chosen) and does not add the product again.

### What was done

- **Domain**: `SiteDto`, `PriceRefreshRequest`, `PriceRefreshDto`; `Formatting.Refreshed` (used by `PackSourceStatus`). No entity change, no migration.
- **Api `Sites/`**: `ISiteReader`/`SiteProduct`/`SitePack`; `AromasoapReader` (listing parser, sizes, units, filters, the scraper's single pick as
  `ChosenQuantity`, every size as a pack, a product page only for a NEW mold whose weight is not in its name, at most 20 per read, only for
  addresses that pass `PackSource.IsUrl`); `NameColors`; `AddSiteReader<T>` (fixed address, no redirects, 30 s, 32 MB, generic User-Agent);
  `PriceRefreshState` (the read per site reused for the pause with its own 60 s budget, the apply lock, the last 20 refreshes for 15 min);
  `Services/PriceRefreshService` (matching by `(SourceUrl, Quantity)`, `Gone`, new tiles up to 30 packs, new products on a full refresh only, the
  guard against a broken page, one `SaveChanges` per site with one retry on a concurrency conflict, `Version` bumped only for more than a date;
  undo skips ingredients saved since). Endpoints `GET /api/sites`, `PUT|DELETE /api/price-refreshes/{id}`. No MCP tool.
- **Client**: `ISiteStore`; `Services/PriceRefresh` (running flag, reload of the loaded lines, the toasts, «Повернути»); `SettingsSheet` section
  «Ціни з сайтів»; `IngredientSheet` «Оновити» in the grey line, and the open form takes the refreshed packs and `Version` through a `_base` copy
  (`OnSaved` now also passes the values the save replaced, so «Повернути» after a save restores the refreshed ones).
- **Deleted**: `tools/aromasoap` and its `.gitignore` lines.

### Tests

The parser tests run on fixtures built to the shapes the scraper's regexes expect (`tests/SoapAndSoul.Api.Tests/Fixtures/aromasoap`); their expected
values (`expected.json` and the inline data) were produced by running the Python scraper's functions on the same fixtures (its `fetch` patched to read
them) before the script was deleted. The live site could not be reached from the sandbox, so the real markup is unchecked: the first production run may
fail, and the reason of every failure is logged. API: `PriceRefreshApiTests` (prices and counts, dates only, `Gone` set and cleared, own packs, a pack
removed by hand, the 30-pack limit, new products, deleted and same-name products, the guard, an empty page / 500 / redirect / oversize page, one
ingredient, the repeat of an id, the pause and its reuse after a failure, undo including edited and used entries, the oldest date of `/api/sites`).
UI: `PriceRefreshTests` in their own collection and app. Nothing reaches the network: `ApiFactory` always installs `FakeSite`.

### After review

`RefreshedAt` is the time the site was read, so a reused read writes nothing for unchanged packs; the guard ignores packs already `Gone`; one failing
product page (timeout, parse) no longer fails the site and a page that gave no weight is not fetched again (in memory), so the 20-page budget reaches
other molds; reads happen inside the apply lock (no shared in-progress read); the HTTP client decompresses and sends `Mozilla/5.0`; undo answers 409
when it restored nothing («Не вдалося повернути ціни»), retries a concurrent save once and keeps an entry a recipe took meanwhile; a save conflict is
«Не вдалося оновити ціни», not a failed site; the client asks again once with the same id after a timeout and shows the result even when the reload fails.
The client's 100 s `HttpClient` timeout is unchanged (the read budget stays 60 s).

### Notes

- The state of refreshes is in memory: it needs one App Service instance (as today) and an undo is lost on a restart («Не вдалося повернути»).
- The first production refresh adds the other sizes of most products as tiles: N will be about 2000 and most catalog ingredients get a new `Version`.

## Recipe screen and picker fixes: name, caret, slot order, «Новий інгредієнт»

Five bugs the owner reported from the Android tablet and phone (December 2026).

### Owner decisions

1. Photos from Google Photos that are missing from the tablet's picker are not an app bug: no code change, the workaround is
   documented below.
2. «Новий інгредієнт» is the first entry of the picker at every width, the phone included.
3. "Tile mode" is the picker's photo-card grid from 720 px.
4. A second item of a category that is already in the recipe stays with its category; only optional categories go to the end,
   in the order they were first added.
5. The recipe constructor is out of scope.

### What was done

- **The recipe name lost its trailing space.** After an auto-save with no edits in flight `RecipeEditor` replaced its working
  copy with the server's, and the server trims the name (`Mapping.Apply`), so the field being typed in lost a trailing space and
  the next word was glued to the previous one. The editor now always keeps its own fields and takes only what the server sets
  (`Version`, `UpdatedAt`, `CreatedAt`, `IsDraft`, `LastBatch`); `RecipeMerge` compares names trimmed, so a server copy that
  differs only by the trim is not a change or a conflict, and the typed name is kept.
- **Clearing «Вага 1 шт» or «Час партії» wrote 0** into the field while it was being typed in. An empty (or not yet readable)
  value now changes nothing; the recipe keeps its value until a number is typed. The description and the ingredient form
  keep their raw text already (the form saves only with «Зберегти»).
- **The caret could not be dragged on an Android phone.** Two causes on our side: the value written back into the focused
  field (the first fix), and `soapAndSoul.focus`, which selected the whole text whenever a field opened for editing, so a long
  press fought the selection. Now only the fresh name of a new recipe or variant is selected (typing replaces it); other text
  fields get the caret at the end. Number fields are still selected (they have no caret position). No `touch-action`,
  `user-select` or `preventDefault` in `app.css` / `app.js` touches inputs.
- **A newly added ingredient appeared in the middle of the composition.** The slots followed the line's category order, so an
  optional category (soap: «Запашка», «Ефірна олія», «Інструменти»; candles: «Барвник», «Декор») sat between required ones.
  `Categories.SlotOrder(recipe, lookup)` gives the required categories in line order, then the optional categories that hold
  something in the order their first item was added, then the empty optional ones. The rows, the landscape tiles and
  «Додати за бажанням» use it; the «Додати» chips keep the line order so the row does not jump. Items are appended and their
  position is saved, so the order survives a reload; `RecipeUndo` puts a removed item back at its index, so an undo restores
  the order too. Perfume is unchanged (all its categories are required); brewing keeps its own order.
- **«Новий інгредієнт»** is the first child of the picker list: a dashed card the size of a photo card in the grid from
  720 px, a dashed first row on a phone. It was after the list, past 60 cards and «Показати ще».
- **Photos from Google Photos (no code change).** The cause is not confirmed on the device. The likely one: Android's photo
  picker offers a web page only the photos stored on the device, so a photo taken on the phone and still only in the Google
  Photos cloud is not offered on the tablet until Google Photos has synced it there. A second possible cause: the gallery input
  accepts only PNG, JPEG and WebP (`PhotoPicker.razor`), so a photo the phone saved as HEIC/HEIF stays hidden even after a sync
  or a download, because both keep the original format. The workaround: open Google Photos on the tablet and let it sync, or
  download the photo to the tablet; for a HEIC photo, or if neither helps, take the photo with «Камера». `accept` stays
  PNG/JPEG/WebP: HEIC cannot be decoded by the browser's resize step.

### Tests

Domain: `Categories.SlotOrder` over the three lines (with an unknown ingredient and a second item of a category), the merge of
a name that differs only by a trailing space. UI: a trailing space survives auto-save and typing goes on after it; clearing the
weight keeps the old value; an existing name opens with the caret at its end, a new recipe's name fully selected; candles:
«Декор», «Барвник» and a second «Декор» go after «Пакування» in the order added, also after «Прибрати» and «Повернути», and the
landscape tiles follow the same order; «Новий інгредієнт» is the first entry and the size of a card at 390, 800 and 1280 px.
No existing test changed: none asserted the old slot order or the position of «Новий інгредієнт».

### Not verified here

No Android device is available here:

- dragging the caret in the recipe name, the description and the ingredient form's «Назва» on an Android phone in portrait
  (the ingredient form had neither cause above, so if it still fails there, the cause is elsewhere);
- the Google Photos behaviour, its cause (cloud-only or HEIC) and the workaround on the tablet;
- the picker's «Пошук» on a phone: it never went through `soapAndSoul.focus`, so if the caret still cannot be dragged there,
  the cause is elsewhere.

## UI polish (Dec 2026)

Owner's decisions of 2026-12-12 on keyboard, list, recipe screen, picker and packs. Nothing in the data model or the API
changed; `ListState` still reads the stored shape it wrote before.

### What changed for the user

- **Escape** closes the top layer, one per press: the photo viewer, the confirmation, the ingredient form, the amount panel,
  the picker, the «⋯» menu, «Налаштування», «Купити». With no layer open it goes back: the recipe screen returns to the
  list (an untouched new recipe is discarded, as with «Рецепти»), brewing leaves and keeps its session (as «Вийти»), and on
  the list it clears a search that has text. While the recipe's name, description or a metric is being edited, Escape ends
  the edit only. Escape in a field of a sheet leaves the field first, so a typed amount is kept.
- **Enter** presses the open sheet's main button («Готово», «Зберегти», «Додати»), except in a multi-line field and in a
  search field (there it only hides the keyboard, so the picker's search never closes the picker).
- **Swipe down** on a sheet's grabber or title closes it like Escape; a short drag springs back. Fields and buttons in a
  sheet's head keep their own cursor and scrolling.
- **Unsaved changes**: closing the ingredient form by Escape, swipe or the scrim with changes asks «Зберегти зміни?»
  («Ви змінили інгредієнт. Якщо не зберегти, зміни зникнуть.») with «Не зберігати» and «Зберегти». «Скасувати» still
  closes at once.
- **Focus** never changes an element's size; elements of one kind share one size (chips 40 px, 44 px from 720 px).
- **Recipe list**: «Рецепти» and a round «+» («Новий рецепт», the gradient) share the title row; the floating
  «Новий рецепт» and its bottom band are gone. The line switch («Лінія»: Свічки, Мило, Парфуми) sits in the title row on a tablet and in its own
  row on a phone: 48 px high, 15 px labels, 20 px icons; the chosen line has a tint and a 2 px ring in its colour.
- **Line colours**: candles 70, soap 200, perfume 330 (OKLCH hue). They tint the list, recipe and brewing screens, the cards,
  photo placeholders, the card's «Зварити» and the chosen line button; never the accent, focus or warnings.
- **Search**: a ✕ «Очистити пошук» inside the field; beside it «5 рецептів», or «Знайдено 2 з 5» while searching; nothing
  found says «Нічого не знайдено за «…». Спробуйте коротше слово.» Gap 16 px under the tools on a phone, 24 px on a tablet.
- **Sort** is one button «Сортування: Нещодавні» that cycles the app's three orders; its width does not change.
- **No ingredient filter** (button, sheet and stored field are gone).
- **Bottom bar** on the list: «Купити» (with its count) and the gear «Налаштування». Toasts sit above it.
- Chips and buttons use `--radius-md`.
- **Cards** («Підпис»): the whole card opens the recipe (a stretched link), lines have fixed heights, padding 14 px
  (18 px from 720 px), a bottom row holds only «Зварити», filled in the line's colour with its label at every width;
  there is no «⋯». The swipe actions are «Дублювати» and «Видалити». Tablet grid `minmax(360px, 1fr)`.
- **Recipe screen**: no «Чернетка» tag; a draft shows «Чернетка до першої партії» with `ph-flask` in the line's colour.
  The «⋯» menu has «Дублювати» (copy named «<name> — копія», toast «Створено копію») and «Видалити».
- **Picker**: a tap anywhere on a card, the photo too, picks it; no zoom. The card's only buttons are the pencil
  «Редагувати» and «В наявності». The recipe screen's slots keep «Збільшити фото».
- **Packs**: the form opens with the chosen pack's editor open (else the first pack's); tapping another tile chooses it and
  keeps the editor open; tapping the chosen tile closes and opens it.

### How it is built

- `EscapeStack` (scoped service): a stack of close callbacks and the one source of truth for the top layer. `Sheet` and
  `PhotoViewer` push one on init (its id goes into `data-layer`) and pop on dispose; the list, recipe and brewing pages
  push their root action. `soapAndSoul.onEscape` (one document listener, started by `MainLayout` after `AppUpdates`)
  blurs a focused field first and passes that to the close callback (`leftField`), presses a sheet's `[data-main]` on
  Enter only if `IsTop(layer)` agrees, and on a swipe-down asks `OnEscape(false, layer)`, which closes the sheet only if
  it is the top layer; Escape is ignored while that close is pending. A drag swallows only the click that ends it, and
  a sheet that springs back gets its inline styles back. No component listens for Escape on its own.
- `LineDefinition.Hue`; `Lines.HueStyle(line)` writes `--line-hue` with the invariant culture; `.line-tone` turns it into
  `--line-c`, `--line-soft`, `--line-wash` and the placeholder steps.
- `Formatting.Recipes(count)` agrees «рецепт / рецепти / рецептів» with the number.
- `RecipeActions.DuplicateAsync` replaces the variant action; `CopySuffix` is « — копія».
- `IngredientSheet` keeps a snapshot of the form as opened (packs compared in any order) to tell unsaved changes; a price
  refresh adopted while nothing was edited refreshes the snapshot.

### What this supersedes

- Stage 3 and the UX review §5.1: the floating «Новий рецепт», the sort chip, the ingredient filter, «Купити» and the gear
  in the header, the card's icon-only «Зварити» on a phone.
- The vocabulary rows «Варіант», «Створити варіант», «… — варіант», «Створено варіант» (back to «Дублювати», «… — копія»).
- Stage 4: the «Чернетка» tag in the recipe status.
- Stage 7 and `v4-picker.md`: the picker photo opening the viewer.
- Packs part 1: the editor opening only on a second tap of the chosen tile.
- The grabber is now shown on a tablet too, since it is the swipe handle.

### Decisions taken here

- The app's three sort orders are kept (the mockup shows four).
- The «+» is icon-only at every width (44 px), with `aria-label` and `title` «Новий рецепт». (Superseded: see «Line colours, follow-up».)
- «Новий інгредієнт» stays the picker's first entry («Новий: …» is a retired word).
- The line order is Свічки, Мило, Парфуми (owner decision on the PR review) everywhere lines are listed: the switch,
  `Categories.Lines`, «Купити» and the MCP descriptions; domain and UI tests fix it. This supersedes the candle stage's
  «appended last». The app still opens on «Мило» for a new user (`ListState`'s default), and the `CosmeticLine` enum keeps
  its order (Soap, Perfume, Candle), so stored values do not change.
- The card's bottom row is always there, so cards with and without «Зварити» are the same height.
- A recipe card does not take Nocturne's `.card` class: its padding would add to the card's own 14 / 18 px. Keyboard focus
  on a card is an inset ring on the whole card (like the picker's), so the swipe row cannot clip it.
- The sort button's icon keeps the normal icon colour; only the line switch's icons take the line colour.
- «Прибрати фасовку» still closes the editor; the confirmation's «Зберегти» is disabled while the form is invalid.

### Tests

Domain: line hues (values, at least 60° apart), `Formatting.Recipes`. UI (`KeyboardTests`): Escape over viewer, form and
picker one layer at a time and then back to the list; Escape in the amount panel keeps the typed value; the menu,
«Налаштування» and «Купити» close on Escape; Escape twice on a new recipe ends the name edit and discards it; Escape in
brewing keeps the count and ticks; Enter saves the ingredient form; the unsaved-changes question («Не зберігати»,
«Зберегти», Escape on the question, a tap on the scrim); Escape closes the photo chooser; Enter in the picker's search
keeps the picker open; only the grabber and title are drag handles; swipe down on the grabber (a short drag leaves no
inline styles). List: the line order and soap as the first screen, the card padding, ✕ only for a trimmed query and focus
back in the search. List: header at 390/360/320 px, line ring and hues, search
count and clear, nothing found, Escape clears the search, sort width, a tap near a card's edge opens it, no filter.
Changed: «Дублювати» instead of «Варіант» (list and menu), sort locators, the card's label at 390 px, the draft status line,
the picker photo selects, the pack editor open on open (single taps instead of double), the amount panel's Enter.

### Not verified here

No .NET SDK or browser was available while this was written: nothing was built or run. The swipe-down gesture on a real
touch screen and the Escape key on an Android tablet's keyboard are not verified.

## Line colours on every screen and window (Dec 2026)

Audit: `docs/changes/line-colours-audit.md`. The selected line (candles, soap, perfume) now colours its whole screen and
every window of it, not only a mark and a wash. No visible text changes.

- Inside `.line-tone` the accent ramp (`--color-accent*`) keeps the lavender ramp's lightness at the line's hue, with
  chroma capped so all three hues fit sRGB; the gradient's second stop (`--color-rose`) is the same hue at
  `oklch(.74 .11 h)`. `--grad`, `--grad-soft`, `--surface-lift`, `--edge`, `--lift`, `--glow`, `--rule-grad` and `--tint`
  are declared in one `:root, .line-tone` block, because a custom property resolves `var()` where it is declared.
- Not following the line: the focus ring (`--focus`, root only, lavender accent-300), `--color-warn` (candles' hue 70 is
  close to it, so a warning always carries text such as «Немає…»), and the brewing picture's default colours (`--app-*`
  root pins). Layers with no line stay lavender: Shopping, Settings, toasts, the photo viewer, boot, not found, the page
  backdrop from 560 px, `theme-color` and the manifest.
- `Sheet` takes `Line` (it adds `line-tone` and `--line-hue`) instead of `Style`; `PhotoPicker` takes `Line` for its
  chooser; the confirm and «⋯» menu sheets get the line too.
- `.screen.line-tone` has an opaque ground under its wash and glow, so the root lavender glow of `.app` does not show
  through. `.btn-ghost` text uses `--color-accent-300` (4.8:1 at the worst point). `.list-foot` gets the same top rule as
  the other bottom bars.
- (Superseded: the focus ring follows the line, see «Line colours, follow-up».) The focus ring is lavender accent-300 (about 3.5:1 or better at the top left of a line screen; it was 2.3:1 with accent).

Tests: UI `LineColourTests` (contrast of the primary button stops and the accent per line and screen, three different
accents, focus and warning colours equal to the root, sheets carrying the line's hue, none on Shopping and Settings, the
brewing picture's colours the same on every line).

## Ingredients shared across lines (Dec 2026, #32)

Spec: [`ingredients-rework.md`](ingredients-rework.md) (decision 1, «Shared materials»). An ingredient now belongs to its
**category**; each line lists the categories it uses, and an ingredient is offered in every line that uses its category.

- **Mapping** (`Categories`, data, not branches): `Fragrance` → soap and perfume; `Packaging` → candles and soap; every other category one line.
  `Categories.LinesOf(key)` gives the lines in display order, `Categories.Definition(key)` the line-free definition. A test keeps a shared
  key the same (label, icon, units, flags) in every line.
- **Candle fragrance** is its own category, `CandleFragrance` («Запашка», grams, candles only), as the candle table of the spec says; the
  migration re-keys the existing candle `Fragrance` rows (deleted ones too).
- **`Ingredient.Line` is gone** (column, entity, `IngredientDto`, `SiteProduct`; the index is now on `Category`). One migration per provider:
  the re-key first (hand-written `UPDATE`), then the index and the column. `GET /api/ingredients?line=` lists the line's categories.
  Validation: the ingredient knows only its category («Невідома категорія.»); a recipe item must be of a category its line uses
  (««{name}» не підходить для цієї лінії.»); changing a saved ingredient's category is refused («Категорію інгредієнта змінити не можна.»).
- **Price refresh** matches by (source URL, quantity) as before; the «new product» name check and the guard are by category.
- **MCP**: `IngredientView` and `CategoryView` carry `lines`; `add_recipe_ingredient` accepts an ingredient whose category the recipe's line
  uses and otherwise names the lines it belongs to; `create_ingredient` keeps `line` only to check the category.
- **Client**: `CatalogState` keeps one object per ingredient id. A save, delete or restore of a shared ingredient updates every loaded
  line that lists it; a new one is added to every loaded line that uses its category; a delete or restore reloads the recipes of those
  lines. «Купити» is one row for an ingredient used by several lines, ordered by the first line (display order) of the recipes that use it.

Owner decisions: the app of a device that was not reloaded after the deploy breaks until it is (as in #50); the ~312 catalog
fragrances now also show in perfume, in drops, and duplicates between soap and perfume are not merged (#30); consumables are deferred to #35.

Not done: vessel sizes as packs, unit changes and conversion, «one of» groups, the brewing block for missing required categories,
new categories, removing `Decor`, `ExclusiveWith` as data, stock counts, percentages.

## Line colours, follow-up (Dec 2026)

Owner feedback after the line-colours change; supersedes the icon-only «+» and the pinned focus ring above.

- The list's «+» is the labelled button «+ Новий рецепт» in the title row beside «Рецепти» (no bottom band; about 266 px needed, 288 available at 320 px). The pack tile «+» shows the caption «Додати» (`aria-label` «Додати фасовку» stays).
- `--focus` is the line's accent-300 and is declared in the `:root, .line-tone` block, so every focus frame (buttons, search, name, notes, ingredient form, amount, metrics) follows the line. Contrast 4.78 to 4.96 at the top left of a line screen, at least 7.6 on a surface. Settings, Shopping and toasts stay lavender; `--color-warn` and `--app-*` stay pinned.
- Lifted surfaces were near-identical on the three lines because the card tint was `color-mix(in oklch, line, surface)`, which pulls the hue toward the surface's (278). `--surface-lift` is now built from `--lift-from`/`--lift-to`, oklch values at the line's own hue (`.35 .045` / `.29 .025`); thumbs use `--line-dim`; edges use `--line-edge`. Text on them keeps at least 9.1:1, neutral-400 at least 5.5:1.
- The weight and time panels are 48 px high, with a 12 px label, the line-coloured icon and the line edge; editing shows the focus outline instead of the old `.on` ring.

Tests: `LineColourTests` (focus follows the line, fields of every kind, `--lift-from` distinct per line and its contrast, metrics height and icon colour), `RecipeListTests` (the labelled button at 320 to 800 px), a pack tile caption test, and `CssGuardTests` (no raw colour literals or oklch mixes with opaque neutrals in `app.css`).

## «Комора» (issue #30, Dec 2026)

The ingredients get a screen of their own, shaped like the recipe list (design: `docs/design/ingredients-screen.md`, variant F, and the owner's
decisions there). It replaces «Купити».

- **Entry and routes**: the list's bottom bar holds «Комора» (a link to `/pantry`, the badge counts what the «Купити» badge counted) and the gear.
  `/pantry` is «Усі» lines, `/pantry/{slug}` one line. The shopping sheet and the bulk «Куплено» are gone; `ShoppingList` stays for «Немає: …» and the badge.
- **What it holds**: ingredients in stock or used by any recipe of any line (drafts included); the rest of the Довідник only as search results under «З довідника».
  «Спершу немає» ranks missing ingredients that made recipes need, then those only drafts need, then the rest, by name. No model change.
- **Rows and tiles**: a 48 px stock mark («Куплено: …», «Закінчилось: …», «Повернути»); the row keeps its place until the order changes; «Немає · для 2 рецептів».
  Category chips (several at once, one per category name), «+ Новий» (form, or a chooser of categories with their lines), colour per line under «Усі».
- **API**: `GET /api/ingredients` filters (`line`, `category`, `scope`, `q`), sorts (`sort`), pages (`skip`, `take`) and answers the total in `X-Total-Count`;
  a paged answer carries `RecipeCount`. The page never loads whole lines (see [`docs/architecture/server.md`](../architecture/server.md#ingredient-query)).
- **Client**: `IngredientActions` (shared with the recipe screen), `CatalogState.Absorb`, `LineSwitch` with «Усі», `IngredientSheet` with an optional line.

Out of scope: «Вироби», sets, merging the duplicate fragrances, «Оновити ціни» from «Комора», a creation time on ingredients.

## «Комора» in three groups, «Треба замовити» (13 Dec 2026, follow-up to #74)

The owner's decision (`docs/design/ingredients-screen.md` «G»): «Комора» and «Довідник» are one list, and the difference is the stock state.

- **Model**: `Ingredient.ToOrder` beside `InStock` (migration `IngredientToOrder` in both providers; stored as `ToOrder && !InStock`); `Domain/Shopping/Stock.cs` has the three states.
  Leaving «В наявності» anywhere (brewing's «Закінчилось», the recipe screen's and the picker's stock button) means «Треба замовити».
- **Screen**: three groups with counts, each by name; marks «Закінчилось» / «Куплено» / «Треба замовити» and «Прибрати» with «Повернути» restoring the exact state; no sort button, no «З довідника», no «Немає» flag.
  The badge on «Комора» counts «Треба замовити». A recipe's «Немає: …» stays derived from the stock.
- **API and MCP**: `GET /api/ingredients?stock=toorder|instock|orderable` replaces `scope` and `sort` (a page is ordered by name); `RecipeCount` is gone; MCP `stock` replaces `inStock`.
- **Removed**: `Pantry` (`Holds`, `RankOf`), `PantryScope`, `IngredientSort`, the pantry sort in `ListState`, `ShoppingList.Build`/`Count`, «для N рецептів».


## The picker takes the look of «Комора», the stock pill (19 Dec 2026)

The owner's decisions (`docs/design/v4-picker.md`, `docs/design/ingredients-screen.md` «H»):

- **One set of components** for «Комора» and the picker: `IngredientGroup` (header with count, «Показати ще»), `IngredientRow` (the `pf-*` row or tile; the picker adds
  the selection state, the check badge and the pencil) and `StockPills`. The old picker CSS (`.pick*`, the tabs, the round stock icon) is removed.
- **Picker groups** «В наявності», «Треба замовити», «Можна замовити» with counts replace the tabs «В наявності» / «Довідник»; search as in «Комора»; 60 and «Показати ще» in the last group.
- **The stock control is a labelled pill** in both («Закінчилось», «Куплено», «Треба замовити», «Прибрати»), 48 px high, no `aria-pressed`; the picker's pill goes through
  `IngredientActions.SetStockAsync`, so it shows the toast with «Повернути» (it showed none before).
- `Stock.Title` and `Stock.After` in `Domain/Shopping` hold the group names and the state a pill leads to.

## Tag filters in the picker (19 Dec 2026, #42)

The owner's decisions (`docs/design/v4-picker.md` «Tag filters»): filters are derived, with no model change and no migration; the theme of a mold is later.

- **Domain**: `Domain/Catalog/IngredientTags.cs` (`TagFilter` Color, Material, Size) derives the tags: colour from the stored `Color` (palette name, «Свій колір», «Без кольору»; only after `Palette.IsValid`),
  material of a mold from its name (regexes with a match timeout), size of a mold from its capacity (bands 50/100/150, a bound belongs to the band above).
  `CategoryDefinition.TagFilters` is the data that says which filters a category has (colour on the dyes only, material and size on the mold); the page never branches on a line or a category.
- **Picker**: chip rows under the search (`pf-chips`, no visible row label; one row per filter); any chip of a row matches, rows combine, the search combines, the paging starts again, a picked ingredient stays listed.
  Only tags some ingredient has are drawn; a row with one tag is not. A category without filters has no chips.
- **Vocabulary**: the tags and the row names («Відтінок», «Матеріал», «Розмір», assistive technology only) are in `docs/design/vocabulary.md`; «Колір» stays the picture colour.
- **Tests**: `IngredientTagsTests` (names, band edges, custom and no colour, which categories have filters) and six in `PickerTests` (chips only for dye and mold categories, none for wax and a perfume base, OR within a row, AND across rows, with the search, paging reset, a picked item stays, a marked row keeps its group).

## Category units and «Додаткові матеріали» (20 Dec 2026, #77, #82)

Spec: [`ingredients-rework.md`](ingredients-rework.md) (decisions 11 and 19; status in «Issues #77 and #82: status»).

### Owner decisions

- The candle dye is in г only (not г or мл); rows in краплі become г (÷20, 1 мл ≈ 1 г) in the same data step as the extracts.
- The extract is optional, in мл or г; rows in краплі become мл (÷20).
- Fragrances (soap and perfume, one definition) and essential oils are in краплі or мл, краплі first. A perfume row keeps its stored
  unit; showing it in мл, and converting recipe amounts when an ingredient is switched between краплі and мл, are follow-up issues.
- The catalog's CO2 extracts become 0,15 мл (3 крап); the frozen `aromasoap.json`, `CatalogSeed.IdFor` and the backfills are not edited.
- «Додаткові матеріали» (luffa): soap only, optional, шт, after «Ефірна олія» and before «Пакування», icon `ph-puzzle-piece`, nothing drawn.
- Devices are reloaded after the deploy (D2): a stale app does not know the new category.

### What was done

- **Domain**: the units in `Categories`; `CategoryKey.AdditionalMaterials` right after `EssentialOil` (the unpaged ingredient list sorts
  by the enum; enums are stored as strings, so no schema change). The validator's unit check now refuses an extract or a candle dye in
  краплі, so the stored ones had to be converted.
- **Data**: the migration `CategoryUnits` in both providers (data only, the model snapshot unchanged): recipe item amounts ÷20, then a new
  `Version` (a constant) for the recipes that hold them, then the ingredients' unit, portion ÷20 and `Version`; deleted rows included,
  packs untouched. SQLite keeps decimals as text, so it divides `CAST(… AS REAL)` and stores the version in upper case, as EF writes a Guid.
  `Down` is a no-op (lossy, and the converted units are valid in the older code too).
- **Catalog and site**: `CatalogSeed.InAllowedUnit` converts an entry whose unit its category no longer allows to the first unit
  `Units.Convert` reaches (and throws if none does); `AromasoapReader` reads CO2 extracts in мл with 0,15 мл.
- **Docs**: `README.md` (soap required slots, fragrance units), `domain.md` and `server.md` (narrowing a category's units needs a data
  step; the seed converts frozen entries), `vocabulary.md` (the new concept and the soap category order), `v4-brewing-art.md` (`None`).

### Tests

Domain: the units of every category, the new category's place and flags, the validator (an extract or a candle dye in краплі refused,
a fragrance in мл valid in soap and perfume, the new category only in soap and without a colour), the cost unchanged when краплі become
мл or г; the slot orders and «Не обрано» without the extract. API: the migration from a database before it (extract and candle dye in
краплі converted with their recipe amounts, a deleted row, an extract already in мл, a pigment and a fragrance in краплі unchanged, a site
pack's source kept, new versions, a stale copy gets a conflict and the new version saves), the CO2 extracts seeded in мл, the reader in мл,
MCP `list_categories`. UI: «Додаткові матеріали» on the recipe screen (шт, saved) and on the brewing checklist (per piece, nothing drawn),
the fragrance form offering краплі and мл, and the updated slot and chip counts.

### Not verified here

The SQL Server migration was not run against SQL Server (no server here); its SQL is the SQLite one without the `REAL` cast. The deploy
step (reloading devices) is for the owner.
