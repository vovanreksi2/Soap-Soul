# CLAUDE.md

Guidance for Claude Code in this repository. UI text and domain terms are Ukrainian; code, comments and all documentation (README, docs) are English only.

## UI wording

Every change that adds or edits text a person sees (UI, toasts, errors, MCP or voice output, design prototypes) uses the
words in `docs/design/vocabulary.md`: one word per concept, the per-line words from `Categories.Lines`, the action verbs,
the rules of thumb, the toast pattern «Що сталося: що», units and number formats. Read it before writing a string. A new
concept gets a row there in the same change; a word that is replaced goes to its «Retired words», which `VocabularyTests`
checks against `src/` (a retired word fails the tests). Plans and reviews check wording against it too.

## Commands

```bash
dotnet build                                   # whole solution (warnings are errors)
dotnet test                                    # Domain + API + UI tests
pwsh tests/SoapAndSoul.UI.Tests/bin/Debug/net10.0/playwright.ps1 install chromium   # once, after a build
dotnet run --project src/SoapAndSoul.Api       # app at http://localhost:5068 (API + Blazor client)
dotnet publish src/SoapAndSoul.Api -c Release -o out

dotnet tool restore
dotnet ef migrations add <Name> --project src/SoapAndSoul.Data             # SQLite (development)
dotnet ef migrations add <Name> --project src/SoapAndSoul.Data.SqlServer   # Azure SQL (production)
```

Model changes need a migration in both projects; `MigrationTests` fails otherwise.

Tests: `ApiFactory` hosts the app on a named in-memory SQLite database (`InMemoryDatabase`, real migrations);
tests share a database per class, so use `TestCatalog.Unique` names. Tests never reach the network: `ApiFactory` replaces the supplier reader's handler with `FakeSite`; the UI tests of a full price refresh (`PriceRefreshTests`, `RefreshUiTest`) run in their own collection and app, because a refresh adds products and marks packs all over the line. Test methods are named `When_<condition>_Then_<outcome>`. `SoapAndSoul.UI.Tests` reuses that factory
on a Kestrel port and drives Chromium via Playwright (`HEADED=1` to watch); it links the shared files from the API tests.

