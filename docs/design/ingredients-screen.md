# Ingredients without a recipe: «Комора» (issue #30)

Status: the owner chose D, «Комора», as the base; variants A, B and C were removed from the prototype. Then the owner asked
for a leaner take without tabs: E (below); then for one shaped like the recipe list: F (below), which is the design being built
(see «Decisions» under F; they override the prototype and the older variants).
The side panel switch «Комора (#30)» (prop `pantryVariant`: F, E or D) shows each. The page
«Soap and Soul v4 Ingredients Screen» of the Claude Design canvas is exported byte for byte as
`soap-and-soul-v4-ingredients.html` (a copy of «Soap and Soul v4» with the new screen; start screen `ingredients`).
Wording follows [`vocabulary.md`](vocabulary.md); the prototype keeps some older words elsewhere (see `v4-ux-review.md`).

Earlier options, for the record: A (a separate screen behind an «Інгредієнти» button), B (a «Рецепти | Інгредієнти» segment),
C (categories first). All three were per line; the owner rejected them and answered the questions below.

## The owner's answers

- Who and when: the owner goes to ingredients outside a recipe to mark what was bought, to add a new purchase and to check prices
  and order. Up to 30 ingredients are in stock; the catalog («Довідник», about 2400) is rarely used. It is one pantry for all lines,
  grouped by category. The commonest action: add or edit, and put something in «Купити» (both: an ingredient that is in stock but
  running out, and one that is not in the list yet).

## The screen as prototyped

- «Комора» with three tabs «Купити N», «В наявності N», «Довідник» (quieter). Rows by category. One tap changes the state:
  «Куплено» (in «Купити»), «Закінчилось» (in «В наявності»), «В наявності» (in «Довідник»); the pencil opens the form.
  «Новий інгредієнт» from the «Купити» tab lands in «Купити».
- Entry: «Комора» replaces «Купити» in the bottom bar of the recipe list (the badge is the number to buy). The shopping sheet is not
  needed, and issue #31 (adding to «Купити» by hand) is covered by «Закінчилось» and by creating from the «Купити» tab.

## F. «Комора» shaped like the recipe list (the owner's idea, the design to build)

The same parts in the same places as «Рецепти», so nothing new to learn. The owner's final decisions (they override anything
older in this file and in the prototype) are listed under «Decisions» below.

- **Title row**: «Комора», «+ Новий» (a new ingredient, as «+ Новий рецепт»; no bottom button; visible text «Новий»,
  `aria-label` «Новий інгредієнт») and the line switch with «Усі» first («Усі | Свічки | Мило | Парфуми», 48 px, line hues;
  «Усі» has no line hue: it stays lavender). The owner chose to keep «Усі»: one look at what to buy for every line.
- **Tools row**: «Пошук за назвою» with «Очистити пошук» and the count («2 412 інгредієнтів», «Знайдено 3 з 2 412»: the sum of the
  groups; `Formatting.Ingredients`). No sort button: every group is sorted by name. The search and the chosen chips are not remembered.
- **Category chips**: icon + text, no counts, several at once (`aria-pressed`), «Усі» first and on while none is chosen
  (tapping it clears the choice). A line chosen: the categories of the line. «Усі» lines: one chip per category label (keys that
  share a label, such as «Запашка» of candles and of soap, are one chip): 14 chips with «Усі». Quiet until chosen: no fill and
  no edge, muted icon; a chosen one gets the soft gradient, the accent edge and a check in place of its icon (not colour alone).
  Phone: one row that scrolls sideways; from 720 px they wrap.
