# Line colours: audit (Dec 2026)

Task: every screen and window follows the selected line (candles, soap, perfume), not only a mark and a background wash.
Method: `ui-ux-pro-max` rules (priority 1 accessibility: contrast 4.5:1 text, 3:1 non-text; priority 6: semantic tokens,
no raw hex in components; priority 1: focus ring stays visible) applied to `app.css`, `nocturne.css` and every `.razor`
under `Pages/`, `Components/`, `Layout/`.

## Before this change

`.line-tone` (set with `Lines.HueStyle`) derives `--line-c` (oklch .80/.09), `--line-wash`, `--line-soft`, `--line-deep`,
`--line-mid`, `--line-light` from `--line-hue`. Everything else — primary buttons, selected states, bars, rules, glows,
gradient numbers, focus — is the global lavender → rose accent (`--color-accent*`, `--grad`, `--grad-soft`,
`--surface-lift`, `--edge`, `--rule-grad`, `--glow`; 138 lines of `app.css` and 27 of `nocturne.css`), identical in all three lines.

## Contrast per hue (computed, oklch → sRGB, ground `#1f2231`, surface `#232532`)

| Token | Candles 70 | Soap 200 | Perfume 330 | Rule |
|---|---|---|---|---|
| `--line-c` (.80/.09) as text/ring on ground | 8.3 | 8.7 | 8.1 | ≥ 4.5 text, ≥ 3 non-text: passes |
| `--line-c` on surface | 8.0 | 8.4 | 7.8 | passes |
| ground `#1f2231` as text on a `--line-c` fill (button label) | 8.3 | 8.7 | 8.1 | passes |
| `--line-mid` (.58/.11) on ground | 3.6 | 3.9 | 3.5 | non-text only (borders, icons); never text |
| `--line-deep` (.40/.09) on ground | 1.7 | 1.8 | 1.6 | fill only, under light text; never a line or text on dark |

So `--line-c` is safe as the accent for text, rings and fills with dark label in all three hues; `--line-mid` is limited
to borders and large icons; `--line-deep` only as a ground for light content.

## Screen / window → follows the line → does not

