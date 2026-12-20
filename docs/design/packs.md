# Ingredient packs («Фасовка»)

Mockup: the Claude Design page «Фасовки інгредієнта» (pack tiles in the ingredient form). Wording: `vocabulary.md`.

An ingredient is sold in one or more sizes, like shoe sizes in a shop. Each size is a **pack**: a quantity and a price
(«10 мл / 45 грн», «50 мл / 165 грн»). It replaces the single «Покупка» (`PurchaseQuantity`/`PurchasePrice`).

## Rules (owner decisions)

1. The **chosen pack is the pack bought and the pack the cost uses**: exactly one chosen pack per ingredient, no
   «cheapest» logic. the recipe's ingredient line and «Комора» show it («Лаванда французька · 50 мл»; a single-piece pack «1 шт» adds no suffix).
2. A pack may carry a **source**: the site (a plain hostname), the product URL on that site and when it was last read
   from the site. Packs typed by hand have no source. Catalog entries seeded from aromasoap.com.ua have one pack with
   its source.
3. Editing the quantity or the price by hand of a pack that came from a site makes it the owner's own: its source is
   cleared and the grey line disappears.
4. A pack that is no longer on its site keeps a `Gone` flag and its grey line says «немає на сайті». A refresh sets the flag
   (see «Refresh») and clears it when the pack is back on the site.
5. A site pack removed with «Прибрати фасовку» is not remembered: it comes back with the next refresh (as a new tile, not chosen,
   as long as the ingredient has no pack of that quantity). Packs are therefore a plain child table that is replaced from the DTO
   on save, like recipe items (no soft delete). A refresh finds the product by a pack's source; when none is left, a catalog
   ingredient (its `Id` is `CatalogSeed.IdFor(product URL)`) is still linked to its product by that id, so its site sizes come
   back as tiles (never chosen: its own chosen pack stays) and the product is not added a second time.
