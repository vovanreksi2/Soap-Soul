# Ingredient picker and form: photo cards

Status: direction approved by the owner (2026-12-07), implemented; the picker took the look of «Комора» on 2026-12-19 (below). The recipe screen keeps v4 on the phone and in tablet portrait;
tablet landscape gets photo tiles: see [`v4-recipe-landscape.md`](v4-recipe-landscape.md). The picker and the form
change at every width.

Mockup: Claude Design canvas «Soap and Soul Mobile App», page «Soap and Soul v4 Picker»
(https://claude.ai/artifact/EjBQycYcqsuvRK6GbFMU1i#page-Soap-and-Soul-v4-Picker). The variants that led to it are on
the page «Soap and Soul v4 Ingredients» (they were for the recipe screen; the owner kept phone and tablet portrait as
in v4 and chose «A+» for tablet landscape).

## Scope

Only two places change:

- the ingredient picker sheet (groups, search);
- the new/edit ingredient form.

Below 1024 px the recipe screen and its slot rows, including the ± steppers, stay as in v4.

## Picker: the look of «Комора» (19 Dec 2026)

The owner's decision (it replaces the 2026-12-07 sizes, the 64 px photo and the square tiles, the tabs «В наявності» / «Довідник»
and the round stock icon). The picker and «Комора» are **one set of components** (`IngredientGroup`, `IngredientRow`, `StockPills`, the `pf-*`
markup and CSS); they differ only in content. See [`ingredients-screen.md`](ingredients-screen.md) «H».

- **Groups**, with the count in the header, as in «Комора» but in the picker's order: «В наявності», «Треба замовити», «Можна замовити»
  (`Stock.Of`; the order is the one array `PickerSheet.GroupOrder`). A group with no row is not drawn. «Можна замовити» shows 60 and «Показати ще»
  adds 60 more; the other groups show everything. A selected ingredient is always shown, even beyond the page, and one that was selected when the list was drawn stays when it is unticked (until the query changes).
  An ingredient created while the picker is open is placed in the group it is in, once.
- **Rows below 720 px, tiles from 720 px**, the same markup: a 48 px thumb (tiles: photo 4:3), the name (at most 2 lines on a tile), the meta
  «5,80 грн / г · порція 1 г» (molds and bottles keep their capacity-based meta; a category whose amount is typed by hand, `AmountByHand`, has no «· порція …»), the pencil «Редагувати», the stock pill. The dialog from
  720 px is up to 1180 px wide and full height: 4 columns at 820 px, 5 from 1100 px.
- **Selection**: the row's stretched `<button role="checkbox">` (`aria-checked` as a string) covers the whole row, photo included; Space and Enter
  toggle it. A selected row has the soft gradient and an accent edge, and a check badge on the photo (not colour alone). The pencil and the
  pill sit above it as siblings and do not select. Never nest buttons. No zoom in the picker; the recipe screen's slots keep theirs.
- **The stock pill** is the one of «Комора» («Закінчилось», «Куплено», «Треба замовити», «Прибрати» on a «Треба замовити» row) and goes through
  `IngredientActions.SetStockAsync`: a toast («Куплено: Лаванда») with «Повернути». Marking never changes the selection. A row stays in the group
  it was shown in until the search changes or the picker is opened again; the headers count the new states.
- **Search** is «Комора»'s (the shared `SearchField`; Escape clears it first, then closes the sheet; placeholder «Пошук за назвою», «Очистити пошук», fuzzy like `FuzzyMatcher`); the limit resets when the query changes.
  Nothing found: «Нічого не знайдено за «…».»; an empty category: «У цій категорії порожньо.»
- **Data**: the picker keeps working on the whole category already loaded in `CatalogState` (the recipe screen needs it for selection and cost,
  and a mark, a save or a delete reach the row through that one copy). The groups and the 60 are cut in memory. «Комора»'s server paging is bound
  to its page state (`PagedIds` and the reconcile), so it is not reused: sharing it would mean a second fetch of what is in memory.
- **«Новий інгредієнт»** is the first entry of the list, above the groups: a dashed full-width row at every width (a group's grid cell would
  have put it in a group; the card-sized dashed tile of 2026-12-12 is gone).
- Footer, outside the scroll area, at every width: thumbnails of the items selected in this category, «Обрано: N» (this category only) with
  their names (truncated), and the primary «Готово». If a selected item is not in stock, the footer says so in `--color-warn`:
  «Немає в наявності: <назви>.»
- Long lists: no virtualization; photos use `loading="lazy"`.

## Form: the photo first

- The photo is the first field. On a phone it is a full-width 2:1 band. On a tablet it is the left column (240 px in
  portrait, 300 px in landscape, square) with the fields on the right, and the dialog is 760 or 900 px wide.
- «Камера» and «Галерея» sit on the photo; «Камера» only on touch screens (hidden on `(pointer: fine)`). With a photo,
  a «×» in its corner clears it; it is saved with «Зберегти» (the stored file stays). The recipe photo keeps its
  camera/gallery chooser.