| Screen / window | Follows the line now | Still the global lavender → rose |
|---|---|---|
| List `/{line}` (`RecipeListPage`) | screen wash, line switch icons and ring, card tint and edge, card «Зварити», thumbs | «+ Новий рецепт» (`btn-primary`; before the follow-up, now it follows the line), search focus/edge, count and sort chips, the «Купити» count badge (`.shop-btn .count`, gradient), `.list-head h3` gradient title, swipe actions' accents; `.list-foot` itself, «Купити» and the gear are not lavender (divider and ground, `btn-secondary`) |
| Recipe `/{line}/recipes/{id}` (`RecipePage`) | screen wash, thumbs/hero photo placeholder | cost bar (rule `--rule-grad`, `.cost b` gradient number), «Зварити» button in the cost bar (`.brew-cta`, `btn-primary`), metrics (time, weight; `.metric.on` ring), slot empty tiles (dashed accent border, `.slot-empty .icon`), «+ ще» extras (`.extra`), stepper `:active`, chips selected, save indicator, «⋯» menu sheet |
| Brewing `/{line}/recipes/{id}/brew` (`BrewPage`) | screen wash | `.brew-foot` bar and its button «Партію …», progress/timer accents, ticked row (`.brew-row.done`, `.box` gradient), `.brew-count`, `.amt b` gradient numbers; the brewing picture has its own scoped colours (ingredient colours, intentionally not the line) |
| Picker sheet (`PickerSheet`) | sheet carries `line-tone` but only the `.line-tone` rules above apply: thumbs | selected card (`.pick.on` grad-soft, `.check` gradient), «Новий інгредієнт» card, tabs «В наявності»/«Довідник» (`.seg-btn.on`), footer button, search |
| Amount sheet (`AmountSheet`) | thumb only | `.btn-primary`, presets selected, ± `:active`, sheet gradient head (`.sheet`) |
| Ingredient form (`IngredientSheet`) | photo placeholder (`.form-photo`) | primary «Зберегти», pack tiles chosen/expanded, colour swatches' ring, «Оновити» icon, `.hint-box` |
| Confirm / menu sheets (`IngredientSheet` «Зберегти зміни?», `RecipePage` «Дії з рецептом», `PhotoPicker` chooser) | no `line-tone`: they know their line (`RecipePage` menu, `IngredientSheet` confirm, `PhotoPicker` chooser) but render outside `.screen`, in the overlay outlet of `MainLayout` | everything |
| Voice sheet (`VoiceSheet`) | no `line-tone`, though it has `Line` | mic button gradient (`.voice-mic .mic.on`), primary, review rows |
| Shopping sheet «Купити» (`ShoppingSheet`) | n/a: spans all lines | rows `.shop-row.on`, primary |
| Settings sheet (`SettingsSheet`) | n/a: global, not tied to a line | primary, rows |
| Toasts, update toast, photo viewer (`MainLayout` level) | n/a: app-wide, may outlive the line | `.toast i` accent, «Повернути» action |
| Boot screen | n/a: before any line | `.boot-bar` gradient |
| Focus ring | — | follows the line since the follow-up (`--focus` = the line's accent-300) |
| `--color-warn` | — | stays global (never a line colour) |

## Gap summary

- Line colour covers 12 selectors (wash, switch, card, thumbs). The 138 accent/gradient lines make every action,
  selected state, bar and sheet identical for all lines.
- `.line-tone` is missing on three sheets that know their line (Voice, confirm/menu sheets) and cannot be put on
  app-wide layers (toasts, viewer, Shopping, Settings).
- The contrast table above was measured on the plain ground only. The top of a line screen is ground + glow (up to 18%,
  `app.css` `--glow`) + the 24% line wash: there `.btn-ghost` text (`--color-accent-400`, «Рецепти», «Вийти») is about
  3.5:1 and the focus ring about 2.3:1 today, so «no contrast problem» was wrong for the current lavender too.
- For soap (hue 200) `--line-mid` and `--line-deep` lie outside sRGB (chroma limit .099 at L .58, .068 at L .40); the
  browser clamps them, so they are not usable as exact values.
- Inheritance trap: a custom property resolves `var()` where it is declared. `--grad`, `--grad-soft`, `--surface-lift`,
  `--edge`, `--lift`, `--glow`, `--rule-grad` and `--tint` are declared on `:root`, so re-pointing `--color-accent*` inside
  `.line-tone` changes nothing for them until they are declared again in the same block.
- `.brew-art` defaults (`--art-spark`, `--art-tint-1`, `--art-petal-1/2`, `--art-wisp`, `--art-bud`) read accent tokens;
  they must be pinned to the root lavender or the brewing picture would change colour with the line.
- Confirm, menu and chooser sheets know their line but render outside `.screen` (overlay outlet), so each sheet needs
  its own `line-tone`.

## Rule: no oklch mix of a line colour with an opaque neutral

Never write `color-mix(in oklch, <line colour>, var(--color-surface | --color-neutral-* | --color-bg))`. oklch interpolates
the hue, so a 16% line colour over the surface (hue 278) lands near the surface's hue and all three lines turn violet-grey
(measured: candles #3f374b h302, soap #333b4e h265, perfume #3a394d h286). Declare an oklch value at the line's own hue
instead (`--lift-from`, `--lift-to`, `--line-dim`), or mix with `transparent`. `CssGuardTests` fails on such a mix and on raw colour literals.

## Why PR #69 missed these

- (a) Card and photo tints were `color-mix(in oklch, line, opaque neutral)`, which drags the hue to the neutral's, so the lines looked alike (and candle thumbs went rose).
- (b) The focus frame went through `--focus`, deliberately pinned to the lavender by the earlier decision; it was not a hard-coded colour.
- (c) The `.metric` background already used `--surface-lift` and `.on` used `--color-accent`, so both followed the line; only the icon and the label were neutral, and the tests did not check rendered colours.