6. Packs of one ingredient share one unit family (the ingredient's unit). One product sold in мл and in г is two
   ingredients (the owner kept it so, `docs/changes/ingredients-rework.md` decision 20).

## The form

- Field «Фасовка» replaces «Покупка». Tiles in a 3-column grid at every width, each a `<button>` with `aria-pressed`
  showing the quantity over the price («50 мл» / «1 290 грн»); the chosen tile has the gradient-soft fill and the accent edge.
- The form opens with the chosen pack's inline editor open under the tiles (the `.purchase` row «Кількість за Ціна» and
  «Прибрати фасовку» with `ph-x`); with no chosen pack the first one is chosen and open. The chosen tile has
  `aria-expanded` and `aria-controls` (owner's decision, UI polish, Dec 2026; the editor used to open only on a second tap).
- Tap another tile: it becomes the chosen one and the editor stays open, now for that pack. Tap the chosen tile: the
  editor closes; tap it again to open it. «Прибрати фасовку» closes the editor.
- A dashed tile with «+» and the caption «Додати» under it (`aria-label` «Додати фасовку») adds a new chosen pack with the editor open.
- «Прибрати фасовку» is hidden while there is only one pack. Like all form edits it is saved with «Зберегти». The pack
  that was chosen before the removed one is chosen again (else its neighbour), so the bought pack never changes by itself.
- Tiles are in size order. A new pack sits at the end while it is filled; the tiles are re-sorted when the editor closes
  (tapping the chosen tile again or another tile), never while typing.
- A pack whose quantity and price are both blank is dropped when another tile is chosen and when the form is saved (a partly
  filled one stays and shows «—»).
- A new ingredient opens with one empty chosen pack and its editor open.
- Escape, a swipe down on the grabber or a tap on the scrim with unsaved changes (packs included, in any order) asks
  «Зберегти зміни?» with «Не зберігати» and «Зберегти»; without changes the form just closes. «Скасувати» closes at once.
- One grey line under the tiles for the chosen pack: «aromasoap.com.ua · оновлено вчора» (the site is a link to the
  product URL, opened in a new tab, only after the URL validates), or «aromasoap.com.ua · немає на сайті» when gone.
  No line for an own pack.
- The hint «Ціна за мл: …» follows the chosen pack.

## The source rule on save (`Mapping.Apply`)

| Stored pack | Incoming pack | Result |
|---|---|---|
| site pack, same quantity and price | any source | the stored source stays (the server owns it) |
| site pack, quantity or price changed | any source | source cleared (rule 3) |
| own pack, or a new pack | a source that validates | accepted (so «Повернути» after saving an ingredient re-attaches it) |
| own pack, or a new pack | none or invalid | stays own |

An invalid stored source never blocks saving: the validator does not check it; `Mapping.ApplyPacks` is the single gate
for an incoming source, and the client shows the link only after `PackSource.IsValid`.

## Refresh («Ціни з сайтів»)

Where: «Оновити» at the right end of the grey line (this ingredient only, `aria-label` «Оновити ціни з сайту», shown only
while the packs are unedited) and «Оновити ціни» in «Налаштування», section «Ціни з сайтів» (one row per site: «aromasoap.com.ua»
/ «оновлено 5 дн. тому», the oldest read of the site's live packs; the button reads all sites). One toast afterwards:
«Оновлено ціни: N» (N = ingredients whose packs changed or were added) with «Повернути», «Ціни без змін», or
«Не вдалося оновити: aromasoap.com.ua» for a site that failed (the other sites are still applied).

**Matching.** A site variant matches a pack by `(SourceUrl, Quantity)`: the site and the product URL identify the product, the
quantity the size. A pack that still has a source always has the site's quantity (an edit clears the source), so no column is needed.

- A matched site pack takes the site's price, clears `Gone` and gets `RefreshedAt` = the time the site was read (not the time of
  the apply: a reused read writes nothing for an unchanged pack). Only an actual change of price or `Gone` gives the ingredient
  a new `Version`; a date alone does not.
- A site pack the product page no longer lists gets `Gone`; the pack stays and keeps its price.
- A size on the site that the ingredient has no pack of becomes a new tile (not chosen, with its source), up to 30 packs. This
  also brings back a site pack removed by hand. Own packs are never touched, and a site size next to an own pack of the same
  quantity is not added.
- **The chosen pack never changes by a refresh**, only its price (if it is a site pack).
- **New products** (full refresh from «Налаштування» only, not the single-ingredient «Оновити»): a product of the site whose URL was
  never stored (deleted rows included) and that has no live ingredient of the same category and name is added to «Довідник»
  (`InStock = false`, one chosen pack: the reader's pick, as the seed, plus the other sizes as tiles), with the colour from the name rules.
- **Guard.** A broken page must never mark everything gone: if the products of a category that were not found on the site
  are more than max(10, half) of those the app links to it, the whole site fails and nothing is written. Packs already marked
  `Gone` are not counted, so discontinued products never block later refreshes.
- **Pause.** A site is read at most once per 5 minutes: a refresh within 5 minutes of the last read (successful or failed) reuses it,
  and the read happens inside the one-at-a-time apply, so simultaneous refreshes read once. There is no refusal. A product page
  fetched for a new mold's weight that gave none (or failed) is remembered until the app restarts and not fetched again, so
  the 20-page budget of a read goes to other molds. One failing product page never fails the site.
- **Undo** («Повернути»): restores prices, `Gone` marks, removes the tiles the refresh added and removes the new «Довідник» entries
  unless they were used in a recipe or edited since (a new entry saved after the refresh, e.g. marked «В наявності», stays). The
  «оновлено» dates stay. An ingredient edited since the refresh is skipped. When nothing could be restored the answer is 409 and the
  toast says «Не вдалося повернути ціни»; a concurrent save is retried once, and an entry a recipe took meanwhile is kept.
- The client asks again once with the same id after a timeout or a network error (the server returns the stored result), and a
  failed reload of the lists after a successful refresh still shows the result and «Повернути».
- Anyone can start a refresh (the API has no authentication). Molds sold in sets keep one pack «1 шт» priced per piece from the
  smallest set, so the seeded packs keep matching.

## In the code

- `Sites/` («Ціни з сайтів», rules in «Refresh» above): `ISiteReader` is one supplier site (`Site`, `ReadAsync` → `SiteProduct`s in the app's terms), `AromasoapReader` the only class that knows a site's markup (port of the old scraper; `AddSiteReader<T>(baseUrl)` gives it its own `HttpClient`: fixed address, no redirects, 30 s, 32 MB cap, automatic decompression, `Mozilla/5.0` User-Agent; adding a site is one class and one call). `PriceRefreshState` (singleton, in memory, one instance): a site read (made inside the apply lock) is reused for `Sites:PauseMinutes` (5) even when it failed, has its own 60 s budget, one refresh applies at a time, product pages that gave no weight are remembered (not fetched again), the last 20 refreshes for 15 min (repeat by id, undo). `Services/PriceRefreshService`: matches packs by `(SourceUrl, Quantity)` (a catalog entry without site packs by its id `CatalogSeed.IdFor(url)`), stamps `RefreshedAt` with the read's time, sets/clears `Gone`, adds new sizes as tiles and (full refresh only) new products to «Довідник», the guard (a broken page never marks everything gone), one `SaveChanges` per site; `Version` changes only when more than a date did. Endpoints: `GET /api/sites`, `PUT|DELETE /api/price-refreshes/{id}` (idempotent; undo skips ingredients saved since, removes new entries not used in a recipe, answers 409 when nothing was restored). Only product pages that pass `PackSource.IsUrl` for the reader's site are ever fetched. No MCP tool. Tests use `FakeSite` (fixtures in `tests/SoapAndSoul.Api.Tests/Fixtures/aromasoap`); `ApiFactory` always replaces the reader's handler, so nothing reaches the network.

- `IngredientSheet`: «Фасовка» is a 3-column grid of tiles (`aria-pressed`; the chosen one also `aria-expanded`/`aria-controls`): the form opens with the chosen pack's editor open (no chosen pack: the first), tapping another tile chooses it and keeps the editor open, tapping the chosen one closes or opens the editor («Кількість за Ціна», «Прибрати фасовку» hidden for the last pack; removing closes it), the dashed tile («+» with the caption «Додати») adds a chosen pack; one grey line for the chosen site pack (the link only after `PackSource.IsValid`; it disappears when the quantity or price is edited) with «Оновити» at its right end (44 px, `aria-label` «Оновити ціни з сайту», only while no pack was edited; it refreshes this ingredient via `PriceRefresh`, and the open form takes the refreshed packs and `Version` from `CatalogState` through its `_base` copy, so «Зберегти» does not conflict and «Повернути» works with the form open). `docs/design/packs.md`. Escape, a swipe down or the scrim with unsaved changes (a snapshot of the form as opened, packs in any order) asks «Зберегти зміни?» («Не зберігати» / «Зберегти»); «Скасувати» closes at once.
- `SettingsSheet` («Налаштування», the hourly rate and the section «Ціни з сайтів»: a row per site and «Оновити ціни», not tied to «Зберегти») opens from the gear in the list's bottom bar (`.list-foot`, beside «Комора»). `Services/PriceRefresh` (app-lifetime, like `RecipeActions`) starts a refresh, reloads the loaded lines (`CatalogState.ReloadLoadedAsync`) and shows one toast: «Оновлено ціни: N» with «Повернути», «Ціни без змін» or «Не вдалося оновити: сайт».
