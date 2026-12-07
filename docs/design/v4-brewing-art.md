# Brewing picture: the product draws itself

Status: direction approved by the owner, stage 1 (engine, soap and perfume) implemented. Stage 2 adds candles, stage 3
the ingredient colour.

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

| Role | Meaning | Soap | Perfume |
|---|---|---|---|
| Vessel | the mold or bottle | Mold | Bottle |
| Fill | the base that fills the vessel | SoapBase | PerfumeBase |
| Tint | colour | Pigment | |
| Scent | wisps; on the bottle also a tint | Fragrance, EssentialOil | Fragrance |
| Inclusion | specks in the fill | Extract | |
| Wrap | packaging | Packaging | |
| None | nothing is drawn | Tools | |

`Wick` and `Decor` roles come with candles in stage 2; they are not in `ArtRole` yet.

## Shapes

`ArtShape` is declared per line: `Mold` (soap) and `Bottle` (perfume); `Jar` comes in stage 2. A shape implies how its
layers are drawn and what happens when the batch is finished: the mold releases the bar (the tray fades, the bar lifts,
sparkles), the bottle gets its cap (and sparkles), the jar will light its flame. There is no separate finish setting.
Soap's two swirls are the first two marks of the Tint layer.

## Order independence

What is drawn depends on **which** items are ticked, never on the order. One mark per ticked item, in plan order.
Colour without a base is a drop at the bottom of the vessel; inclusions without a base are a pile at the bottom. A
vessel that is reused (the soap mold, which is not on the checklist) is there from the start; a vessel that is
consumed (the bottle) appears when ticked, and until then a dashed outline shows where it goes. The caption comes from
the last ticked item; if it is unticked again, it falls back to the count.

## Finish

«Партію зварено» / «Партію змішано» records the batch as before (idempotent PUT). The screen then **stays open** with
the finished piece (every layer of the recipe, not only the ticked ones), the title «Мило готове» / «Парфуми готові»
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
2. Candles: the «Свічки» line and the jar (container, wick, wax, dye, fragrance, decor, packaging).
3. Ingredient colour: a palette of about 12 colours in the ingredient form; colours reach the picture only through a
   strict format check.
