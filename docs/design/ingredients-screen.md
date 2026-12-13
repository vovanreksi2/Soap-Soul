# Ingredients without a recipe: three layouts (issue #30)

Status: options in the prototype, none chosen yet. The page «Soap and Soul v4 Ingredients Screen» of the Claude Design canvas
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
