# Recipe screen, tablet landscape: photo tiles

Status: direction approved by the owner (2026-12-07), not implemented yet.

Mockup: Claude Design canvas «Soap and Soul Mobile App», page «Soap and Soul v4 Ingredients», variant «A+»
(https://claude.ai/artifact/EjBQycYcqsuvRK6GbFMU1i#page-Soap-and-Soul-v4-Ingredients). Choose «Альбом» at the top of
the page; with «Портрет» the same frame shows the v4 screen unchanged. The other variants on that page (B–E, the
phone/tablet scheme, the ± button study) are the options that were considered.

## Scope

Only tablet landscape changes: the layout from 1024 px, where the recipe screen already splits into
`.recipe-info` | `.recipe-parts`. Below 1024 px, so phone and tablet portrait, the recipe screen stays as in v4.

The left column (`.recipe-info`: photo, title, status, metrics, last batch, description) does not change.

## Layout

- The left column stays in place. Only the ingredients column (`.recipe-parts`) scrolls, so the page itself does not
  scroll. The left column must fit the height above the cost bar, which it does at 1280 × 800.
- The «Склад» heading with the required-slots dots stays at the top of the ingredients column.

## Ingredients: one grid of photo tiles

- One grid in slot order (mold, base, colour, extract, fragrance or essential oil, packaging, tools):
  `repeat(auto-fill, minmax(164px, 1fr))`, gap 12 px, so 4 tiles per row at 1280 px.
- No category headings above the tiles (no «Форма», «Основа», «Колір»…). The category is recognised from the photo.
- Tile: photo 4 : 3 on top, name (at most 2 lines), cost per piece, and the amount stepper with 48 × 48 px buttons.
  A fixed amount (the mold) shows the locked pill instead of the stepper.
- Photo corners: «Немає» (`--color-warn`) top left when out of stock, «×» (remove) top right, and a swap badge
  (`ph-arrows-clockwise`, 36 px) bottom right. The badge is what shows that the ingredient can be changed.
- A tap on the photo opens the picker for that category, as a tap on the row does in v4 (`OpenPicker`). The picker is
  where an ingredient is replaced or edited (see `v4-picker.md`).
- An empty required category is a dashed tile with the category icon and «<Категорія> · Обов’язково · обрати».
  This is the only place where a category name appears in the grid.
- Below the grid, «Додати»: one chip per category that takes more than one item («+ Колір», «+ Екстракт»,
  «+ Запашка», «+ Ефірне масло», «+ Пакування», «+ Інструменти»), with the swap mark on a chip that would
  replace something (essential oil ↔ fragrance), as in the v4 «Додати за бажанням» row. These replace the
  «Ще …» buttons of the v4 slots.

## Considered and not chosen

- Showing the swap affordance as a caret after the name, or as a «Замінити» bar on the photo. The badge was chosen
  because it is on every tile and covers the least of the photo; the bar repeats a word on every tile.
- Category headings or captions above or on the tiles (variants A, C, D on the canvas): the owner found them noisy.
- Collapsing the left column into a strip (variant C): the left column stays as in v4.
