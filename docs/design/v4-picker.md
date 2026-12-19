# Ingredient picker and form: photo cards

Status: direction approved by the owner (2026-12-07), implemented. The recipe screen keeps v4 on the phone and in tablet portrait;
tablet landscape gets photo tiles: see [`v4-recipe-landscape.md`](v4-recipe-landscape.md). The picker and the form
change at every width.

Mockup: Claude Design canvas «Soap and Soul Mobile App», page «Soap and Soul v4 Picker»
(https://claude.ai/artifact/EjBQycYcqsuvRK6GbFMU1i#page-Soap-and-Soul-v4-Picker). The variants that led to it are on
the page «Soap and Soul v4 Ingredients» (they were for the recipe screen; the owner kept phone and tablet portrait as
in v4 and chose «A+» for tablet landscape).

## Scope

Only two places change:

- the ingredient picker sheet (tabs «В наявності» / «Довідник», search);
- the new/edit ingredient form.

Below 1024 px the recipe screen and its slot rows, including the ± steppers, stay as in v4.

## Picker: one card, three widths

One markup at every width; CSS changes the arrangement (breakpoints 720 px and 1024 px, viewport width).

- Card: photo, name (at most 2 lines), meta «5,80 грн / г · типово 1 г», a check badge on the photo, and two icon
  buttons: the pencil «Редагувати» (opens the ingredient form) and the «В наявності» toggle (package / package-fill).
  Molds and bottles keep their capacity-based meta («84 г · … за використання»).
- The card holds a native `<button role="checkbox">` (`aria-checked` as a string) over its name and meta, stretched
  over the whole card, photo included; Space and Enter toggle it. A tap anywhere on the card, the photo too, toggles
  selection: the picker has no zoom and no magnifier (owner's decision, UI polish, Dec 2026; it used to open the photo
  viewer). The pencil and the stock toggle sit above the stretched button as its siblings and do not select. Never
  nest buttons. The recipe screen's slots keep their zoom (see [`v4-recipe-landscape.md`](v4-recipe-landscape.md)).
- Phone (< 720 px): bottom sheet with rows. Photo 64 px (was 48 px), pencil 44 px.
- From 720 px: dialog with its own sheet class, up to 1180 px wide and full height (the 760 px cap of other sheets is
  lifted). A grid of cards (`repeat(auto-fill, minmax(156px, 1fr))`) with a square photo on top: 4 per row at 800 px,
  5 at 1024 px, 6 at 1280 px.
- Tabs (at least 44 px high) and search sit in one row on a tablet and stack on a phone.
- Long lists: no virtualization. The list shows the first 60 matches and a «Показати ще» button adds the next 60.
  Search narrows the list; the limit resets when the tab or the query changes. Nobody scrolls thousands of items: they
  search or, later, filter (see open questions). Photos use `loading="lazy"`.
- Footer, outside the scroll area, at every width: thumbnails of the items selected in this category, «Обрано: N»
  (this category only) with their names (truncated), and the primary «Готово» (moved from the header). If a selected
  item is not in stock, the footer says so in `--color-warn`: «Немає в наявності: <назви>.»
- In «Довідник», the few items in stock are marked «В наявності». There is no «Немає в наявності» line (review §5.3).
- «Новий інгредієнт» is the first entry of the list, on every tab and at every width: a dashed card the size of a photo card
  in the grid from 720 px, a dashed first row on a phone (owner's decision, 2026-12-12; v4 had it at the end of the list).

## Form: the photo first

- The photo is the first field. On a phone it is a full-width 2:1 band. On a tablet it is the left column (240 px in
  portrait, 300 px in landscape, square) with the fields on the right, and the dialog is 760 or 900 px wide.
- «Камера» and «Галерея» sit on the photo; «Камера» only on touch screens (hidden on `(pointer: fine)`). With a photo,
  a «×» in its corner clears it; it is saved with «Зберегти» (the stored file stays). The recipe photo keeps its
  camera/gallery chooser.
- The empty state says «Сфотографуйте інгредієнт», with «Фото стане обкладинкою у виборі» on a smaller second line.
- The fields are the same as today (name, unit, typical portion, «Використань однієї форми», packs («Фасовка», see `packs.md`), availability,
  price hint, actions). For molds and bottles the capacity replaces the typical portion. The availability wording
  has three states: «Треба замовити» | «В наявності» | «Можна замовити» («Немає» is no longer a form option; it stays only for the recipe's stock line, see `vocabulary.md`).
- Cost on a phone: the form is about 150 px longer, so «Додати» needs a scroll.

## Open questions

- Filters (decided by the owner, #42): chips derived automatically, colour (from `Color`), material (from the names) and
  size (capacity bands); theme later. In the picker «Треба замовити» is its own group after «В наявності». The
  redesign (one list component shared with «Комора») is in
  [`ingredients-rework.md`](../changes/ingredients-rework.md), N10.
