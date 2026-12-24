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
| — | «One of» groups: soap's fragrance or essential oil (#78) | Done |
| — | Candles without «Декор» and without a weight (#80) | Done |
| — | Azure SQL → SQLite (#107) | Done |
| — | Import of the old data from Azure SQL (#111) | The script is ready; the owner runs it |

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

### SQL Server

The SQL Server migration was run once against SQL Server 2022 (a container, a scratch database): extract and candle dye rows in краплі
became мл and г with their recipe amounts, the pigment stayed, and `Version` and `UpdatedAt` changed only on the converted rows. That
check is not kept in the suite (it needs a server). Both providers set `UpdatedAt`, as the client orders copies by it. The deploy step
(reloading devices) is for the owner.

## Candle amounts typed by hand: no portion field (20 Dec 2026, #34)

The owner's decisions: the amount of candle wax, dye, fragrance («Запашка») and decor is typed in each recipe, so their ingredient form has no portion field; wick, packaging and consumables keep it.

- **Data**: `CategoryDefinition.AmountByHand` on `Wax`, `Dye`, `CandleFragrance` and `Decor` (shared keys keep the same value in every line; none of them has a capacity). No migration; a stored `TypicalAmount` stays as it is and is simply unused.
- **Rules**: `ByHandAmountRule` (after `BaseFollowsCapacityRule`, before `DefaultAmountRule`): a new item starts at 0; wax still takes the container capacity. `IngredientValidator` accepts a portion of 0 for these categories, a negative one gives «Порція не може бути від’ємною.» (API and MCP too); other categories still need more than zero.
- **UI**: `IngredientSheet` hides the portion for them (the hidden value is not touched, so opening and closing never asks «Зберегти зміни?»); the picker meta is «5,80 грн / г» without «· порція …»; the amount panel does not offer the stored portion under «Швидко:».
- **MCP**: `list_categories` has `amountByHand`; the tool descriptions name those categories through the `{byhand}` token of `[LinesDescription]`.
- **Not done**: the percentage of the wax (Later); the draft notice of `RecipeDraftApplier` is unchanged.

## «One of» groups: fragrance or essential oil (20 Dec 2026, #78)

The owner's decisions: a soap needs a fragrance or an essential oil (one of the two); while neither is chosen both show
as empty slots, like the required ones, and «Не обрано: …» says «запашка або ефірна олія»; once one is chosen the other
moves to «Додати за бажанням». The candle container or mold group comes with the mold (#79).

- **Data**: `LineDefinition.OneOf` (soap: `[Fragrance, EssentialOil]`). The members stay `Required: false`; perfume's
  `Fragrance` is still simply required (a group belongs to a line, not to the shared key). No migration.
- **Rules**: `Categories.Requirements` (each required category and each group, in line order), `MissingRequired` (one
  entry per missing category or group, now `Requirement`s), `GroupOf`, and `SlotOrder` (now `CategorySlot`s with
  `Needed`). A chosen member keeps its place among the required slots rather than moving after them, so the slot does not
  jump when it is filled (and a container stays first when #79 groups it with the mold). `Formatting.NotChosen` and
  `RequirementLabel` write the «або» text. `RecipeValidator` and `ExclusiveWith` are unchanged: the group does not block
  saving, and the brewing block (#44) is to read `MissingRequired`.
- **UI**: `RecipePage` shows a slot when it is `Needed` or filled, and offers the other empty ones under «Додати за
  бажанням».
- **MCP**: `get_recipe`'s `missingRequired` comes from `Categories.MissingRequired` (it had its own copy of the rule) and
  names a group «Запашка або ефірна олія»; `list_categories` has `oneOf` (the group's keys, empty for none).
- **Note**: a soap recipe with no aroma now shows the warning (for example the seeded «Ромашка для малюків», made «Без запашки»); it is only a
  warning, nothing blocks it until #44.

## Candle mold «Форма» (20 Dec 2026, #79)

The owner's decisions: a candle is poured into a container or a mold (one of the two, the «one of» group of #78); the
mold uses the line's capacity unit (г) for now, with the form label «Вага свічки (г)» like the container («Місткість (г)» since #80), until #33 moves
both to мл; picking one replaces the other, with «Замінено: A → B» and «Повернути».

- **Data**: `CategoryKey.CandleMold` (a new enum value, no migration), label «Форма», `ph-shapes`, `[Piece]`, `Single`,
  `HasCapacity`, `Amortized` (100 uses), `ArtRole.Vessel`, caption «Форма на місці». The candle line gets
  `OneOf = [[Container, CandleMold]]`; `Container` is no longer `Required`. Exclusivity is now data:
  `CategoryDefinition.ExclusiveWith` on both sides (soap aromas unchanged); `Categories.ExclusiveWith` keeps its signature.
  Stale PWAs fail on the new `CandleMold` value: devices are reloaded after the deploy (as #35).
- **Rules**: `ExclusiveAromaRule` is now `ExclusiveRule`; it gives a notice only when the removed category is not `Single`
  (soap's «Запашки прибрано» / «Ефірні олії прибрано»; another category would name its items, «Прибрано: …»);
  `RecipeValidator` says ««Ємність» і «Форма» не поєднуються.» for the candle pair (soap text unchanged); the client's
  `ReplacedSingle` also reports the excluded single item, so the toast is «Замінено: Склянка → Форма».
- **UI**: the mold is on the reusable list (not the checklist) and the picture draws the line's jar; a mold silhouette is a
  separate design task. Same-name categories («Форма» in soap and candles) are told apart by the pantry chips as before.
- **MCP**: `list_categories` lists `CandleMold`; the `{vessels}`/`{capacities}`/`{reused}` descriptions name it, and a new
  `{exclusive}` token lists the `ExclusiveWith` pairs by line for `add_recipe_ingredient`.

## Candles without «Декор» and without a weight (20 Dec 2026, #80)

The owner's decisions (`ingredients-rework.md`, decisions 18 and 23, and D1 for this change): the candle «Декор» goes, and its
existing rows become «Витратні матеріали»; a candle has no weight («Вага 1 шт» is hidden for the whole line, its value null);
several waxes are not built (`Wax` stays `Single`). The GitHub issue's body predates decisions 18 and 23: they win over it.

- **Domain**: the candle line no longer lists `Decor`; `CategoryKey.Decor` stays, `[Obsolete]`, so a stored or sent value still
  reads (no line defines it, so `IngredientValidator` refuses it, «Невідома категорія.»). `ArtRole.Decor` is gone (`Palette.UsesColor`
  is Fill, Tint, Inclusion). `LineDefinition.Measure` is null for candles (`HasWeight`), and `WeightOf` is how every write of a
  recipe weight keeps it: null for a candle, the value (or 0) otherwise. Neither the container nor the candle mold (#79) sets a weight
  (`CapacityRule`), only the wax; their hints name only the wax («Віск підлаштується під її/його об’єм.»). `RecipeDto.Weight` is `decimal?`.
- **Data**: two migrations per provider: `RecipeWeightNullable` (the column; on SQLite it rebuilds the `Recipes` table at the
  end of the migration, after any SQL written in it, so the data step is the next migration) and `CandleWeightAndDecor` (hand-written
  SQL with constants): the recipes that hold a Decor row get a new `Version` and `UpdatedAt`, every candle recipe (deleted ones
  too) drops its weight with a new version, and the Decor rows (deleted ones too) become `Tools` in pieces: the colour is
  cleared (consumables are not drawn), a portion of 0 becomes 1 (consumables are not typed by hand), and the numbers stay as
  they are — a recipe amount of 1,5 г of dried flowers is now 1,5 шт, a pack of 50 г for 180 грн is 50 шт for 180 грн, and the
  amount is per batch now (`PerBatch`), so its cost per piece drops by the batch size. The amounts are deliberately not
  scaled by the batch size (owner, on PR #106): Оленка re-checks the candle recipes that held decor.
  «Витратні матеріали» is shared by every line, so the moved decor (the seed «Сухоцвіти лаванди», glitter) also shows in the
  soap and perfume pantries and pickers.
  A device holding an older copy gets a `409` with the new one. The seed «Сухоцвіти лаванди» is a consumable and the sample
  candles keep no weight.
- **Server**: `Mapping.Apply` stores the line's `WeightOf`; a batch of a line without a weight ignores `PieceWeight` (nothing
  written, nothing to undo); restoring an ingredient whose category no line defines answers 404. The voice prompt says a candle
  has no weight and the draft drops one. MCP: `weight` and `weightUnit` are null for candles; `create_recipe` and `update_recipe`
  ignore a candle weight (the `{weightless}` token of `[LinesDescription]` names those lines); `{byhand}` and the candle categories lose Decor, and the tools' category enums skip `[Obsolete]` keys (`McpSetup.WithoutObsoleteKeys`).
- **Client**: the recipe screen shows no weight tile for a line without a weight (only «Час партії»), and the brewing finish
  no «Вага 1 шт» field and no «Разом»; a candle batch records no weight. A new recipe starts with its line's weight. The jar
  loses the dried flowers and glitter (`.art-decor`, the `--art-petal-1/2`, `--art-bud`, `--art-leaf`, `--art-glint` tokens and
  the `--app-accent-500/600` pins only they used).
- **Devices are reloaded after the deploy** (as D2 of #32): an app that was not reloaded breaks on a recipe whose weight is null
  and still offers «Декор» (its save is refused).
- **SQL Server**: the migrations were not run against a server here (none available); the SQL is the SQLite one without the casts.
- **Merged with #78 and #79**: the candle mold, like the container, sets only the wax; its weight is null like the whole line's.
- **Capacity label** (owner, on PR #106): the candle container's and mold's capacity field is «Місткість (г)», no longer
  «Вага свічки (г)» (`LineDefinition.CapacityLabel`; «Вага свічки» is a retired word). The unit stays г until #33 moves it to мл.

## Azure SQL → SQLite (22 Dec 2026, #107)

The free Azure SQL allowance ran out and the database is paused until 1 January, so production was down. The owner's decisions:

- Production moves to one SQLite file, `/home/data/soap.db`, on one App Service instance, without WAL. The old database is not
  deleted, and its data is not moved without the owner's word (how: `docs/deploy/azure.md`, «Bringing the data over»).
- SQLite on `/home` (a network share) is a known risk: the file uses `journal_mode=DELETE` and `Vfs=unix-dotfile`, and a start removes
  a stale lock. The first deployment is the first real test.
- The existing SQLite migrations stay as they are; only the SQL Server project and its migrations are removed (last commit with them: `f144ffe`).
- A deployment stops the app before the package is replaced and starts it after.
- The daily backup is a separate pull request, before the import (proposal: `docs/deploy/azure.md`, «Backups»). The owner later
  waived the order: the import (#111) does not wait for it.

Found on the way: without WAL, a save of a single row failed at once with «database is locked» when it met a read, so every save
now runs in an explicit transaction, whose commit waits (`docs/architecture/server.md`, «Data»).

## Import of the old data from Azure SQL (24 Dec 2026, #111)

The owner's decisions:

- The source is `soapandsoul-db` (active again), not the older Basic `soapandsoul`, which holds nothing after 6 October.
- What was entered into SQLite is never overwritten, only added to; the catalog, already seeded, is not doubled.
- The owner runs the script on their own computer, dry run first, and stays the SQL server's administrator afterwards.
- The import does not wait for the daily backup: the script makes its own copies. Nothing is deleted in Azure.

What was built: `tools/SoapAndSoul.Import` (a console project next to the app, not published with it) and
`tools/import-azure-sql.sh` around it. How to run it: `docs/deploy/azure.md`, «Bringing the data over».

- **Copy**: a SQLite file is migrated as far as the old database was (the migrations have the same names), the rows go in as
  they are, and the remaining migrations run over them, so their data steps happen as they would have in production.
- **Merge**: into a new file, so a dry run is the same work without the upload. Rows are compared by content, not by `UpdatedAt`:
  migrations and price refreshes change that date too. The same `CreatedAt` in both means a row was imported earlier and is left
  alone. A catalog entry counts as untouched when it is not in stock, not to order, not deleted, equals the seed and has only
  site packs with its own one chosen; it still stays when a recipe entered since uses it and the old one was deleted or in
  another unit. The result is compared with both inputs row by row before the file appears.
- **Not verified here**: Azure SQL, the Azure CLI commands and the deployment site's file access were not reachable; they were
  replaced by stand-ins in a rehearsal of the script, its failures included.
