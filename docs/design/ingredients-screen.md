# Ingredients without a recipe: three layouts (issue #30)

Status: options in the prototype, none chosen yet. The owner rejected A, B and C and answered product questions (below); D is the answer to them. The page «Soap and Soul v4 Ingredients Screen» of the Claude Design canvas
(exported byte for byte as `soap-and-soul-v4-ingredients.html`, a copy of «Soap and Soul v4» with the new screen) has a switch
«Інгредієнти окремо від рецептів (#30)» in its side panel (A, B, C; the prop `ingredientsVariant`, start screen `ingredients`),
with the three lines. `soap-and-soul-v4.html` and `soap-and-soul-v4-brewing.html` are re-exported from the canvas as they are there. All three give the same
things: the ingredients of the line by category, «В наявності» / «Довідник» tabs and search, «Новий інгредієнт», the pencil
(the existing form), the stock toggle, and delete with a «Повернути» toast («Видалено: …»). They differ in where it lives.

| | Entry | Phone | Tablet |
|---|---|---|---|
| A | button «Інгредієнти» next to «Купити» in the recipe list | one screen, rows under category headings | the same, rows in a grid |
| B | segment «Рецепти \| Інгредієнти» above the list | the same screen as A, with the segment instead of «Рецепти» back | the same, grid |
| C | the same button as A | categories first, then the chosen category | a column of categories on the left, ingredients of the chosen one on the right |

After #32 an ingredient belongs to its category and a shared one (a fragrance, packaging) shows in every line that uses the
category; the screen lists by the line's categories.
Wording follows [`vocabulary.md`](vocabulary.md); the prototype keeps some older words elsewhere (see `v4-ux-review.md`).

## D. «Комора» (from the owner's answers)

- Who and when: the owner goes to ingredients outside a recipe to mark what was bought, to add a new purchase and to check prices
  and order. Up to 30 ingredients are in stock; the catalog («Довідник», about 2400) is rarely used. It is one pantry for all lines,
  grouped by category. The commonest action: add or edit, and put something in «Купити» (both: an ingredient that is in stock but
  running out, and one that is not in the list yet).
- The screen: «Комора» with three tabs «Купити N», «В наявності N», «Довідник» (quieter). Rows by category. One tap changes the state:
  «Куплено» (in «Купити»), «Закінчилось» (in «В наявності»), «В наявності» (in «Довідник»); the pencil opens the form.
  «Новий інгредієнт» from the «Купити» tab lands in «Купити».
- Entry: «Комора» replaces «Купити» in the bottom bar of the recipe list (the badge is the number to buy). The shopping sheet is not
  needed, and issue #31 (adding to «Купити» by hand) is covered by «Закінчилось» and by creating from the «Купити» tab.
- Open: the model change for «Закінчилось» on an ingredient that no recipe uses (today `ranOut` exists only in the prototype and on the
  brewing screen), the words «Комора» and «Закінчилось» in `vocabulary.md`, tablet layout (two columns «Купити» | «В наявності»?).
