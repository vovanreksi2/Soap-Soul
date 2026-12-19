# Client architecture

The detail behind the rules in [`CLAUDE.md`](../../CLAUDE.md) for `SoapAndSoul.Client` (Blazor WASM PWA). Rules and
calculations are in [`domain.md`](domain.md), the API in [`server.md`](server.md). Features keep their own notes in
«In the code» of their design docs: the ingredient form's packs in [`../design/packs.md`](../design/packs.md), the
picker in [`../design/v4-picker.md`](../design/v4-picker.md), «Комора» in
[`../design/ingredients-screen.md`](../design/ingredients-screen.md).

## Services

- `Services/`: `IRecipeStore`/`IIngredientStore`/`IImageStore`/`IRecipeDraftService` (HTTP implementation now; keep UI on these
  interfaces so an offline store can be added), `ToastService` (optional action such as «Повернути»), `RecipeActions`
  (new recipe, «Дублювати» (a draft copy named «… — копія», toast «Створено копію»), delete with undo, discarding an untouched new recipe; app-lifetime, so undo survives navigation),
  `Brewing` (opens the brewing page, keeps a session per recipe (localStorage, this device), records the batch, `UndoAsync` returns the restored session), `PhotoUploader` (resizes in browser),
  `ISpeechRecognizer` (Web Speech API in `js/app.js`, on-device when the browser allows).
  `AppUpdates`: the service worker (`service-worker.published.js`, registered in `js/app.js`) caches a new version and
  takes over; the app also asks it to look when it returns to the screen and hourly, since an installed PWA rarely
  reloads. Then a sticky «Доступна нова версія» toast offers «Оновити», which reloads only after
  `BeforeReload` handlers (the recipe screen's save) succeed; `Hold()` hides it while brewing. Never reload by itself.
  The manifest sets no `orientation`, so the installed app turns with the tablet.
- `Services/IngredientActions` (app-lifetime, like `RecipeActions`): «Збережено: …» with «Повернути» (the previous values), delete with «Повернути» (`CatalogState.RestoreIngredientAsync`), and the stock mark `SetStockAsync(dto, state)`: «Закінчилось: …», «Куплено: …», «Треба замовити: …» and «Прибрано: …», each with «Повернути» (the exact previous state); the recipe screen and «Комора» both use it.

## Photos and thumbnails

- `Components/PhotoPicker`: every photo input. The ingredient form uses `Inline` mode: «Камера»/«Галерея» labels on the photo
  over keyboard-focusable, visually hidden inputs. Other photo inputs ask camera (`capture="environment"`) or gallery on touch
  screens, because Android Chrome opens only the photo picker for a plain file input; that sheet renders in `MainLayout`'s `overlay` section.
- `Components/Thumb`: photo or category icon (zoom/empty taps optional). Photo URLs go only into `<img src>`, never an inline `background-image`.

## Ingredient colour

- `IngredientSheet` shows the «Колір на картинці» swatches for colour categories; `BrewPicture` sets `--art-fill`, `--art-tint-1/2`, `--art-speck`
  `--art-tint` (first dye with a colour, for the jar) and the petal/bud tokens on its root only for colours that pass `Palette.IsValid`.

## State

- `State/`: `CatalogState` (cached data per line; a list read before a local save of a recipe arrives with that recipe put back over it, so a recipe created right after a screen opened is never missing from its own screen; but one object per ingredient id: a save, delete, restore or reload of a shared ingredient reaches every loaded line that lists it, and a new one is added to every loaded line that uses its category; `SetStockAsync(dto, StockState)` retries once on 409; `ToOrderCount()` is the number of «Треба замовити» among the loaded lines, which the recipe list loads in full for the badge), `ListState` (search and sort only, there is no ingredient filter; the last line and the sort per line are kept in localStorage, the search is not; an old stored pantry sort is read and ignored), `Services/DeviceStorage` (localStorage, synchronous, never throws; keys `soapandsoul:brew:v1`, `soapandsoul:list:v1`, read before the first render), `RecipeEditor`
  (working copy + debounced auto-save + conflict handling; after a save it keeps its own fields and takes only the server-owned ones, because the server trims the name and writing that back into the field being typed in drops a space; an empty number field changes nothing). Undo toasts for edits made on the recipe screen (`×`, replacing a single item, the automatic notices, a voice draft, a replaced photo) are built from `RecipeUndo` and dismissed when the screen is left. The ingredient form asks only one question: closing it with unsaved changes (Escape, a swipe down, a tap on the scrim) asks «Зберегти зміни?» («Не зберігати» / «Зберегти»; «Скасувати» closes at once). Deleting needs no confirmation: it is a soft delete with a «Повернути» toast (`CatalogState.RestoreIngredientAsync`), and saving an existing ingredient offers «Повернути» with the previous values. `SettingsSheet` («Налаштування», the hourly rate and the section «Ціни з сайтів»: a row per site and «Оновити ціни», not tied to «Зберегти») opens from the gear in the list's bottom bar (`.list-foot`, beside «Комора»). `Services/PriceRefresh` (app-lifetime, like `RecipeActions`) starts a refresh, reloads the loaded lines (`CatalogState.ReloadLoadedAsync`) and shows one toast: «Оновлено ціни: N» with «Повернути», «Ціни без змін» or «Не вдалося оновити: сайт».

## Pages

- `Pages/`: `/{line}` list, `/{line}/recipes/{id}` recipe screen with slots, a «⋯» menu and bottom sheets (the page
  instance is reused when the id changes, e.g. after «Дублювати»: `LeaveAsync` flushes the old editor and
  discards an untouched new recipe via `RecipeActions`)
  (`VoiceSheet`: dictate → review → apply); a field edited in place gets the caret at its end through `soapAndSoul.focus`, only the fresh name of a new recipe or copy is selected; `/{line}/recipes/{id}/brew` brewing (`BrewPage`, checklist from
  `Domain/Brewing/BrewPlan`; amounts via `Formatting.BatchAmount`; wake lock via `soapAndSoul.keepAwake`).
  `Components/BrewPicture` draws the picture: one inline SVG per `ArtShape`, switched by `data-on`/`data-finished` in CSS
  (`app.css`, «Brewing picture», which has its own named colour tokens scoped to `.brew-art`; add a shape there and in the component, not a line). The picture shows the finished piece as soon as everything is ticked (unticking returns it). «Партію …» records the
  batch (with the measured minutes whenever the timer ran, minimum 1, and the weight when everything is ticked; a typed «Час» wins), closes the screen and shows the toast «Партію записано» with «Повернути»
  (`Brewing.UndoAsync`: removes the batch, restores the recipe's time and weight, brings the ticked session back); there is no finished screen. The timer
  (starts at the first tick, paused while the screen is closed or the app hidden) and the session live in localStorage on this device.
  «Зварити» on the recipe screen flushes the editor first: brewing reads the saved recipe from `CatalogState`.

## Recipe list

- Recipe list: «Рецепти» and the labelled «+ Новий рецепт» button in the title row with the line switch («Лінія», 48 px);
  search with «Очистити пошук» and the count («5 рецептів», «Знайдено 2 з 5», `Formatting.Recipes`); one
  «Сортування: …» button whose width stays fixed (hidden labels of every order); `.list-foot` with «Комора» (a link to `/pantry`, its badge is `CatalogState.ToOrderCount()`) and the
  gear. A card is one stretched button to the recipe; its bottom row holds only «Зварити»; swipe gives «Дублювати»
  and «Видалити».

## Keyboard

- Escape goes only through `Services/EscapeStack`, the one judge of the top layer: `Sheet` and `PhotoViewer` push a layer
  on init (rendering its id as `data-layer`) and pop it on dispose, and the list, recipe and brewing pages push their root
  action (clear the search; end an edit or go back; leave keeping the session). A layer's close callback gets `leftField`
  (the press first blurred a field). One document listener (`soapAndSoul.onEscape`, started by `MainLayout` after
  `AppUpdates`, and a failure to start it never stops updates) closes the top layer per press. Never add an `@onkeydown`
  for Escape. The same listener presses a sheet's `data-main="true"` button on Enter (not in a textarea or a search field)
  only if `EscapeStack.IsTop` says the sheet is on top, and closes a sheet swiped down by its `.grabber` or title only if
  it is the top layer (Escape waits while that close is pending): give every sheet's main button `data-main`. Only the
  grabber and the head's title and hint are drag handles (`touch-action: none`, grab cursor); fields and buttons in a
  sheet head keep their own behaviour.

## Layout

- Styles: `wwwroot/css/nocturne.css` (design-system tokens, don't edit casually) + `wwwroot/css/app.css`.
  Use Nocturne variables, Phosphor icons (`ph ph-*`), no hard-coded colors (`--color-warn` for problems such as
  «Немає: …», never the accent). The look is a lavender → rose gradient (last section of `app.css`): `--grad` for
  primary actions and progress, `--grad-soft` for selected states, `--surface-lift` + `--lift` for cards, `--glow` behind
  the app (the lavender is the default; a line screen or sheet re-points it to its hue, see «Line colours»); rose (`--color-rose`) is decoration only. Toasts that undo an edit made on the recipe screen are dismissed when the screen is left (an exception to «actions must not depend on the page»: their undo needs the editor); other undo toasts (recipe delete, batch, ingredient delete, the stock mark) outlive the page. Toasts sit at the bottom, clear of the header controls: above the list's bottom bar or the cost bar on phones, bottom-left from 720px (still above the list's bottom bar), above the footer on the brewing page.
  Responsive: phone layout below 720px; ≥ 720px (tablet portrait) full width, card grid, sheets as centered dialogs;
  ≥ 1024px (tablet landscape/desktop) the recipe screen splits into `.recipe-info` | `.recipe-parts` columns.

## Line colours

- Line colours: `LineDefinition.Hue` (candles 70, soap 200, perfume 330; a domain test keeps them 60° apart).
  Each line-switch button is its own `.line-tone`, so its focus ring is in its own line's colour (on purpose). `CssGuardTests` keeps app.css free of raw colour literals, rule-level `oklch(` and `color-mix` of a line colour with an opaque neutral.
  `Lines.HueStyle(line)` writes `--line-hue` (invariant culture) on an element that also has the class `line-tone`
  (list, recipe and brewing screens; `Sheet`'s `Line` parameter for every sheet of a line; `PhotoPicker`'s `Line`).
  Inside `.line-tone` the accent ramp (`--color-accent*`, lavender's lightness at the line's hue, chroma capped for
  sRGB), the rose end of the gradient (`--color-rose*`, same hue) and every look token derived from them (`--tint`,
  `--grad`, `--grad-soft`, `--surface-lift`, `--edge`, `--lift`, `--glow`, `--rule-grad`, declared in the one
  `:root, .line-tone` block of `app.css`, because `var()` resolves where a property is declared) follow the line, plus
  `--line-c`, `--line-soft`, `--line-wash` for line marks (screen wash, cards, photo placeholders, the card's
  «Зварити», the chosen line button). The focus ring follows the line too (`--focus` = the line's accent-300, declared in the `:root, .line-tone` block; fields draw it as an outline, `.metric` through `:has(input:focus-visible)`). Lifted surfaces take `--surface-lift` from `--lift-from`/`--lift-to` (oklch at the line's hue; never `color-mix(in oklch, …)` a line colour with an opaque neutral: the hue is dragged to the neutral's); `--line-dim` and `--line-edge` are the thumb ground and the line edge. Never following the line:
  `--color-warn`, and the brewing picture's default colours (`--app-*` root pins; the picture's panel behind them is a surface and follows the line). Layers with no line (the pantry's «Усі», the category chooser,
  Settings, toasts, the photo viewer, boot, not found) stay lavender. Use `--line-c` for text; `--line-mid` and
  `--line-deep` are not exact in sRGB for every hue.

## Conventions

- `InvariantGlobalization` is on: format numbers with `Domain/Text/Formatting`, sort with `UkrainianComparer`.
- Boolean ARIA states must be strings (`aria-pressed="@(on ? "true" : "false")"`): Blazor renders a `bool` attribute
  as present-and-empty or omits it.
- `index.html` must reference `_framework/blazor.webassembly.js` without fingerprint placeholders.
