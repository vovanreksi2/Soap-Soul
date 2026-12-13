# Ingredients without a recipe: «Комора» (issue #30)

Status: the owner chose D, «Комора», as the base; variants A, B and C were removed from the prototype. The page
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
14. The prototype shows toasts at the top over the status bar; the app keeps them at the bottom (CLAUDE.md), nothing to port.

Still open from before: the model change for «Немає» on an ingredient no recipe uses (today `ranOut` exists only in the prototype and
on the brewing screen).
