# Soap & Soul

A PWA for soap, perfume and candle recipes with cost calculation. It runs in the browser and can be installed as an app
on Android (as well as iPhone and Windows).

## Getting started

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/SoapAndSoul.Api
```

Open http://localhost:5068. In development the SQLite database (`src/SoapAndSoul.Api/App_Data/soapandsoul.db`)
is created automatically and seeded with sample data. Delete the file to start from scratch.

Every environment (production included) seeds the supplier catalog from aromasoap.com.ua — molds, soap bases,
colors, fragrances and extracts with prices, capacities and photos — from `src/SoapAndSoul.Data/Catalog/aromasoap.json`
(`Database:SeedCatalog`). Entries are only ever added: ones you edit or delete are left alone. Each entry has one pack
(its size and price) with the product page as its source; the sizes and prices are those of the day it was read
(2026-09-29). «Оновити ціни» in «Налаштування» (and «Оновити» in an ingredient's form) reads the site again: new prices, new sizes
as tiles, new products in «Довідник», «Повернути» takes it back. The JSON is the frozen seed of a fresh database.

```bash
dotnet build                                           # once, before installing the browser
pwsh tests/SoapAndSoul.UI.Tests/bin/Debug/net10.0/playwright.ps1 install chromium   # once, for UI tests
dotnet test                                            # domain, API integration and UI tests
dotnet publish src/SoapAndSoul.Api -c Release -o out   # server build
```

### Testing on a phone

A PWA can only be installed over HTTPS (or from `localhost`). The simplest options:
- Android + USB: `chrome://inspect` → Port forwarding `5068 → localhost:5068`, then open `http://localhost:5068` on the phone;
- or a tunnel (`dev tunnels`, `ngrok`) to port 5068.

In Chrome on Android: menu ⋮ → "Install app".

## MCP server