- **Rows on the phone, tiles from 720 px**, in three groups (see «Decisions (13 Dec 2026, final)»), CSS only on the same markup.
  A phone row: a 48 px thumb, the name in one line, the meta and the mark at the right end (48 px target). Tiles: a grid (photo 4:3,
  the category icon on the line's tint when there is no photo, the name in two lines, the meta). The group and the mark's icon say
  the state: no «Немає» flag and no dimming. Columns: about 4 at 800 px, 5 at 1280 px.
- **Meta** is «Мило · 10 мл за 120 грн»: the line(s) (only while «Усі» lines are shown; a category shared by lines lists them
  in display order, «Свічки, Мило»), then the chosen pack in the purchase format of `vocabulary.md` (quantity, «за», price).
- **The row or tile is one stretched button** that opens the ingredient form; its accessible name is the ingredient's name
  (never «Редагувати: …», a retired word). The stock mark is a separate button above it.
- **The stock mark** (a 48 px round button in the photo's corner on a tile, at the right end of a row; no `aria-pressed`, its
  `aria-label` names the action: «Закінчилось», «Куплено», «Треба замовити») moves the ingredient to the next state with a toast and
  «Повернути» (see «Decisions (13 Dec 2026, final)»). The row keeps its place until the line, the chosen categories or the search change.
- Search narrows every group; there is no «З довідника» section. Nothing found: «Нічого не знайдено за «…».» A filter that leaves
  nothing: «У цій категорії порожньо.» (never «нічого немає»).

### Decisions (the owner, final)

1. **Stock mark: yes, and «Комора» replaces «Купити».** The bottom bar of the recipe list holds «Комора» (icon `ph-package`)
   instead of «Купити»; its badge is the number of ingredients in «Треба замовити», and the gear stays. The shopping
   sheet is removed; the domain `ShoppingList` keeps only `OutOfStock` (recipes' «Немає: …»); the badge counts «Треба замовити». Bulk «Куплено» is dropped.
2. **Routes:** `/pantry` is «Усі» lines, `/pantry/{slug}` one line; a reload or Back keeps the place. From the recipe list the
   button opens `/pantry`. «‹ Рецепти» in the topbar goes to the chosen line's list, or to the last line used under «Усі».
   Escape clears the search first, then goes back. An unknown slug is «not found»; no line's slug may equal `pantry`.
3. **Sort (removed 13 Dec 2026):** the groups are sorted by name; there is no sort button.
4. **Membership (replaced 13 Dec 2026, see «Decisions (13 Dec 2026, final)»):** «Комора» and «Довідник» are one list; the
   difference is the stock state. There is no «in stock or used by a recipe» rule.
5. **Colour:** with a line chosen the page is that line's tone. Under «Усі» a tile (and its form) of a category used by one line
   takes that line's tone; a category shared by lines stays lavender.
6. **«+ Новий»:** if the chosen chips resolve to one category key, the form opens for it; otherwise a chooser lists the
   categories (a line named under each of a shared label). A new ingredient starts in stock.
7. **Out of scope:** «Вироби», sets, the merge of duplicate fragrances, bulk «Куплено», «Оновити ціни» from «Комора».

## E. «Комора» without tabs (the owner's idea)

One list instead of three tabs; whether an ingredient is at home is a mark on the row, and two levels of filters narrow it.

- **The list** is the pantry: what is in stock, what is out of stock («Закінчилось» was tapped) and what a recipe uses. The
  catalog («Довідник») never lists itself: while searching, matches outside the pantry follow under «З довідника» (60 at most).
  Rows stay in alphabetical order inside a category, so a tap never moves a row under the finger.
- **The mark**: a 48 px round toggle at the right end (`aria-pressed`, `aria-label` «В наявності: …»). In stock: filled with the
  gradient and a check. Not in stock: an empty ring, warn-coloured when a recipe needs it; the row's photo dims and the meta starts
  with «Немає · для 2 рецептів» in `--color-warn` (text and colour, never colour alone). A tap flips it with a toast
  «Куплено: …» or «Закінчилось: …» and «Повернути».
- **The row** is one stretched button to the form (named by the ingredient, as in F); no pencil. Meta: the pack «50 шт за 400 грн», and the line
  while «Усі» lines are shown.
- **Filters**: level 1, the lines «Усі | Свічки | Мило | Парфуми» (48 px, line hues); level 2, category chips with counts, only the
  categories that hold something (with «Усі» lines, categories of the same name are one chip). Next to the search, one toggle
  «Немає N» replaces the «Купити» tab; a row ticked while it is on stays until the filter changes.
- **Layout**: phone: lines, then search + «Немає», then a row of category chips that scrolls sideways. From 720 px: lines,
  search and «Немає» in one row, chips wrap, and the categories flow in columns (two at 800 px, three at 1280 px) instead of a grid
  with half-empty rows.
- «Новий інгредієнт» opens the form at once when the filters leave one category, otherwise the category chooser (line named under
  each category while «Усі» lines). A new ingredient starts in stock.

What E fixes from the audit of D: one action per row and the row opens the form (3), 48 px targets (4), the pack on the row (5),
undo on one-tap changes (2), toasts in the «Що сталося: що» pattern (1), tablet columns (7), the catalog only through search (8),
shared categories chosen per line (10).
Still open in E: bulk «Куплено все» with «Немає» on (6), the word «Комора» in the vocabulary, a route for the screen and its filters,
and «Немає» on an ingredient no recipe uses needs the model change below.

## UI/UX audit of D (phone 390, tablet 800 and 1280)

Measured in the prototype on the phone: tabs 40 px high, the pencil 36 × 44 px, tab counts 11 px, the row's text column
117 px wide (the action button takes 105 px, the pencil 36 px), so names wrap to four lines and the meta to three.
Muted text (#9397ab on the row #232532) is about 5:1, which passes.

### Must change

1. **Wording against `vocabulary.md`.** The row meta «Закінчилось · у 2 рец.» uses the action verb as a status (the status is
   «Немає»; «Закінчилось · у списку покупок» is a retired phrase) and abbreviates «рецепт». «Потрібно для рецептів» is a new phrase.
   Toasts ««Крафт-коробка» є в наявності» and «… додано в «Купити»» break «Що сталося: що». Proposed: meta «Немає · у 2 рецептах» /
   «Для 2 рецептів»; toasts «Куплено: Крафт-коробка», «Закінчилось: Лаванда…», «Додано в Купити: …», each with «Повернути».
   «Комора» needs a row in the vocabulary.
2. **Undo for one-tap moves.** «Куплено», «Закінчилось» and «В наявності» move the row to another tab at once with no undo.
   Each needs the «Повернути» toast (as «Купити» has today with «Куплено: N»).
3. **One action per row, the row opens the form.** Three targets per row (row, a wide text button, a 36 px pencil) and 28 identical
   «Закінчилось» buttons on «В наявності» make the list heavy and squeeze the name. Make the whole row the stretched button to the form
   (as recipe cards and picker cards are), drop the pencil, and keep one trailing action: a text button only where it is the job of the
   tab («Куплено» in «Купити»), a 48 px icon button with an `aria-label` («Закінчилось: …») in «В наявності» and «Довідник».
4. **Touch targets.** Tabs to 48 px (as the line switch), every icon button to 44 × 44 at least.
5. **«Купити» rows show what to buy.** The vocabulary says «Купити» shows «Лаванда французька · 50 мл»: add the chosen pack and its
   price; the tab may end with the sum. Price is one of the owner's three reasons to open the screen.
6. **Bulk «Куплено».** After a shopping trip the owner marks several at once: a «Куплено все» (or a selection mode) on the «Купити» tab,
   with one toast «Куплено: N» and «Повернути».

### Should change

7. **Tablet 1024+ shows both sides.** With up to 30 in stock, the three-column grid leaves half-empty rows under one-item categories.
   From 1024 px put «Купити» and «В наявності» side by side (two columns, «Довідник» stays behind search); keep the tabs on the phone and
   at 800 px.
8. **«Довідник» is search-first.** 2400 entries cannot be grouped and listed: show a search prompt and results (60 + «Показати ще», as the
   picker), not the whole catalog.
9. **One tools row.** On the tablet the tabs and the search are one 48 px row of fixed proportions; tab counts at the size of the label.
10. **Shared ingredients.** Grouping by the category label merges «Запашка» of candles (grams) and soap/perfume (ml), and the «Новий
    інгредієнт» category chooser deduplicates by label, so one of them cannot be created there. Group and choose by category key;
    show the line marks (line hues) on a row used by more than one line.
11. **Empty states with a next step.** «Купувати нічого.» → «Усе є» with a hint how something gets here («Закінчилось» in «В наявності»
    or while brewing).

### Can wait

12. Prices: the date of the last «Ціни з сайтів» refresh and «Оновити ціни» reachable from «Комора».
13. A route for the screen (`/pantry`, the tab in the query) so back and a reload keep the place.
14. The prototype shows toasts at the top over the status bar; the app keeps them at the bottom ([`client.md`](../architecture/client.md#layout)), nothing to port.

Still open from before: the model change for «Немає» on an ingredient no recipe uses (today `ranOut` exists only in the prototype and
on the brewing screen).

## Idea: «Комора → Рецепти → Вироби» (the owner's, to be discussed)

The app could follow the making itself: ingredients are taken from «Комора», recipes are made of them, batches give finished
pieces. Three top-level places with one line switch kept across them, and links along the chain (an ingredient shows the recipes
that use it; a recipe shows what is missing and its batches; a batch shows its recipe and cost). Data for the first two exists;
«Вироби» can start as the history of `RecipeBatch` (no model change); stock of finished pieces, gift sets and ingredient quantities
used up by a batch are new models and separate issues. Open: what a «набір» is, and whether finished pieces are counted (sold, left).

## G. Decisions (13 Dec 2026, final)

The owner's decisions; they override everything above and in the prototype.

1. **One list.** «Комора» and «Довідник» are one list; the difference is the stock state. There is no membership rule «in stock or used by a recipe».
2. **Three groups**, in this order, each sorted by name, each with a header and its count: «Треба замовити · 3» (a new explicit state),
   «В наявності · 28», «Можна замовити · 2 370» (the rest of the catalog, paged 60 at a time with «Показати ще»). A group is drawn only while it shows at least one row (its header count follows the totals). There is no «Немає · потрібно для рецептів» and no sort button.
3. **The mark per group.** «В наявності»: «Закінчилось» (to «Треба замовити»). «Треба замовити»: «Куплено» (to «В наявності»).
   «Можна замовити»: «Треба замовити» (to «Треба замовити»). Each has a toast («Закінчилось: Лаванда», «Куплено: Лаванда»,
   «Треба замовити: Лаванда») with «Повернути», which restores the exact previous state. A «Треба замовити» row also has
   «Прибрати» (`ph-x`, 44 px; to «Можна замовити»; toast «Прибрано: Лаванда»). The ingredient form sets any of the three states
   («Наявність»: «Треба замовити | В наявності | Можна замовити»). Rows stay in place until the line, the chips or the search change.
   Leaving «В наявності» anywhere (brewing's «Закінчилось», the picker's toggle) means «Треба замовити».
4. **Search, chips and the line narrow every group.** «Знайдено X з N»: X is the sum of the groups, N the whole list of the chosen line and categories without the search.
5. **The badge** on «Комора» in the recipe list is the number of ingredients in «Треба замовити». A recipe's «Немає: …» stays derived
   from the stock (not in stock).
6. **Model:** `Ingredient.ToOrder` (a bool beside `InStock`; the state is `InStock`, else `ToOrder`, else «Можна замовити»; a save stores
   `ToOrder && !InStock`); `GET /api/ingredients?stock=toorder|instock|orderable`; MCP `stock`.

## H. The stock control is a labelled pill, and «Комора» shares its list with the picker (19 Dec 2026)

The owner's decisions; they replace the round marks of F and G where they differ.

1. **The stock control is a pill with text**, never an icon-only button (the old icon was odd and did not always show). On a row or tile:
   «Закінчилось» (in stock, to «Треба замовити»), «Куплено» («Треба замовити», to «В наявності»), «Треба замовити» («Можна замовити»,
   to «Треба замовити»); a «Треба замовити» row also has «Прибрати» as a second, quiet pill (to «Можна замовити»). Same words, toasts
   and «Повернути» as in G; no `aria-pressed`. Targets are 48 px high (the drawn pill is 36 px). The row is a plain wrapping flex line: the name
   keeps at least 96 px (it truncates with an ellipsis when the pills share its line), and the pills move to a second line at the right only when the row is too narrow
   (320 px); there is no width below which they always wrap. The warn colour is the «Треба замовити» **state's**: it is on the «Куплено» pill of a row in that state,
   not on the «Треба замовити» pill of the hundreds of «Можна замовити» rows (those are neutral). While a pill saves it is `aria-disabled`, never `disabled`
   (a disabled button drops the focus, and the next Enter would reach «Готово»); a repeat press is ignored.
2. **One list for «Комора» and the ingredient picker.** The group (header with count, «Показати ще»), the row or tile (`pf-*` markup, 48 px thumb
   below 720 px, tiles from 720 px) and the pill are the same components in both (`IngredientGroup`, `IngredientRow`, `StockPills`); the
   picker adds a selection state (a tint, a check badge, the row's button is a checkbox), the pencil «Редагувати» and its footer;
   «Комора» opens the form from the row. See [`v4-picker.md`](v4-picker.md).

## I. In the code

- `Pages/PantryPage` («Комора», docs/design/ingredients-screen.md «F» and «G»): `/pantry` is «Усі» lines, `/pantry/{slug}` one line (an unknown slug is not found; no line's slug may be `pantry`), so a reload or Back keeps the place. «‹ Рецепти» goes to the chosen line's list, or to `ListState.LastLine` under «Усі»; Escape clears the search, then goes back. The list is three groups with headers and counts («Треба замовити · 3», «В наявності · 28», «Можна замовити · 2 370»; a group with no row on screen is not drawn), each sorted by name; there is no sort button. It never loads whole lines: it asks `IIngredientStore.QueryIngredientsAsync` (`GET /api/ingredients` with `stock=` per group, in parallel, the chosen `line` and `category` keys, `q`; pages of 200 for the first two groups and 60 with «Показати ще» for «Можна замовити»), hands every page to `CatalogState.Absorb` (one object per id; a copy written locally after the request started is kept, `CatalogState.Stamp`) and keeps only the ids per group (`PagedIds`), so a mark, a save, a delete or a restore changes the row in place and a row never moves until the line, the chosen categories or the search change (the search waits 250 ms, a newer request cancels the older one). After every change and every page `Reconcile` tells each group whether each shown ingredient belongs to it now (`PagedIds.Track`; a page never draws a row another group shows): the group it leaves counts it out, the group it joins counts it in (the row stays in the group it was shown in, with the mark of its new state), so the headers follow. «Показати ще» asks from how far the pages reached less the rows that left or moved in that group, takes that many more plus the arrivals, adds only ids not shown yet, and a window of only shown ids asks the next one (`PagedIds.Next`/`Append`). A refresh also asks for rows that moved to another group, by name in their current group. The list is drawn by the components shared with the picker (`Components/IngredientGroup`, `IngredientRow`, `StockPills`; they differ only in content; the search field is the shared `SearchField`, also on the recipe list). The stock control is a labelled pill, not an icon (no `aria-pressed`, 48 px high, `aria-disabled` while it saves with the busy guard in `StockPills`; the warn colour is on «Куплено», the «Треба замовити» state's pill): «Закінчилось» (in stock, to «Треба замовити»), «Куплено» (to «В наявності»), «Треба замовити» (from «Можна замовити»); a «Треба замовити» row also has a «Прибрати» pill (to «Можна замовити»). A new ingredient goes on top of the group of its state. A failed request keeps the rows and shows a toast, or the retry screen when nothing is shown. A price refresh reaches the page through `CatalogState.Reloading` (no line may be loaded): it fetches the shown rows again (moved ones too) and takes their copies, so an open form follows. «Знайдено X з N»: X is the sum of the group totals, N the total of the same line and chosen chips without a search (one `take=1` request). Chips are per category name (several keys with one name are one chip); «+ Новий» opens the form for the one key the chips leave, else `CategoryChooser`. Under «Усі» an item of a one-line category gets that line's `line-tone`, a shared category stays lavender. `LineSwitch ShowAll` adds «Усі» (no line hue). `IngredientSheet`'s `Line` is nullable (colour only); its «Наявність» offers «Треба замовити | В наявності | Можна замовити». The list is `.pf-list`: rows below 720 px, tiles from 720 px, the same markup (`pf-*` in `app.css`).
