# Brewing picture: the product draws itself

Status: direction approved by the owner, stages 1 (engine, soap and perfume) and 2 (candles, the jar) implemented. Stage 3
(the ingredient colour) is implemented too (see `docs/changes/v4-renewal.md`, «Brewing picture, stage 3»).

Mockup: Claude Design canvas «Soap and Soul Mobile App», page «Soap and Soul v4 Brewing», exported byte for byte (LF
endings) to [`soap-and-soul-v4-brewing.html`](soap-and-soul-v4-brewing.html). Like the other prototype it loads
`support.js` and `_ds/` from beside it. Where the prototype and the app differ, this note and the vocabulary in
[`vocabulary.md`](vocabulary.md) win.

## What it is

On the brewing screen the progress bar is replaced by a picture of the product being made. Every ticked ingredient adds
its layer. The text «Додано N з M» / «Усе додано» stays, as plain text. A caption beside the picture names the last
step («Основу залито»).

## Roles

Each ingredient category declares an **art role** and a **caption** (in `Domain/Catalog/Categories.cs`). The picture
never looks at the line, only at roles and at the line's **shape**.

| Role | Meaning | Soap | Perfume | Candles |
|---|---|---|---|---|
| Vessel | the mold, bottle, container or candle mold | Mold | Bottle | Container, CandleMold |
| Wick | the wick standing in the container | | | Wick |
| Fill | the base that fills the vessel | SoapBase | PerfumeBase | Wax |
| Tint | colour | Pigment | | Dye |
| Scent | wisps; on the bottle also a tint | Fragrance, EssentialOil | Fragrance | CandleFragrance |
| Inclusion | specks in the fill | Extract | | |
| Decor | dried flowers on the surface of the fill | | | Decor |
| Wrap | packaging | Packaging | | Packaging |
| None | nothing is drawn | AdditionalMaterials, Tools | Tools | Tools |

The order of `ArtRole` sets the order of the `data-on` tokens; the order of the elements in each SVG decides the stacking.

## Colour

