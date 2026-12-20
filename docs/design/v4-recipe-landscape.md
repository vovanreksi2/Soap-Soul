# Recipe screen, tablet landscape: photo tiles

Status: direction approved by the owner (2026-12-07), implemented.

Mockup: Claude Design canvas «Soap and Soul Mobile App», page «Soap and Soul v4 Ingredients», variant «A+»
(https://claude.ai/artifact/EjBQycYcqsuvRK6GbFMU1i#page-Soap-and-Soul-v4-Ingredients). Choose «Альбом» at the top of
the page; with «Портрет» the same frame shows the v4 screen unchanged. The other variants on that page (B–E, the
phone/tablet scheme, the ± button study) are the options that were considered. The page «Soap and Soul v4» carries
«A+» and the phone/tablet scheme too; [`soap-and-soul-v4.html`](soap-and-soul-v4.html) is its export.

## Scope

Only the layout from 1024 px viewport width changes (not orientation: a desktop window counts), where the recipe
screen already splits into `.recipe-info` | `.recipe-parts`. Below 1024 px, so phone and tablet portrait, the recipe
screen stays exactly as in v4.

The left column (`.recipe-info`: photo, title, status, metrics, last batch, description) does not change.

One markup, CSS only: the same DOM serves every width, so focus, typed values and open sheets survive rotation.

## Layout

- The left column stays in place. Only the ingredients column (`.recipe-parts`) scrolls, so the page itself never
  scrolls. At 1280 × 800 in the installed app the left column fits with a short description; a long description grows
  it (and a browser tab or an on-screen keyboard leaves less height). If it does not fit, it scrolls on its own.
- The «Склад» heading with the required-slots dots scrolls with the tiles.
- Rotation: the app turns live. Open sheets, the picker tab and search, inline edits and a typed amount are kept;
  the ingredient scroll position resets (the scrolling element changes between `.recipe-scroll` and `.recipe-parts`).

## Ingredients: one grid of photo tiles

- One grid in slot order (`Categories.SlotOrder`, the same order as the rows below 1024 px): the required categories in
  line order, with the members of a «one of» group among them (soap: mold, base, colour, fragrance, essential oil,
  packaging; once one aroma is chosen it keeps its place and the other becomes a «Додати за бажанням» chip below 1024 px (at 1024 px and wider that row is hidden, so the other aroma is reached only through the always-shown «+ Запашка» / «+ Ефірна олія» chips); perfume:
  bottle, base, fragrance), then the optional
  categories that hold something, in the order their first item was added, so a new one lands at the end; a second item
  of a category stays with its category. `repeat(auto-fill, minmax(164px, 1fr))`, gap 12 px, so 4 tiles per row at 1280 px.
- No category headings above the tiles. The category is recognised from the photo; an item without a photo shows
  the category icon, and tapping that placeholder opens the picker for its category.
- Tile: photo 4 : 3 on top, name (at most 2 lines), cost per piece, and the amount stepper with 48 × 48 px buttons.
  An item of a `HasCapacity` category (mold, bottle) shows a locked pill
  instead of the stepper.
- Photo corners: «Немає» (`--color-warn`) top left when out of stock, «×» (remove, hit area at least 44 px) top
  right, and for `Single` categories only (mold, bottle, base) a swap badge (`ph-arrows-clockwise`, visual 36 px, hit
  area at least 44 px) bottom right. Other categories have no badge.
- A tap on the photo opens the photo viewer, as the row thumbnail does today (same on phone and tablet; the slots keep
  «Збільшити фото» after the UI polish of Dec 2026, which took it out of the picker only). A tap on the
  name area opens the picker for that category (`OpenPicker`). The badge is a separate button that also opens the
  picker; never nest buttons. The picker keeps today's semantics: choosing in a `Single` category replaces the item
  and closes it (`SingleInCategoryRule`).
- An empty required category, and each member of a «one of» group nothing fills yet, is a dashed tile with the category icon, its name and «Обрати» («Обов’язково» was removed).
  This is the only place where a category name appears in the grid.
- Below the grid, «Додати»: always one «+ <Категорія>» chip per non-`Single` category of the line, even when that
  category also shows a dashed tile, so the row does not jump (soap: colour, extract, fragrance, essential oil,
  packaging, consumables; perfume: «+ Запашка» and «+ Витратні матеріали»). A chip that would replace something (essential oil ↔ fragrance)
  no longer carries a swap mark (⇄ means «Замінити» on `Single` slots only; the «Запашки прибрано» toast explains the replacement). The v4 «Додати за бажанням» row is the same below 1024 px. These
  replace the «Ще …» buttons of the v4 slots.

## Considered and not chosen

- Showing the swap affordance as a caret after the name, or as a «Замінити» bar on the photo. The badge was chosen
  because it is on every tile and covers the least of the photo; the bar repeats a word on every tile.
- Category headings or captions above or on the tiles (variants A, C, D on the canvas): the owner found them noisy.
- Collapsing the left column into a strip (variant C): the left column stays as in v4.
