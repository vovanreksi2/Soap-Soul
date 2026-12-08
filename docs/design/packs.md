# Ingredient packs («Фасовка»)

Mockup: the Claude Design page «Фасовки інгредієнта» (pack tiles in the ingredient form). Wording: `vocabulary.md`.

An ingredient is sold in one or more sizes, like shoe sizes in a shop. Each size is a **pack**: a quantity and a price
(«10 мл / 45 грн», «50 мл / 165 грн»). It replaces the single «Покупка» (`PurchaseQuantity`/`PurchasePrice`).

## Rules (owner decisions)

1. The **chosen pack is the pack bought and the pack the cost uses**: exactly one chosen pack per ingredient, no
   «cheapest» logic. «Купити» shows it («Лаванда французька · 50 мл»; a single-piece pack «1 шт» adds no suffix).
2. A pack may carry a **source**: the site (a plain hostname), the product URL on that site and when it was last read
   from the site. Packs typed by hand have no source. Catalog entries seeded from aromasoap.com.ua have one pack with
   its source.
3. Editing the quantity or the price by hand of a pack that came from a site makes it the owner's own: its source is
   cleared and the grey line disappears.
4. A pack that is no longer on its site keeps a `Gone` flag and its grey line says «немає на сайті». Nothing sets the flag
   yet (see «Next»); the model, the DTO and the display support it.
5. A site pack removed with «Прибрати фасовку» is not remembered: it comes back with the next refresh. Packs are therefore a
   plain child table that is replaced from the DTO on save, like recipe items (no soft delete).
6. Packs of one ingredient share one unit family (the ingredient's unit). One product sold in мл and in г is two
   ingredients (a later stage).

## The form

- Field «Фасовка» replaces «Покупка». Tiles in a 3-column grid at every width, each a `<button>` with `aria-pressed`
  showing the quantity over the price («50 мл» / «1 290 грн»); the chosen tile has the gradient-soft fill and the accent edge.
- Tap a tile: it becomes the chosen one. Tap the chosen tile: the inline editor opens under the tiles (the
  `.purchase` row «Кількість за Ціна» and «Прибрати фасовку» with `ph-x`); the chosen tile has `aria-expanded` and
  `aria-controls`.
- A dashed «+» tile (`aria-label` «Додати фасовку») adds a new chosen pack with the editor open.
- «Прибрати фасовку» is hidden while there is only one pack. Like all form edits it is saved with «Зберегти». The pack
  that was chosen before the removed one is chosen again (else its neighbour), so the bought pack never changes by itself.
- Tiles are in size order. A new pack sits at the end while it is filled; the tiles are re-sorted when the editor closes
  (tapping the chosen tile again or another tile), never while typing.
- A pack whose quantity and price are both blank is dropped when another tile is chosen and when the form is saved (a partly
  filled one stays and shows «—»).
- A new ingredient opens with one empty chosen pack and its editor open.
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

## Next (not in this change)

A second change adds «Ціни з сайтів»: a reader of the supplier site, the «Оновити» button in the grey line and «Оновити ціни»
in «Налаштування», one toast «Оновлено ціни: N» with «Повернути», adding new products to «Довідник», and setting `Gone`.

How the second change matches a site variant to a pack: by `(SourceUrl, Quantity)`. The site and the product URL identify
the product, not the size, and editing the quantity by hand makes the pack the owner's own (rule 3), so a pack that still
has a source always has the site's quantity. No extra column and no migration are needed.