An ingredient can carry a colour, which the picture uses instead of its neutral default. Only categories whose art role is
drawn with colour have one: **Fill, Tint, Inclusion, Decor** (`Palette.UsesColor`), that is SoapBase, Pigment, Extract,
PerfumeBase, Wax, Dye and Decor. Scent, Vessel, Wick, Wrap and None never do (a perfume's fragrance tint keeps its default).

- **Format**: `IngredientDto.Color` is `#RRGGBB`, stored upper case, `null` = «Без кольору». `Palette.IsValid` is the one
  check: length 7, a leading `#`, six ASCII hex digits, nothing else (no regular expression: `\d` matches other scripts'
  digits and `$` accepts a trailing newline). Any well-formed colour is valid, not only the palette's; the validator rejects a
  malformed one and a colour on a category without one.
- **Palette**: 12 soft colours (`Palette.Colors`, Ukrainian names). The ingredient form shows them as round swatches
  («Колір на картинці», «Без кольору» first); a saved colour outside the palette is one more selected swatch, «Свій колір».
- **In the picture**: `BrewArt.For` puts a colour in `ArtLayer.Colors` only when it passes `Palette.IsValid`.
  `BrewPicture` re-checks and sets custom properties on its root `style`: `--art-fill` (first Fill with a colour),
  `--art-tint-1` / `--art-tint-2` (the first two Tint marks; soap's two swirls), `--art-speck` (first Inclusion),
  `--art-tint` (the first Tint with a colour: the jar's single tint area), `--art-petal-1`, `--art-petal-2` and `--art-bud`
  (first Decor). They override the default tokens of the same name,
  so an ingredient without a colour looks as before. Colours appear with the layer, i.e. when ticked.
- **Never** put a colour in a `style` attribute (or `MarkupString`) without `Palette.IsValid`; the swatches do the same.
- **Catalog**: `aromasoap.json` has `color` for SoapBase, Pigment and Extract entries, from a keyword map in
  `Api/Sites/NameColors.cs` (it also colours products added by a price refresh; the JSON is frozen). Catalog rows are inserted without the API
  validator, so `CatalogSeedTests` checks that every catalog colour is valid, in the palette and on a colour category.
  New catalog entries are inserted with their colour. Rows that already exist get it from the `IngredientColor` migration
  itself (a frozen list of ids and colours in `Data/Migrations/IngredientColorBackfill.cs`, applied by both providers' migration),
  so the fill is atomic with the column, however the database is migrated; later catalog changes reach only new entries.
  After that a null colour is the user's choice and stays.
- **MCP**: `create_ingredient` and `update_ingredient` take `color`; on update, omitted keeps it and `"none"` clears it.
- **Old clients**: an installed app that has not reloaded yet does not know `Color`; saving an ingredient from it drops the
  colour (`Mapping.Apply` copies the whole document); for a catalog row this clears a colour the migration filled, for good.
  Accepted: the app asks the service worker for updates and offers
  «Оновити».

## Shapes

`ArtShape` is declared per line: `Mold` (soap), `Bottle` (perfume) and `Jar` (candles). A shape implies how its
layers are drawn and what happens when the batch is finished: the mold releases the bar (the tray fades, the bar lifts,
sparkles), the bottle gets its cap (and sparkles), the jar lights its flame. There is no separate finish setting.
Soap's two swirls are the first two marks of the Tint layer.

## The jar and candles

The «Свічки» line (slug `candle`, icon `ph-fire`, base Wax, capacity in grams: «Вага свічки (г)») was appended after soap and
perfume in the `CosmeticLine` enum; since the UI polish (Dec 2026) it is shown first (`Categories.Lines`: candles, soap, perfume). Categories in order: Container (Vessel, Single, HasCapacity),
CandleMold («Форма», Vessel, Single, HasCapacity, Amortized; one of Container/CandleMold is needed and they exclude each other), Wick (Required), Wax (Fill, Single, Required), Dye (Tint), CandleFragrance (key `CandleFragrance`, label «Запашка», Scent, Required; «Зазвичай 6–10 % від ваги
воску» is a hint only, there is no rule), Decor, Packaging (Wrap, Required), Tools («Витратні матеріали», None, per batch). Words: «Виготовити», «Виготовлення»,
«Виготовляли», «Партію виготовлено», finished «Свічка готова».

- The candle mold is amortized (100 uses, like the soap mold): it is reusable, not on the checklist, and the jar is drawn as for a container (a mold silhouette would be a new visual pattern, a separate design task). Its capacity sets the weight and the wax like the container's.
- The container is **not** amortized: one glass or tin is used per candle, so it is on the checklist and the jar appears
  when it is ticked (until then a dashed outline). Its capacity sets the candle weight and the wax amount through the
  existing selection rules, like the soap mold.
- The jar draws, bottom to top: the glass; the wick with its holder; the wax scaling up from the bottom, clipped to the jar;
  the dye as a tint of the wax (a drop at the bottom with no wax); the decor on the wax surface (at the bottom with no wax);
  glass highlights; the kraft label (Wrap); the scent wisps.
- **Finished:** the wax surface glows and the candle lights: a flame with a glow and a flicker (stopped by
  `prefers-reduced-motion`). All plan layers are on when finished, so the flame appears only if the recipe has a wick: no
  wick, no flame.
- Colours are named tokens scoped to `.brew-art` (wax, warm surface, wick, petals, flame, glow); ingredient colours come in
  stage 3.
- **No database migration:** enums are stored as strings (up to 32 characters), without check constraints.
- The phone header holds three lines: below 720 px only the selected line keeps its label, the others keep it as
  `aria-label`.
- MCP tool descriptions name the lines and vessels from `Categories.Lines` (`[LinesDescription]`), not «Soap or Perfume».
- Sample candles (development seed): two containers (170 and 85 g), wicks, waxes, dyes, fragrances, decor, a label; the
  recipes «Лавандова свічка у склянці» (two batches) and «Медова жерстянка» (a draft).
- Out of scope: a fragrance-percentage rule, a supplier catalog for candles.
- **Owner decision (#41): later, with percentages:** the container capacity sets both the candle weight and the wax amount, and the required
  fragrance (grams) goes on top: 170 g of wax plus 14 g of fragrance in a 170 g container, so «Разом» understates what is
  poured. This matches soap (the mold sets the base, drops go on top). The rules are unchanged; a fragrance share or a wax
  correction would be a separate decision (`docs/changes/ingredients-rework.md`, decision 16).

## Order independence

What is drawn depends on **which** items are ticked, never on the order. One mark per ticked item, in plan order.
Colour without a base is a drop at the bottom of the vessel; inclusions without a base are a pile at the bottom. A
vessel that is reused (the soap mold, which is not on the checklist) is there from the start; a vessel that is
consumed (the bottle) appears when ticked, and until then a dashed outline shows where it goes. The caption comes from
the last ticked item; if it is unticked again, it falls back to the count.

## Finish

_Changed (see `docs/changes/v4-renewal.md`, «Undo, amounts, brewing time and labour»)._ There is no finished screen. The picture shows the
finished piece (every layer of the recipe), the title «Мило готове» / «Парфуми готові» / «Свічка готова» and the candle lights as soon as
the last ingredient is ticked; unticking one returns the normal picture. «Партію зварено» / «Партію змішано» / «Партію виготовлено» records
the batch (idempotent PUT), closes the screen and shows the toast «Партію записано: N шт» with «Повернути», which removes the batch and
brings the ticked session back.

## Layout

Phone: a band above the checklist (short phones: smaller). From 720 px: a bigger band. From 1024 px: the left column
holds the picture and the count, the checklist is on the right. The SVGs are `aria-hidden`; the caption is
`aria-live="polite"`. Animations stop under `prefers-reduced-motion`.

## Not ported from the prototype

- the «Екран не згасне» chip (the wake lock stays, without a label);
- `.brew-alert` (rows already say «Немає в наявності»);
- «Ще є» with the battery icon;
- the mold on the checklist;
- `@container` queries (the app uses `@media`) and `.vivid` selectors;
- the per-line noun in the note: the note is the same for every line;
- the progress bar.

## Stages

1. Engine, soap mold and perfume bottle. No database change.
2. Candles: the «Свічки» line and the jar (container, wick, wax, dye, fragrance, decor, packaging). No database change.
3. Ingredient colour: a palette of 12 colours in the ingredient form; colours reach the picture only through a
   strict format check (see «Colour»). Adds the `Ingredient.Color` column (one migration per provider).

## In the code

- `IngredientSheet` shows the «Колір на картинці» swatches for colour categories; `BrewPicture` sets `--art-fill`, `--art-tint-1/2`, `--art-speck`
  `--art-tint` (first dye with a colour, for the jar) and the petal/bud tokens on its root only for colours that pass `Palette.IsValid`.
- Brewing page:
  `Components/BrewPicture` draws the picture: one inline SVG per `ArtShape`, switched by `data-on`/`data-finished` in CSS
  (`app.css`, «Brewing picture», which has its own named colour tokens scoped to `.brew-art`; add a shape there and in the component, not a line). The picture shows the finished piece as soon as everything is ticked (unticking returns it). «Партію …» records the
  batch (with the measured minutes whenever the timer ran, minimum 1, and the weight when everything is ticked; a typed «Час» wins), closes the screen and shows the toast «Партію записано» with «Повернути»
  (`Brewing.UndoAsync`: removes the batch, restores the recipe's time and weight, brings the ticked session back); there is no finished screen. The timer
  (starts at the first tick, paused while the screen is closed or the app hidden) and the session live in localStorage on this device.
  «Зварити» on the recipe screen flushes the editor first: brewing reads the saved recipe from `CatalogState`.
