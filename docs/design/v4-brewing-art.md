# Brewing picture: the product draws itself

Status: direction approved by the owner, stages 1 (engine, soap and perfume) and 2 (candles, the jar) implemented. Stage 3
adds the ingredient colour.

Mockup: Claude Design canvas «Soap and Soul Mobile App», page «Soap and Soul v4 Brewing», exported byte for byte (LF
endings) to [`soap-and-soul-v4-brewing.html`](soap-and-soul-v4-brewing.html). Like the other prototype it loads
`support.js` and `_ds/` from beside it. Where the prototype and the app differ, this note and the vocabulary in
[`v4-ux-review.md`](v4-ux-review.md) §4 win.

## What it is

On the brewing screen the progress bar is replaced by a picture of the product being made. Every ticked ingredient adds
its layer. The text «Додано N з M» / «Усе додано» stays, as plain text. A caption beside the picture names the last
step («Основу залито»).

## Roles

Each ingredient category declares an **art role** and a **caption** (in `Domain/Catalog/Categories.cs`). The picture
never looks at the line, only at roles and at the line's **shape**.

| Role | Meaning | Soap | Perfume | Candles |
|---|---|---|---|---|
| Vessel | the mold, bottle or container | Mold | Bottle | Container |
| Wick | the wick standing in the container | | | Wick |
| Fill | the base that fills the vessel | SoapBase | PerfumeBase | Wax |
| Tint | colour | Pigment | | Dye |
| Scent | wisps; on the bottle also a tint | Fragrance, EssentialOil | Fragrance | Fragrance |
| Inclusion | specks in the fill | Extract | | |
| Decor | dried flowers on the surface of the fill | | | Decor |
| Wrap | packaging | Packaging | | Packaging |
| None | nothing is drawn | Tools | | |

The order of `ArtRole` sets the order of the `data-on` tokens; the order of the elements in each SVG decides the stacking.

## Shapes

`ArtShape` is declared per line: `Mold` (soap), `Bottle` (perfume) and `Jar` (candles). A shape implies how its
layers are drawn and what happens when the batch is finished: the mold releases the bar (the tray fades, the bar lifts,
sparkles), the bottle gets its cap (and sparkles), the jar lights its flame. There is no separate finish setting.
Soap's two swirls are the first two marks of the Tint layer.

## The jar and candles

The «Свічки» line (slug `candle`, icon `ph-fire`, base Wax, capacity in grams: «Вага свічки (г)») is appended after soap and
perfume, so the enum order equals the order of `Categories.Lines`. Categories in order: Container (Vessel, Single, HasCapacity,
Required), Wick (Required), Wax (Fill, Single, Required), Dye (Tint), Fragrance (Scent, Required; «Зазвичай 6–10 % від ваги
воску» is a hint only, there is no rule), Decor, Packaging (Wrap, Required). Words: «Виготовити», «Виготовлення»,
«Виготовляли», «Партію виготовлено», finished «Свічка готова».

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
- **Open question for the owner:** the container capacity sets both the candle weight and the wax amount, and the required
  fragrance (grams) goes on top: 170 g of wax plus 14 g of fragrance in a 170 g container, so «Разом» understates what is
  poured. This matches soap (the mold sets the base, drops go on top). The rules are unchanged; a fragrance share or a wax
  correction would be a separate decision.

## Order independence

What is drawn depends on **which** items are ticked, never on the order. One mark per ticked item, in plan order.
Colour without a base is a drop at the bottom of the vessel; inclusions without a base are a pile at the bottom. A
vessel that is reused (the soap mold, which is not on the checklist) is there from the start; a vessel that is
consumed (the bottle) appears when ticked, and until then a dashed outline shows where it goes. The caption comes from
the last ticked item; if it is unticked again, it falls back to the count.

## Finish

«Партію зварено» / «Партію змішано» / «Партію виготовлено» records the batch as before (idempotent PUT). The screen then **stays open** with
the finished piece (every layer of the recipe, not only the ticked ones), the title «Мило готове» / «Парфуми готові» / «Свічка готова»
and the note «Партію записано: N шт». The footer offers:

- «Готово»: closes the screen and shows the toast «Партію записано: N шт» with «Повернути». «Вийти» does the same.
  Back shows the same toast once. A batch recorded after the user already left shows the toast at once.
- «Повернути»: takes the batch back and returns to the ticked session.

While recording and while finished, the ticks and the stepper are disabled; right after the footer swaps its buttons are disabled for a moment, so a double tap cannot hit the new one; «Готово» does nothing while «Повернути» is in flight (if the undo succeeds there is no toast, if it fails the batch is still recorded and the toast shows) (changing the count would put a wrong number in the toast);
«Закінчилось» stays usable.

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
3. Ingredient colour: a palette of about 12 colours in the ingredient form; colours reach the picture only through a
   strict format check.