The API also hosts an [MCP](https://modelcontextprotocol.io) server at `/mcp` (Streamable HTTP, stateless), so an
assistant such as Claude can work with the same data as the app. Tools:

| Tool | Does |
|---|---|
| `list_categories` | Categories of a line with their rules (units, required, single, capacity, amortized). |
| `list_ingredients`, `create_ingredient`, `update_ingredient`, `delete_ingredient` | The ingredient catalog; results include the packs (the chosen one is bought) and the unit price. `purchasePrice`/`purchaseQuantity` set the chosen pack. |
| `list_recipes`, `get_recipe` | Recipes with cost per piece and per batch, item costs, missing required categories or groups («запашка або ефірна олія»), draft status and the last batch made. |
| `create_recipe`, `update_recipe`, `delete_recipe` | Recipe fields. A new recipe is a draft until a batch is made in the app. |
| `add_recipe_ingredient`, `set_recipe_ingredient_amount`, `remove_recipe_ingredient` | Composition, through the same selection rules as the app (one mold, base follows the mold, fragrances vs essential oils). |

Connect Claude Code to a local instance:

```bash
claude mcp add --transport http soap-and-soul http://localhost:5068/mcp
```

Settings: `Mcp:Enabled` (default `true`), `Mcp:ApiKey` and `Mcp:AllowAnonymous`. With a key, clients must send
`Authorization: Bearer <key>` (`claude mcp add ... --header "Authorization: Bearer <key>"`). Without a key the
endpoint is served only when `Mcp:AllowAnonymous` is `true` (development does that); otherwise `/mcp` is off.

## Voice input

On the recipe screen, the microphone button opens a sheet where the recipe can be dictated in Ukrainian:

1. **Speech → text on the device.** The browser's Web Speech API, with on-device processing requested where the
   browser supports it (Chrome's `processLocally`; the sheet shows "на пристрої"). Otherwise the browser's default
   engine is used. The text stays editable, and the keyboard's own dictation works too. The engine sits behind
   `ISpeechRecognizer`, so it can be replaced (e.g. Whisper in WebAssembly).
2. **Text → draft on the server.** `POST /api/recipe-drafts` sends the text and the line's catalog to a language
   model, which returns a structured draft: name, description, weight, time, and ingredients matched to
   catalog ids with the dictated amounts. The server keeps only ids from that catalog.
3. **Review → apply on the client.** The user sees the draft, then `RecipeDraftApplier` (Domain) merges it through
   the selection rules; ml ↔ drops are converted. Dictation adds to the recipe, so it can be done in parts.

The language model is reached through `ILlmClient` (`src/SoapAndSoul.Api/Llm`), so providers can be swapped.
Configured with the `Llm` section:

| Setting | Default | |
|---|---|---|
| `Llm:Provider` | `None` | `Anthropic` enables voice drafts; with `None` the microphone button is hidden. |
| `Llm:Model` | `claude-opus-5-5` | |
| `Llm:Effort` | `Low` | `Low`…`Max`; parsing a dictation is short extraction work. |
| `Llm:ApiKey` | — | Falls back to `ANTHROPIC_API_KEY` (or, in development, an `ant auth login` profile). Outside development, no key turns voice drafts off. |

For local development:

```bash
dotnet user-secrets set "Llm:Provider" "Anthropic" --project src/SoapAndSoul.Api
dotnet user-secrets set "Llm:ApiKey" "<key>" --project src/SoapAndSoul.Api
```

Requests opt into server-side refusal fallbacks (`fallbacks: "default"`), so a policy decline is retried on
Anthropic's recommended fallback model instead of failing.

## Deployment

Production runs on Azure App Service with a SQLite file on its persistent storage, and Blob Storage, reached through a managed identity.
On every push to `main`, GitHub Actions (`.github/workflows/deploy.yml`) builds and tests the app, deploys the
infrastructure from `infra/main.bicep`, then deploys the app onto it (the app is stopped meanwhile).
The Anthropic and MCP keys live in Key Vault and are set with `infra/set-secrets.sh`.
One-time Azure and GitHub setup: [docs/deploy/azure.md](docs/deploy/azure.md).

Installed apps update themselves; there is no need to reinstall. The app looks for a new version when it comes back
to the screen and every hour, downloads it in the background, then shows «Доступна нова версія» with «Оновити»
(pending edits are saved first). Not while brewing: the offer waits until the brewing screen is left.

## Structure

| Project | Purpose |
|---|---|
| `SoapAndSoul.Domain` | Shared by client and server: categories, selection rules, costing, validation, search, formatting. No EF or UI. |
| `SoapAndSoul.Data` | EF Core: entities, `SoapAndSoulDbContext`, SQLite migrations, supplier catalog, sample data. |
| `SoapAndSoul.Api` | ASP.NET Core Minimal API (`/api/...`) and MCP server (`/mcp`); also serves the client. Photos go to local disk or Azure Blob Storage (`IImageStorage`); language models behind `ILlmClient`. |
| `SoapAndSoul.Client` | Blazor WebAssembly PWA implementing the design in `docs/design/` (v4 prototype with the agreed changes from the UX review). |
| `tools/SoapAndSoul.Import` | One-off import of the old Azure SQL data into SQLite, run by `tools/import-azure-sql.sh` ([how](docs/deploy/azure.md#bringing-the-data-over)). |
| `tests/*` | xUnit: rules and calculations (Domain), API integration tests on a throwaway SQLite file with the real migrations (Api), Playwright browser tests of the main flows (UI; `HEADED=1` shows the browser). |

Documentation: all docs are indexed in [`docs/README.md`](docs/README.md).

Design reference: `docs/design/` — `soap-and-soul-v4.html` (the target prototype; open it in a browser, it needs a network
connection for React and Babel), `v4-ux-review.md` (agreed changes to it),
`soap-and-soul-mobile-v2.html` (earlier prototype), Nocturne design system guide, design discussion.
The move to v4 is done in stages, described in [`docs/changes/v4-renewal.md`](docs/changes/v4-renewal.md).
Stage 7 built photo cards in the ingredient picker and form ([`v4-picker.md`](docs/design/v4-picker.md)) and photo tiles
on the recipe screen from 1024 px width ([`v4-recipe-landscape.md`](docs/design/v4-recipe-landscape.md)).
The brewing picture is described in [`v4-brewing-art.md`](docs/design/v4-brewing-art.md) (prototype:
`soap-and-soul-v4-brewing.html`).

## Domain rules

- **Packs («Фасовка»)**: an ingredient is sold in one or more sizes, each a quantity and a price; the chosen one is what you buy
  («Комора» names it) and what the cost uses. A pack read from a supplier site keeps its source (shown as a grey line);
  editing its quantity or price makes it your own ([`packs.md`](docs/design/packs.md)).
- **Unit cost**: the chosen pack's price ÷ its quantity. Drops are bought in ml: 1 ml = 20 drops.
  A **mold** is reusable: its price is additionally divided by "uses per mold" (100 by default).
- **Mold / bottle / container** — one per recipe; its capacity becomes the amount of base and, for soap and perfume, the recipe weight (a candle has no weight).
- **Base** — one per recipe; when selected, it takes the mold capacity (or the default portion if there is no mold).
- **Essential oils and fragrances** cannot be combined in soap: selecting one removes the other.
- New ingredients are added with their default portion.
- **Colour**: base, pigment, extract, wax and dye ingredients can have a colour (`#RRGGBB`, a palette of 12 in the form,
  or none), which the brewing picture uses. Over MCP: `color` on `create_ingredient` / `update_ingredient` (`"none"` clears it).
- Required slots: soap — Mold, Base, Color, Packaging; perfume — Bottle, Base, Fragrance;
  candles — Container, Wick, Wax, candle fragrance (its own category, in grams), Packaging (dye is optional).
- **Shared ingredients**: an ingredient belongs to its category, and every line that uses the category offers it: fragrances are shared by soap and perfume, packaging by candles and soap (a fragrance is kept in drops or ml, the same choice in soap and perfume). Over MCP `list_categories` and `list_ingredients` name the `lines` of each.
- **Lines** (shown in the order candles, soap, perfume; the app opens on soap) are defined in one place, `Categories.Lines`: URL, label, icon, base, capacity unit,
  categories, a colour hue (candles yellow, soap blue, perfume pink; it tints the list, recipe and brewing screens and the
  card's «Зварити») and the words for making a batch (soap «Зварити / Варили», perfume «Змішати / Змішували», candles «Виготовити / Виготовляли»). A candle's container sets the
  amount of wax (a candle has no weight: no «Вага 1 шт» on its recipe or at the end of making it); unlike the soap mold it is used up, so it is ticked off while making a batch.
- **Stock**: three states per ingredient, set in the ingredient form («Наявність: Треба замовити | В наявності | Можна замовити»)
  and by the labelled pill of a row or tile in «Комора»: «Закінчилось: …» (to «Треба замовити»), «Куплено: …» (to «В наявності»),
  «Треба замовити: …» (from «Можна замовити»), «Прибрано: …» (the «Прибрати» pill on a «Треба замовити» row, back to «Можна замовити»), each
  with «Повернути». The number on the «Комора» button of the recipe list is the ingredients in «Треба замовити», across all lines.
  On the recipe screen an item that is not in stock says «Немає в наявності».
- **«Комора»** (`/pantry`, one line `/pantry/soap`): the whole list of ingredients of every line (it is the Довідник too) in three
  groups, each by name, with the count in its header: «Треба замовити», «В наявності», «Можна замовити» (the rest, 60 at a time
  with «Показати ще»); as rows on a phone and tiles on a tablet, with the line switch («Усі | Свічки | Мило | Парфуми»), search,
  category chips and «+ Новий»; search, chips and the line narrow every group.
- **Recipe list**: «Рецепти» with the labelled «+ Новий рецепт» button and the line switch on top; search with a clear button and
  a count («5 рецептів», «Знайдено 2 з 5»); one «Сортування: …» button cycling «Нещодавні» (the newer of the last batch
  and the creation time) → «За назвою» → «Дешевші спершу»; «Комора» and «Налаштування» in a bar at the bottom. A tap
  anywhere on a card opens the recipe. Swipe a card for «Дублювати» (a draft copy «… — копія» without the photo and
  batches) and «Видалити» (undo from the toast).
- **Keyboard and gestures**: Escape closes the top sheet or panel, one per press, and with none open goes back (clears
  the list's search, leaves the recipe or brewing); Enter presses a sheet's main button; a swipe down on a sheet's
  grabber closes it. Closing a changed ingredient form asks «Зберегти зміни?».
- **Recipe screen**: «⋯» offers the same «Дублювати» and «Видалити» (back to the list, undo from the toast). A draft says
  «Чернетка до першої партії».
  The required slots come first; optional ones (soap: extract, fragrance, essential oil, additional materials; candles: dye; «Витратні матеріали» in every line) follow in the order they were added.
  The cost bar names the empty required slots («Не обрано: …»). A new recipe left untouched (still «Новий рецепт»,
  nothing added or filled in) is discarded on leaving. Deleting an ingredient needs no confirmation: it is a soft delete that hides it from recipes, and the toast «Видалено: <назва>» offers «Повернути».
- **Brewing** («Зварити», perfume «Змішати», candles «Виготовити») from the card or the cost bar opens `/{line}/recipes/{id}/brew`: the
  number of pieces (starts from the last batch), totals for the batch, the mold in the count band (reusable, so not
  on the checklist), and one row per ingredient with the amount for the whole batch. «Закінчилось» marks an
  ingredient out of stock. «Партію зварено» records the batch; if that fails the screen stays and the retry sends the
  same batch id, so it is recorded once. A picture of the product (soap mold, perfume bottle, candle jar) builds up as ingredients are
  ticked and shows the finished piece as soon as the last one is ticked (the candle lights). A timer starts at the first tick
  and pauses while the screen is closed or the app is hidden. When everything is ticked, «Час» (the measured minutes as in the title,
  editable) and «Вага 1 шт» (not for candles) appear next to the count; the time is recorded whenever the timer ran (at least a minute), the weight only when everything is ticked. «Партію зварено» records the batch with its time, writes the time and
  weight into the recipe, closes the screen and shows the toast «Партію записано: N шт» with «Повернути», which takes the
  batch back, restores the recipe's previous time and weight and brings the ticked session back. The count, ticks and timer are
  kept per recipe on this device (localStorage, 12 h) until the batch is recorded, so «Вийти» and a reload lose nothing. The screen stays on while brewing.
- **Labour cost**: one hourly rate (the «Налаштування» sheet, gear in the bottom bar of the list, stored on the server) turns the recipe's
  time into labour per piece (rate × time ÷ pieces of the last batch; a batch's labour scales with the count, an estimate the measured time corrects). The cost bar shows «Матеріали … · Робота …» when the rate is set.
- **Undo** («Повернути», 8 s) for removing or replacing an ingredient, the automatic removal of aromas, a voice draft, a new
  recipe photo, saving or deleting an ingredient (packs included), the stock mark in «Комора» and a price refresh from the sites.

## Architecture decisions

- **A recipe is saved as a whole document** (`PUT /api/recipes/{id}`) with its full composition.
- **Batches made are separate records** (`PUT /api/recipes/{id}/batches/{batchId}`, undo with `DELETE`): a batch that
  only carries a count never changes the recipe's `Version`; one that carries minutes or weight also writes them into the
  recipe (bumping its `Version`) and undo restores them. A retry with the same batch id records it once. A new recipe is a draft
  until its first batch; the last batch's count is the next batch's default. A deleted recipe can be brought back
  with `POST /api/recipes/{id}/restore`.
- **Auto-save**: ~1 s after the last change, and immediately when leaving the screen or backgrounding the app.
- **IDs are Guid v7, generated by the client.** Every record has a `Version` (optimistic concurrency; a conflict
  returns `409` with the current copy) and supports soft delete. This prepares the ground for offline mode.
- **Client data access goes through interfaces** `IRecipeStore`, `IIngredientStore`, `IImageStore`
  (currently `HttpDataStore`).
- The client runs with `InvariantGlobalization` (smaller download): numbers are formatted in `Domain/Text/Formatting.cs`,
  sorting uses `UkrainianComparer`.
- Photos are resized in the browser to 1280 px before upload; the server checks the file signature (JPEG/PNG/WebP).

## Next steps

- **Authentication** (multiple users): `[Authorize]` on the `/api` group, Entra ID or ASP.NET Identity; the same for `/mcp`.
- **Offline**: a second `IRecipeStore`/`IIngredientStore` implementation on IndexedDB + a change queue and sync by `Version`.
- Cleanup of photos that are no longer referenced.