- The empty state says «Сфотографуйте інгредієнт», with «Фото стане обкладинкою у виборі» on a smaller second line.
- The fields are the same as today (name, unit, typical portion, «Використань однієї форми», packs («Фасовка», see `packs.md`), availability,
  price hint, actions). For molds and bottles the capacity replaces the typical portion; for the candle wax, dyes, fragrance and decor (`AmountByHand`) the portion field is hidden (the amount is typed in each recipe). The availability wording
  has three states: «Треба замовити» | «В наявності» | «Можна замовити» («Немає» is no longer a form option; it stays only for the recipe's stock line, see `vocabulary.md`).
- Cost on a phone: the form is about 150 px longer, so «Додати» needs a scroll.

## Tag filters (decided 19 Dec 2026, issue #42)

The owner's decision: the picker can be narrowed by tags that are **derived** from what an ingredient already stores. No model field, no migration.

- **Colour** for the dyes only («Барвник» in every line that has one), from the stored
  `Color`: the palette names, «Свій колір» (a valid `#RRGGBB` outside the palette) and «Без кольору» (none, or not passing `Palette.IsValid`).
  Bases, wax, extracts and decor are drawn with a colour but get no colour chips (owner's decision on PR #89).
- **Material** for molds, from the name (`силікон|еліт` → «Силікон», `пластик` → «Пластик», `дерев` → «Дерево», the rest «Інший»; silicone is first, so «Силіконова пластина» is silicone, and «пластин» is no rule: a plate is a shape, not a material; stems at the start of a word, first rule wins;
  the 1 897 seeded molds give 1 143 silicone, 643 plastic, 3 wood and 108 other). **Size** for molds, from the capacity: «До 50 г», «50–100 г», «100–150 г», «Від 150 г» (built from one list of bounds; a value on a bound belongs to the band above;
  a mold with no capacity, or a zero one, has no size).
- **Which filters a category has is its data** (`CategoryDefinition.TagFilters`, set only on the dyes and the mold); the page never names a category or a line.
  The rules are `Domain/Catalog/IngredientTags.cs` (regexes with a match timeout, as `NameColors`).
- **Chips** sit under the search, in the `.pf-chips` look of «Комора», one row per filter; a row shows only the tags some ingredient of the category has (and a chosen one), and
  not at all when there is only one. No row labels: «Колір» is reserved for the picture colour, so a row is named only for assistive technology («Відтінок», «Матеріал», «Розмір»).
  A chosen chip shows the check, as in «Комора». Any chosen chip of a row matches (OR), the rows combine (AND), no chip chosen in a row means no filter. The chips combine with the search and send the paging back to the first page; a chip does not move the rows between groups (only a new search does, as for a mark).
  The tags are computed once per ingredient object (and the present tags once per change of the list), not on every key.
  An ingredient picked for the recipe stays in the list under the chips (not under the search), so the list agrees with the footer.
  A category with no filters has no chips. Names are rendered as text; a colour is used only after `Palette.IsValid` (the chip dot is the palette's own constant, checked with `Palette.IsValid` before it goes into `style`).
- **Later**: the theme of a mold («Новий рік», «Тварини») is not derived yet; it needs a stored tag or a larger rule set, and is a separate decision.

## In the code

- `Components/PickerSheet`: the look and the components of «Комора» (`IngredientGroup`, `IngredientRow`, `StockPills`, `pf-*` in `app.css`; the sections above). Groups «В наявності», «Треба замовити», «Можна замовити» (`GroupOrder`, the one array), search like «Комора»'s, «Можна замовити» 60 + «Показати ще» and a selected item beyond the page always shown; it works on the loaded category in `CatalogState`, not on the server paging. The row's stretched `role="checkbox"` button toggles (photo included); the only other buttons are the pencil «Редагувати» and the pill, which goes through `IngredientActions.SetStockAsync` (toast, «Повернути») and never changes the selection. A row keeps its group until the search changes (`_placed`; a new ingredient is placed once in `OnParametersSet`); an item selected at open stays shown when unticked (`_pinned`); Escape clears the search first (`Sheet.OnEscape`); `RecipePage` listens to `CatalogState.Changed`. Tag filters (docs/design/v4-picker.md, #42): `CategoryDefinition.TagFilters` (plain data, set only on the dyes: colour, and the mold: material and size; a base or wax is drawn with a colour but has no colour chips) says which `.pf-chips` rows sit under the search; the tags are derived by `Domain/Catalog/IngredientTags.cs` (colour from the stored `Color` after `Palette.IsValid`: palette name, «Свій колір», «Без кольору»; material from the name by `WordStems` regexes with a match timeout, silicone before plastic, no «пластин» rule; size from the capacity bands 50/100/150 («До 50 г» … «Від 150 г»), the bound belongs to the band above, no capacity no size; tags cached per ingredient object), no model field and no migration. A row lists only the tags the category has (hidden at one tag); any chip of a row matches, rows combine, the search combines, a chip change resets the 60 of the paging and does not move rows between groups (only a new search does), a picked ingredient stays listed under the chips. Rows have no visible label (`aria-label` «Відтінок», «Матеріал», «Розмір»; «Колір» is the picture colour). Never name a category or line in the page: a new filter is a `TagFilter` value and its rule.
