# Ingredient picker and form: photo cards

Status: direction approved by the owner (2026-12-07), not implemented yet. The recipe screen stays as in v4, except
tablet landscape, which gets photo tiles: see [`v4-recipe-landscape.md`](v4-recipe-landscape.md).

Mockup: Claude Design canvas «Soap and Soul Mobile App», page «Soap and Soul v4 Picker»
(https://claude.ai/artifact/EjBQycYcqsuvRK6GbFMU1i#page-Soap-and-Soul-v4-Picker). The variants that led to it are on
the page «Soap and Soul v4 Ingredients» (those variants were for the recipe screen, which the owner decided not to change).

## Scope

Only two places change:

- the ingredient picker sheet (tabs «В наявності» / «Довідник», search);
- the new/edit ingredient form.

On the phone and in tablet portrait, the recipe screen and its slot rows, including the ± steppers, stay as in v4.

## Picker: one card, three widths

The markup is the same at every width. Only CSS changes the arrangement (same breakpoints as the app: 720 px, 1024 px).

- Card: photo, name (at most 2 lines), meta «5,80 грн / г · типово 1 г», a check badge on the photo, and a separate
  pencil button for editing. A tap on the card toggles selection (`aria-pressed`). The pencil does not select.
- Phone (< 720 px): bottom sheet with rows. Photo 64 px (was 48 px), pencil 44 px. About 6 rows fit instead of 8.
- Tablet portrait (≥ 720 px): centred dialog with the full height, up to 1180 px wide. A grid of cards
  (`repeat(auto-fill, minmax(156px, 1fr))`, so 4 per row) with a square photo on top.
- Tablet landscape (≥ 1024 px): the same grid, 6 per row.
- Tabs and search sit in one row on a tablet and stack on a phone.
- Footer, at every width: thumbnails of the selected items, «Обрано: N» with their short names, and the primary
  «Готово». If a selected item is not in stock, the footer says so in `--color-warn`: «Немає вдома: … — буде в «Купити»».
- In «Довідник», the few items in stock are marked «В наявності». There is no «Немає в наявності» line (review §5.3).
- «Новий: <категорія>» stays at the end of the list, as in v4.

## Form: the photo first

- The photo is the first field. On a phone it is a full-width 2:1 band. On a tablet it is the left column (240 px in
  portrait, 300 px in landscape, square) with the fields on the right, and the dialog is 760 or 900 px wide.
- «Камера» and «Галерея» sit on the photo. With a photo, a «×» in its corner removes it.
- The empty state says «Сфотографуйте баночку · Фото стане обкладинкою у виборі».
- The fields are the same as in v4 (name, unit, typical portion, purchase, availability, price hint, actions).
  The availability wording follows review §5.4: «В наявності» | «Немає».
- Cost on a phone: the form is about 150 px longer, so «Додати» needs a scroll.

## Open questions

- Tags derived from the catalog to filter the picker, e.g. colour for pigments, and material, size and theme for molds.
  See the analysis in the conversation of 2026-12-07; nothing is decided yet.