Development seeds sample data into `src/SoapAndSoul.Api/App_Data/soapandsoul.db` (delete it to reset).
All environments seed the supplier catalog (`Data/Catalog/CatalogSeed.cs` + embedded `aromasoap.json`, frozen: it only seeds fresh databases, `Database:SeedCatalog`;
ids derive from the product URL, so only never-seen entries are inserted; new entries get their `color`, existing rows get it once,
by the `IngredientColor` migration itself (the frozen list in `Data/Migrations/IngredientColorBackfill.cs`, both providers; never edit it), after which null means «Без кольору»;
the colour rules are `Api/Sites/NameColors.cs`, which also colours products a refresh adds). Catalog entries are a reference
(`InStock = false`, one chosen pack each with its source: site, product URL, `RefreshedAt` = the scrape date; the `IngredientPacks` migration attached sources to existing rows from the frozen `Data/Migrations/IngredientPackSourceBackfill.cs`, never edit it); the picker lists the groups «В наявності», «Треба замовити» and «Можна замовити» (stock is set by the row's pill, in the ingredient form and in «Комора»), user-created ingredients start in stock. «Комора» and «Довідник» are one list; the difference is the stock state («Треба замовити», «В наявності», «Можна замовити»). Later prices and products come from the sites (`Api/Sites/`, below); the Python scraper is gone.
Migrations are applied at API startup.

## Architecture

- `SoapAndSoul.Domain` — shared by client and server; must stay free of EF/ASP.NET/Blazor references.
  - `Catalog/Categories.cs`: one `LineDefinition` per line in `Categories.Lines` (slug, label, icon, base, capacity unit,
    per-line words such as «Зварити»/«Змішати»/«Виготовити» and the make icon (`LineWords.MakeIcon`), the line's hue (`Hue`), what the recipe weight is called (`Measure`: «Вага»/«Об’єм», as in «Вага 1 шт»), categories) — never branch on a line ("soap, otherwise perfume");
    categories carry flags `Single`, `HasCapacity`, `Amortized`, `Required`. `Categories.SlotOrder` is the recipe screen's slot order (rows and landscape tiles):
    required categories in line order, then optional ones that hold something in the order their first item was added, then the empty optional ones. Lines, in display order: candles («Свічки»,
    slug `candle`; container → wick → wax → dye → candle fragrance → decor → packaging), soap, perfume. The `CosmeticLine` enum keeps
    its own order (Soap, Perfume, Candle), which is not the display order: always list lines from `Categories.Lines`. A new user
    still lands on soap (`ListState`'s default `LastLine`, not `Lines[0]`). Enums are stored as strings, so a new line or category needs no migration (re-keying existing rows, as `CandleFragrance` was, does: a data migration in both providers).
    **An ingredient belongs to its category, not to a line** (`IngredientDto` and the table have no `Line`): each line lists its categories, and `Categories.LinesOf(key)` (display order) says which lines use a key; `Categories.Definition(key)` is the line-free lookup
    (null for an undefined key). `Fragrance` is used by soap and perfume, `Packaging` by candles and soap, every other key by one line (the candle's «Запашка» is its own key, `CandleFragrance`, in grams). A key shared by lines
    has the same label, icon, units and flags in each (a domain test keeps that); only the hint and the rules of the line (`Required`, `ExclusiveWith`, slot order) differ. `IngredientValidator` knows only the category (`Невідома категорія.`);
    `RecipeValidator` and `RecipeDraftApplier` accept an item when `Categories.Find(recipe.Line, category)` exists. Narrowing a category's lines later leaves items that no slot shows and the validator rejects: it needs a data step.
  - `Shopping/ShoppingList.cs`: `OutOfStock`, the recipe's «Немає: …» derived from `InStock`.
  - `Shopping/Stock.cs`: `StockState` (`ToOrder`, `InStock`, `Orderable`: the order of «Комора»'s groups, sent as `stock=toorder|instock|orderable`), `Stock.Title`/`Stock.After` (the group names; the state a pill leads to), `Stock.Of(dto)` (in stock wins over `ToOrder`; neither is «Можна замовити»), `With` and `Toggled` (the recipe screen's and brewing's stock button: leaving «В наявності» always means «Треба замовити»; `After` is a row pill's target, which from «Можна замовити» is «Треба замовити» too). The model keeps `InStock` and adds `ToOrder` (stored as `ToOrder && !InStock` by `Mapping.Apply`); no membership rule, a recipe's use does not matter. `PagedIds` is the paging of a list that keeps its order while the server's moves (`Track` follows a row that moves between lists, see `PantryPage`).
  - `Selection/`: rule chain run when an ingredient is added (`SingleInCategoryRule` → `ExclusiveAromaRule` →
    `CapacityRule` → `BaseFollowsCapacityRule` → `DefaultAmountRule`). Add behavior as a new `ISelectionRule`.
  - `Catalog/Palette.cs`: ingredient colours for the brewing picture. Only categories whose art role is Fill, Tint, Inclusion or
    Decor have one (`UsesColor`; the validator rejects others). `IsValid` is the only check (a leading `#` and six ASCII hex digits;
    no regex): a colour reaches a `style` attribute or the picture only after it, never via `MarkupString`.
  - `Costing/CostCalculator.cs`: the unit price comes from the ingredient's chosen pack (`IngredientDto.ChosenPack()`); drops = ml × 20; molds amortized over `UsesPerItem`; labour per piece = hourly rate × `TimeMinutes` (the time of one batch) / `NextBatchSize()`, so a batch's labour scales with the count (an estimate from the last batch; the measured time corrects it). The rate is the single `Settings` row (`/api/settings`, the «Налаштування» sheet).
  - `Selection/RecipeMerge.cs`: three-way merge of a recipe after a `409` (base = the last saved copy: local edits win, server-only changes are taken, items merge per ingredient; names are compared trimmed, as the server trims them; null when both sides changed the same thing differently, then the server copy wins with a toast).
  - `Selection/RecipeUndo.cs`: `Revert(before, after, current, lookup)` takes back one action on a recipe (an item removed or replaced, a voice draft, a photo; name, description, time, weight, items)
    without undoing later edits: each part (items, amounts, weight, photo) is restored only while the current recipe still holds what the action left; an invalid result is not applied.
  - `Catalog/Amounts.cs`: the amount step rule of the ± buttons (drops/pieces 1, otherwise by value range), presets for the amount panel.
  - `Brewing/BrewPlan.cs`: what a batch involves; `Amortized` categories (the soap mold) are not on the checklist (the candle
    container is not amortized: one is used up per candle, so it is ticked).
  - `Brewing/BrewArt.cs`: the brewing picture as data (layers, caption, count) from the plan, the ticks, the last tick and the
    all-ticked state (the finished picture). Layers come from each category's `ArtRole` and `Caption`; the line's `ArtShape` (`Mold`, `Bottle`, `Jar`) decides how they
    are drawn and what finishing looks like (no separate finish setting). Never branch on the line; order of ticks does not matter.
  - `Validation/`: used by the API before saving and by the client before auto-save.
  - `Drafts/RecipeDraftApplier.cs`: merges a voice draft into a recipe through the selection rules (ml ↔ drops via `Units.Convert`).
  - `Contracts/Dtos.cs`: wire format. Enums serialize as strings.
- `SoapAndSoul.Data` — EF Core (ingredients have no `Line`: `GET /api/ingredients?line=` lists the ingredients of the line's categories); provider chosen by `Database:Provider` (`Sqlite` in development and tests,
  `SqlServer` in production, migrations in `SoapAndSoul.Data.SqlServer`). Guid ids (client-generated, v7), `Version` concurrency token,
  soft delete via query filters. `Mapping.cs` maps entity ↔ DTO; recipes replace their item set from the DTO, ingredients their packs (`IngredientPack`, auto-included, no soft delete, ids never generated; the ingredient's `Version` covers them; a stored site pack keeps its source while its quantity and price are unchanged, an edited one becomes the owner's own, an own or new pack takes a valid incoming source).
  `RecipeBatch` rows record batches made; `RecipeDto.IsDraft`/`LastBatch`/`CreatedAt` are derived or server-owned
  (`Apply` never writes them), so load `Items` and `Batches` wherever a `RecipeDto` is built (`RecipeService.Documents()`).
- `SoapAndSoul.Api` — minimal APIs in `Features/`, thin over `Services/` (`IngredientService`, `RecipeService`
  return `SaveOutcome<T>`), which the MCP tools share. Upserts are `PUT /api/{ingredients|recipes}/{id}`;
  a stale `Version` returns `409` with the current copy. Deleting an ingredient is a soft delete that hides it (and its items) from recipes; `POST /api/ingredients/{id}/restore` brings it back with its places.
  Batches: `PUT|DELETE /api/recipes/{id}/batches/{batchId}` (idempotent; a batch with only a count never touches the recipe's `Version`, one with minutes/weight writes `TimeMinutes`/`Weight` and bumps it, and undo restores them);
  `POST /api/recipes/{id}/restore` undoes a delete.
  - `Sites/` («Ціни з сайтів», rules in `docs/design/packs.md` «Refresh»): `ISiteReader` is one supplier site (`Site`, `ReadAsync` → `SiteProduct`s in the app's terms), `AromasoapReader` the only class that knows a site's markup (port of the old scraper; `AddSiteReader<T>(baseUrl)` gives it its own `HttpClient`: fixed address, no redirects, 30 s, 32 MB cap, automatic decompression, `Mozilla/5.0` User-Agent; adding a site is one class and one call). `PriceRefreshState` (singleton, in memory, one instance): a site read (made inside the apply lock) is reused for `Sites:PauseMinutes` (5) even when it failed, has its own 60 s budget, one refresh applies at a time, product pages that gave no weight are remembered (not fetched again), the last 20 refreshes for 15 min (repeat by id, undo). `Services/PriceRefreshService`: matches packs by `(SourceUrl, Quantity)` (a catalog entry without site packs by its id `CatalogSeed.IdFor(url)`), stamps `RefreshedAt` with the read's time, sets/clears `Gone`, adds new sizes as tiles and (full refresh only) new products to «Довідник», the guard (a broken page never marks everything gone), one `SaveChanges` per site; `Version` changes only when more than a date did. Endpoints: `GET /api/sites`, `PUT|DELETE /api/price-refreshes/{id}` (idempotent; undo skips ingredients saved since, removes new entries not used in a recipe, answers 409 when nothing was restored). Only product pages that pass `PackSource.IsUrl` for the reader's site are ever fetched. No MCP tool. Tests use `FakeSite` (fixtures in `tests/SoapAndSoul.Api.Tests/Fixtures/aromasoap`); `ApiFactory` always replaces the reader's handler, so nothing reaches the network.
  - `GET /api/ingredients` (`IngredientService.QueryAsync`, one `IngredientQuery`), every parameter optional but one of `line` or `take` (neither is a 400, so no request reads the whole table by accident; an undefined `line` is a 400): `line` (its categories; omitted = every line), `category` (repeatable key, narrows, intersected with `line`; an unknown key is a 400), `stock` (`toorder`, `instock` or `orderable`, names only; anything else is a 400 «Невідома наявність: …»), `q` (name, typo-tolerant like `FuzzyMatcher`, case-insensitive including Cyrillic, trimmed, at most 100 characters), `skip` (≥ 0) and `take` (1–200; omitted = the whole list of the line, as before). A page (`take`) is ordered by name (`UkrainianComparer`, then id); the plain list of a line keeps category order, then name (`ListAsync`, which the drafts and MCP use, is that query). No recipes are read. Filtering and sorting run in memory on a light projection; only the page is loaded in full. `StockState` and the limits (`IngredientListing.MaxSearch`/`MaxTake`) are in `Domain/Shopping`, which the client uses too (sent as lowercase names). The body is `IngredientDto[]`, the number of matches before `skip`/`take` is the `X-Total-Count` header (same origin, so no CORS). An out-of-range value is a 400.
  - `Mcp/`: MCP server at `/mcp` (Streamable HTTP, stateless; `Mcp:ApiKey` bearer, or `Mcp:AllowAnonymous` in
    development; neither → off). Tools edit whole
    documents through the services and `SelectionEngine`; errors are `McpException`s with readable messages; `update_ingredient`'s `color`: omitted keeps, `"none"` clears.
    Line-dependent words in tool descriptions come from `Categories.Lines` through `[LinesDescription("…{lines}…")]`, never hard-coded.
  - `Llm/`: `ILlmClient` (JSON-schema structured output), provider by `Llm:Provider` (`None`, `Anthropic` via the
    official SDK, `claude-opus-5-5`, `fallbacks: "default"`). Add providers there, not in features.
  - `Drafts/RecipeDraftBuilder.cs` + `POST /api/recipe-drafts`: dictated text + catalog → `RecipeDraftDto`;
    ids not in the line's catalog are dropped. `GET /api/features` tells the client whether voice is available.
  Photos go through `IImageStorage` (`Images:Provider`: `Local` → `App_Data/images`, `AzureBlob` → private
  container via managed identity); both are streamed by the app at `/images/{name}`.
  Client files are served by `MapStaticAssets()`; do not re-add `UseBlazorFrameworkFiles()` (it breaks `_framework` routing).
- `SoapAndSoul.Client` — Blazor WASM PWA.
  - `Services/`: `IRecipeStore`/`IIngredientStore`/`IImageStore`/`IRecipeDraftService` (HTTP implementation now; keep UI on these
    interfaces so an offline store can be added), `ToastService` (optional action such as «Повернути»), `RecipeActions`
    (new recipe, «Дублювати» (a draft copy named «… — копія», toast «Створено копію»), delete with undo, discarding an untouched new recipe; app-lifetime, so undo survives navigation),
    `Brewing` (opens the brewing page, keeps a session per recipe (localStorage, this device), records the batch, `UndoAsync` returns the restored session), `PhotoUploader` (resizes in browser),
    `ISpeechRecognizer` (Web Speech API in `js/app.js`, on-device when the browser allows).
    `AppUpdates`: the service worker (`service-worker.published.js`, registered in `js/app.js`) caches a new version and
    takes over; the app also asks it to look when it returns to the screen and hourly, since an installed PWA rarely
    reloads. Then a sticky «Доступна нова версія» toast offers «Оновити», which reloads only after
    `BeforeReload` handlers (the recipe screen's save) succeed; `Hold()` hides it while brewing. Never reload by itself.
    The manifest sets no `orientation`, so the installed app turns with the tablet.
  - `Components/PhotoPicker`: every photo input. The ingredient form uses `Inline` mode: «Камера»/«Галерея» labels on the photo
    over keyboard-focusable, visually hidden inputs. Other photo inputs ask camera (`capture="environment"`) or gallery on touch
    screens, because Android Chrome opens only the photo picker for a plain file input; that sheet renders in `MainLayout`'s `overlay` section.
  - `IngredientSheet`: «Фасовка» is a 3-column grid of tiles (`aria-pressed`; the chosen one also `aria-expanded`/`aria-controls`): the form opens with the chosen pack's editor open (no chosen pack: the first), tapping another tile chooses it and keeps the editor open, tapping the chosen one closes or opens the editor («Кількість за Ціна», «Прибрати фасовку» hidden for the last pack; removing closes it), the dashed tile («+» with the caption «Додати») adds a chosen pack; one grey line for the chosen site pack (the link only after `PackSource.IsValid`; it disappears when the quantity or price is edited) with «Оновити» at its right end (44 px, `aria-label` «Оновити ціни з сайту», only while no pack was edited; it refreshes this ingredient via `PriceRefresh`, and the open form takes the refreshed packs and `Version` from `CatalogState` through its `_base` copy, so «Зберегти» does not conflict and «Повернути» works with the form open). `docs/design/packs.md`. Escape, a swipe down or the scrim with unsaved changes (a snapshot of the form as opened, packs in any order) asks «Зберегти зміни?» («Не зберігати» / «Зберегти»); «Скасувати» closes at once.
  - `IngredientSheet` shows the «Колір на картинці» swatches for colour categories; `BrewPicture` sets `--art-fill`, `--art-tint-1/2`, `--art-speck`
    `--art-tint` (first dye with a colour, for the jar) and the petal/bud tokens on its root only for colours that pass `Palette.IsValid`.
  - `Components/Thumb`: photo or category icon (zoom/empty taps optional). Photo URLs go only into `<img src>`, never an inline `background-image`.
  - `State/`: `CatalogState` (cached data per line, but one object per ingredient id: a save, delete, restore or reload of a shared ingredient reaches every loaded line that lists it, and a new one is added to every loaded line that uses its category; `SetStockAsync(dto, StockState)` retries once on 409; `ToOrderCount()` is the number of «Треба замовити» among the loaded lines, which the recipe list loads in full for the badge), `ListState` (search and sort only, there is no ingredient filter; the last line and the sort per line are kept in localStorage, the search is not; an old stored pantry sort is read and ignored), `DeviceStorage` (localStorage, synchronous, never throws; keys `soapandsoul:brew:v1`, `soapandsoul:list:v1`, read before the first render), `RecipeEditor`
    (working copy + debounced auto-save + conflict handling; after a save it keeps its own fields and takes only the server-owned ones, because the server trims the name and writing that back into the field being typed in drops a space; an empty number field changes nothing). Undo toasts for edits made on the recipe screen (`×`, replacing a single item, the automatic notices, a voice draft, a replaced photo) are built from `RecipeUndo` and dismissed when the screen is left. The ingredient form asks only one question: closing it with unsaved changes (Escape, a swipe down, a tap on the scrim) asks «Зберегти зміни?» («Не зберігати» / «Зберегти»; «Скасувати» closes at once). Deleting needs no confirmation: it is a soft delete with a «Повернути» toast (`CatalogState.RestoreIngredientAsync`), and saving an existing ingredient offers «Повернути» with the previous values. `SettingsSheet` («Налаштування», the hourly rate and the section «Ціни з сайтів»: a row per site and «Оновити ціни», not tied to «Зберегти») opens from the gear in the list's bottom bar (`.list-foot`, beside «Комора»). `Services/PriceRefresh` (app-lifetime, like `RecipeActions`) starts a refresh, reloads the loaded lines (`CatalogState.ReloadLoadedAsync`) and shows one toast: «Оновлено ціни: N» with «Повернути», «Ціни без змін» or «Не вдалося оновити: сайт».
  - `Services/IngredientActions` (app-lifetime, like `RecipeActions`): «Збережено: …» with «Повернути» (the previous values), delete with «Повернути» (`CatalogState.RestoreIngredientAsync`), and the stock mark `SetStockAsync(dto, state)`: «Закінчилось: …», «Куплено: …», «Треба замовити: …» and «Прибрано: …», each with «Повернути» (the exact previous state); the recipe screen and «Комора» both use it.
  - `Pages/PantryPage` («Комора», docs/design/ingredients-screen.md «F» and «G»): `/pantry` is «Усі» lines, `/pantry/{slug}` one line (an unknown slug is not found; no line's slug may be `pantry`), so a reload or Back keeps the place. «‹ Рецепти» goes to the chosen line's list, or to `ListState.LastLine` under «Усі»; Escape clears the search, then goes back. The list is three groups with headers and counts («Треба замовити · 3», «В наявності · 28», «Можна замовити · 2 370»; a group with no row on screen is not drawn), each sorted by name; there is no sort button. It never loads whole lines: it asks `IIngredientStore.QueryIngredientsAsync` (`GET /api/ingredients` with `stock=` per group, in parallel, the chosen `line` and `category` keys, `q`; pages of 200 for the first two groups and 60 with «Показати ще» for «Можна замовити»), hands every page to `CatalogState.Absorb` (one object per id; a copy written locally after the request started is kept, `CatalogState.Stamp`) and keeps only the ids per group (`PagedIds`), so a mark, a save, a delete or a restore changes the row in place and a row never moves until the line, the chosen categories or the search change (the search waits 250 ms, a newer request cancels the older one). After every change and every page `Reconcile` tells each group whether each shown ingredient belongs to it now (`PagedIds.Track`; a page never draws a row another group shows): the group it leaves counts it out, the group it joins counts it in (the row stays in the group it was shown in, with the mark of its new state), so the headers follow. «Показати ще» asks from how far the pages reached less the rows that left or moved in that group, takes that many more plus the arrivals, adds only ids not shown yet, and a window of only shown ids asks the next one (`PagedIds.Next`/`Append`). A refresh also asks for rows that moved to another group, by name in their current group. The list is drawn by the components shared with the picker (`Components/IngredientGroup`, `IngredientRow`, `StockPills`; they differ only in content; the search field is the shared `SearchField`, also on the recipe list). The stock control is a labelled pill, not an icon (no `aria-pressed`, 48 px high, `aria-disabled` while it saves with the busy guard in `StockPills`; the warn colour is on «Куплено», the «Треба замовити» state's pill): «Закінчилось» (in stock, to «Треба замовити»), «Куплено» (to «В наявності»), «Треба замовити» (from «Можна замовити»); a «Треба замовити» row also has a «Прибрати» pill (to «Можна замовити»). A new ingredient goes on top of the group of its state. A failed request keeps the rows and shows a toast, or the retry screen when nothing is shown. A price refresh reaches the page through `CatalogState.Reloading` (no line may be loaded): it fetches the shown rows again (moved ones too) and takes their copies, so an open form follows. «Знайдено X з N»: X is the sum of the group totals, N the total of the same line and chosen chips without a search (one `take=1` request). Chips are per category name (several keys with one name are one chip); «+ Новий» opens the form for the one key the chips leave, else `CategoryChooser`. Under «Усі» an item of a one-line category gets that line's `line-tone`, a shared category stays lavender. `LineSwitch ShowAll` adds «Усі» (no line hue). `IngredientSheet`'s `Line` is nullable (colour only); its «Наявність» offers «Треба замовити | В наявності | Можна замовити». The list is `.pf-list`: rows below 720 px, tiles from 720 px, the same markup (`pf-*` in `app.css`).
  - `Pages/`: `/{line}` list, `/{line}/recipes/{id}` recipe screen with slots, a «⋯» menu and bottom sheets (the page
    instance is reused when the id changes, e.g. after «Дублювати»: `LeaveAsync` flushes the old editor and
    discards an untouched new recipe via `RecipeActions`)
    (`VoiceSheet`: dictate → review → apply); a field edited in place gets the caret at its end through `soapAndSoul.focus`, only the fresh name of a new recipe or copy is selected; `/{line}/recipes/{id}/brew` brewing (`BrewPage`, checklist from
    `Domain/Brewing/BrewPlan`; amounts via `Formatting.BatchAmount`; wake lock via `soapAndSoul.keepAwake`).
    `Components/BrewPicture` draws the picture: one inline SVG per `ArtShape`, switched by `data-on`/`data-finished` in CSS
    (`app.css`, «Brewing picture», which has its own named colour tokens scoped to `.brew-art`; add a shape there and in the component, not a line). The picture shows the finished piece as soon as everything is ticked (unticking returns it). «Партію …» records the
    batch (with the measured minutes whenever the timer ran, minimum 1, and the weight when everything is ticked; a typed «Час» wins), closes the screen and shows the toast «Партію записано» with «Повернути»
    (`Brewing.UndoAsync`: removes the batch, restores the recipe's time and weight, brings the ticked session back); there is no finished screen. The timer
    (starts at the first tick, paused while the screen is closed or the app hidden) and the session live in localStorage on this device.
    «Зварити» on the recipe screen flushes the editor first: brewing reads the saved recipe from `CatalogState`.
  - Styles: `wwwroot/css/nocturne.css` (design-system tokens, don't edit casually) + `wwwroot/css/app.css`.
    Use Nocturne variables, Phosphor icons (`ph ph-*`), no hard-coded colors (`--color-warn` for problems such as
    «Немає: …», never the accent). The look is a lavender → rose gradient (last section of `app.css`): `--grad` for
    primary actions and progress, `--grad-soft` for selected states, `--surface-lift` + `--lift` for cards, `--glow` behind
    the app (the lavender is the default; a line screen or sheet re-points it to its hue, see «Line colours»); rose (`--color-rose`) is decoration only. Toasts that undo an edit made on the recipe screen are dismissed when the screen is left (an exception to «actions must not depend on the page»: their undo needs the editor); other undo toasts (recipe delete, batch, ingredient delete, the stock mark) outlive the page. Toasts sit at the bottom, clear of the header controls: above the list's bottom bar or the cost bar on phones, bottom-left from 720px (still above the list's bottom bar), above the footer on the brewing page.
    Responsive: phone layout below 720px; ≥ 720px (tablet portrait) full width, card grid, sheets as centered dialogs;
    ≥ 1024px (tablet landscape/desktop) the recipe screen splits into `.recipe-info` | `.recipe-parts` columns.
  - Escape goes only through `Services/EscapeStack`, the one judge of the top layer: `Sheet` and `PhotoViewer` push a layer
    on init (rendering its id as `data-layer`) and pop it on dispose, and the list, recipe and brewing pages push their root
    action (clear the search; end an edit or go back; leave keeping the session). A layer's close callback gets `leftField`
    (the press first blurred a field). One document listener (`soapAndSoul.onEscape`, started by `MainLayout` after
    `AppUpdates`, and a failure to start it never stops updates) closes the top layer per press. Never add an `@onkeydown`
    for Escape. The same listener presses a sheet's `data-main="true"` button on Enter (not in a textarea or a search field)
    only if `EscapeStack.IsTop` says the sheet is on top, and closes a sheet swiped down by its `.grabber` or title only if
    it is the top layer (Escape waits while that close is pending): give every sheet's main button `data-main`. Only the
    grabber and the head's title and hint are drag handles (`touch-action: none`, grab cursor); fields and buttons in a
    sheet head keep their own behaviour.
  - Line colours: `LineDefinition.Hue` (candles 70, soap 200, perfume 330; a domain test keeps them 60° apart).
    Each line-switch button is its own `.line-tone`, so its focus ring is in its own line's colour (on purpose). `CssGuardTests` keeps app.css free of raw colour literals, rule-level `oklch(` and `color-mix` of a line colour with an opaque neutral.
    `Lines.HueStyle(line)` writes `--line-hue` (invariant culture) on an element that also has the class `line-tone`
    (list, recipe and brewing screens; `Sheet`'s `Line` parameter for every sheet of a line; `PhotoPicker`'s `Line`).
    Inside `.line-tone` the accent ramp (`--color-accent*`, lavender's lightness at the line's hue, chroma capped for
    sRGB), the rose end of the gradient (`--color-rose*`, same hue) and every look token derived from them (`--tint`,
    `--grad`, `--grad-soft`, `--surface-lift`, `--edge`, `--lift`, `--glow`, `--rule-grad`, declared in the one
    `:root, .line-tone` block of `app.css`, because `var()` resolves where a property is declared) follow the line, plus
    `--line-c`, `--line-soft`, `--line-wash` for line marks (screen wash, cards, photo placeholders, the card's
    «Зварити», the chosen line button). The focus ring follows the line too (`--focus` = the line's accent-300, declared in the `:root, .line-tone` block; fields draw it as an outline, `.metric` through `:has(input:focus-visible)`). Lifted surfaces take `--surface-lift` from `--lift-from`/`--lift-to` (oklch at the line's hue; never `color-mix(in oklch, …)` a line colour with an opaque neutral: the hue is dragged to the neutral's); `--line-dim` and `--line-edge` are the thumb ground and the line edge. Never following the line:
    `--color-warn`, and the brewing picture's default colours (`--app-*` root pins; the picture's panel behind them is a surface and follows the line). Layers with no line (the pantry's «Усі», the category chooser,
    Settings, toasts, the photo viewer, boot, not found) stay lavender. Use `--line-c` for text; `--line-mid` and
    `--line-deep` are not exact in sRGB for every hue.
  - Recipe list: «Рецепти» and the labelled «+ Новий рецепт» button in the title row with the line switch («Лінія», 48 px);
    search with «Очистити пошук» and the count («5 рецептів», «Знайдено 2 з 5», `Formatting.Recipes`); one
    «Сортування: …» button whose width stays fixed (hidden labels of every order); `.list-foot` with «Комора» (a link to `/pantry`, its badge is `CatalogState.ToOrderCount()`) and the
    gear. A card is one stretched button to the recipe; its bottom row holds only «Зварити»; swipe gives «Дублювати»
    and «Видалити».
  - `Components/PickerSheet`: the look and the components of «Комора» (`IngredientGroup`, `IngredientRow`, `StockPills`, `pf-*` in `app.css`; docs/design/v4-picker.md). Groups «В наявності», «Треба замовити», «Можна замовити» (`GroupOrder`, the one array), search like «Комора»'s, «Можна замовити» 60 + «Показати ще» and a selected item beyond the page always shown; it works on the loaded category in `CatalogState`, not on the server paging. The row's stretched `role="checkbox"` button toggles (photo included); the only other buttons are the pencil «Редагувати» and the pill, which goes through `IngredientActions.SetStockAsync` (toast, «Повернути») and never changes the selection. A row keeps its group until the search changes (`_placed`; a new ingredient is placed once in `OnParametersSet`); an item selected at open stays shown when unticked (`_pinned`); Escape clears the search first (`Sheet.OnEscape`); `RecipePage` listens to `CatalogState.Changed`. Tag filters (docs/design/v4-picker.md, #42): `CategoryDefinition.TagFilters` (plain data, set only on the dyes: colour, and the mold: material and size; a base or wax is drawn with a colour but has no colour chips) says which `.pf-chips` rows sit under the search; the tags are derived by `Domain/Catalog/IngredientTags.cs` (colour from the stored `Color` after `Palette.IsValid`: palette name, «Свій колір», «Без кольору»; material from the name by `WordStems` regexes with a match timeout, silicone before plastic, no «пластин» rule; size from the capacity bands 50/100/150 («До 50 г» … «Від 150 г»), the bound belongs to the band above, no capacity no size; tags cached per ingredient object), no model field and no migration. A row lists only the tags the category has (hidden at one tag); any chip of a row matches, rows combine, the search combines, a chip change resets the 60 of the paging and does not move rows between groups (only a new search does), a picked ingredient stays listed under the chips. Rows have no visible label (`aria-label` «Відтінок», «Матеріал», «Розмір»; «Колір» is the picture colour). Never name a category or line in the page: a new filter is a `TagFilter` value and its rule.
  - `InvariantGlobalization` is on: format numbers with `Domain/Text/Formatting`, sort with `UkrainianComparer`.
  - Boolean ARIA states must be strings (`aria-pressed="@(on ? "true" : "false")"`): Blazor renders a `bool` attribute
    as present-and-empty or omits it.
  - `index.html` must reference `_framework/blazor.webassembly.js` without fingerprint placeholders.

Deployment: `infra/main.bicep` (App Service + Azure SQL + Blob Storage + Key Vault, one user-assigned managed identity)
is deployed by `.github/workflows/deploy.yml` before the app on every push to `main`. API keys live only in Key Vault
(`KeyVault:Uri` → loaded into configuration at startup by `KeyVault.cs`; secret `Llm--ApiKey` = `Llm:ApiKey`) and are
set by hand with `infra/set-secrets.sh`, never by the template or pipeline. Setup in `docs/deploy/azure.md`.
Design reference: `docs/design/soap-and-soul-v4.html` (target prototype) and `docs/design/soap-and-soul-v4-brewing.html` (the page «Soap and Soul v4 Brewing»,
exported the same way; notes and what is not ported in `docs/design/v4-brewing-art.md`) with the agreed changes in `docs/design/v4-ux-review.md`;
the app is moving from v2/v3 to it in stages (`docs/changes/v4-renewal.md`, plan in `docs/changes/v4-technical-plan.md`).
The prototype is an export of the page «Soap and Soul v4» of the Claude Design canvas: copy that page over it after changing it
there, byte for byte, and keep `support.js` and `_ds/` beside it (it loads React and Babel from unpkg). It shows the gradient look,
the landscape tiles and the phone/tablet scheme, but keeps some of v4's wording («Перевірений», «Бракує: …»): `docs/design/vocabulary.md` wins over it.
Built from them: the picker (the look of «Комора»; footer, 60 + «Показати ще», no `Virtualize`, «Новий інгредієнт» as the first entry) and the photo-first ingredient form
(`PhotoPicker Inline`) at every width (`docs/design/v4-picker.md`); from 1024 px the recipe screen shows photo tiles with the left
column fixed and only the ingredients scrolling, CSS only on the same markup (`docs/design/v4-recipe-landscape.md`).
