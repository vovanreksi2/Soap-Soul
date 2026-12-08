# Soap & Soul v4: UX review before implementation

Scope: `docs/design/soap-and-soul-v4.html` (markup, CSS, `renderVals()`), compared with the v3 prototype and with the
running app (sample data). Screenshots are named by file below. The prototype shots are in `proto-shots/` and the
app shots in `app-shots/`, both in the review scratchpad. Screen sizes: phone 390×844, tablet portrait 800×1280,
tablet landscape 1280×800.

Status: the stage 1 review, written before implementation and kept as it was. The vocabulary (§4) and the owner's decisions (§7) still hold. Later
work replaced some of it:

- Toasts sit at the bottom: bottom-left from 720 px, above the footer on the brewing page (not top-right, §6).
- The ingredient picker is a grid of photo cards in a wide dialog, and the ingredient form puts the photo first
  ([`v4-picker.md`](v4-picker.md)); the 560 px dialog in §6 still holds for the other sheets.
- From 1024 px the recipe screen's ingredients are photo tiles ([`v4-recipe-landscape.md`](v4-recipe-landscape.md)).
- The app has the lavender → rose look (`app.css`, last section; [`v4-renewal.md`](../changes/v4-renewal.md)).

The prototype's side notes follow §5.10 since the Hallmark audit fixes, and it says «Купити» and «Немає в наявності».
It still keeps two pieces of v4's wording: the «Перевірений» tag and «Бракує: …». The vocabulary wins. The
screenshots named below were in the review's scratchpad and are not in the repo.

## 1. Summary

v4 fits the two scenarios well: the full-screen brewing checklist and the "variant of a recipe" flow are the most
valuable additions. But it adds parallel concepts one non-technical user doesn't need: two stock flags, a status that
changes both automatically and by hand, three ways to start from an existing recipe, «⋯» next to the swipe, and
near-synonyms («Немає» / «Закінчилось» / «Бракує» / «Лише в довіднику»; «Є» / «Ще є»; «Дублювати» / «Новий рецепт на
основі цього»). Build brewing, batch history, the shopping list and undo-delete, but with one stock flag, an automatic
«Чернетка» tag only, swipe kept on cards (no «⋯» there), one compact secondary «Зварити» per card, and one vocabulary
that drops about 15 strings. Fix first: the phone list header overflows; cards are twice as tall as today; a batch is
lost if recording fails, and an accidental record can't be undone; brewing progress is lost on exit or back; the mold
is treated as a consumable; toasts cover controls on the phone.

## 2. Feature verdicts

| # | v4 change | Verdict | Reason |
|---|---|---|---|
| 1 | Brewing mode «Зварити» (full screen) | Keep with changes | The core of scenario 1. Fix failure handling, resume and the mold row (§5.8). |
| 2 | «Скільки штук» stepper in brewing, default = last count | Keep | Batch size belongs to a brewing session, not to the recipe (c). |
| 3 | Batch totals (weight, cost) | Keep | Replaces the batch line of today's cost bar. |
| 4 | Big per-batch amounts + «84 г × 6» hint | Keep | Readable at arm's length on the tablet. |
| 5 | «додано» checkboxes + progress | Keep with changes | Keep progress across exit and back; the mold is not a checklist row. |
| 6 | «Закінчилось / Ще є» on each brewing row | Keep with changes | Uses the one flag. Constant label «Закінчилось», cart icon, no toast, not shown for molds. |
| 7 | "Missing stock" alert box at the top of brewing | Cut | The rows already say «Немає в наявності». |
| 8 | «Партію зварено» records a batch | Keep with changes | Undo in the toast; the screen stays open if saving fails. |
| 9 | Wake lock + «Екран не згасне» label | Keep the behaviour, cut the label | The label truncates the title on phone and asks for no action. |
| 10 | Status «Чернетка / Перевірений» | Keep with changes | Automatic only; show only «Чернетка» (b). |
| 11 | Manual status pill on the recipe screen | Cut | A label that is secretly a toggle; conflicts with the automatic rule (decision 2). |
| 12 | Batch history line (card + recipe) | Keep with changes | Same phrase on both screens; drop «усього партій». |
| 13 | Shopping list «Купити» | Keep with changes | A checklist built from one flag; sections derived from the draft status (a). |
| 14 | `ranOut` flag next to `inStock` | Cut | Always set and cleared together with `!inStock`; it carries no extra information (a). |
| 15 | «Новий рецепт» chooser sheet (from scratch / based on) | Cut | Adds a tap to the typical path and its recipe list has no search (decision 3). |
| 16 | «Дублювати» → «Новий рецепт на основі цього» | Keep with changes | The behaviour is right; use one short name, «Варіант» (d). |
| 17 | Cards with «⋯» + «Зварити» instead of swipe | Cut «⋯», keep a compact «Зварити» | The owner keeps the swipe; v4 doubles the card height (h). |
| 18 | Delete without confirmation + «Повернути» | Keep (recipes only) | Already two deliberate steps, plus undo (e). |
| 19 | Default sort «Нещодавні» | Keep with changes | Count creation time too; cycle through 3 sorts, not 4 (f). |
| 20 | «Немає: …» on cards, out-of-stock items marked in slots | Keep with changes | One warning style from a token, not the accent colour. |
| 21 | Recipe screen: «⋯» instead of the trash icon | Keep | There is no swipe on this screen; add «Скасувати» to the menu. |
| 22 | Cost bar: «Зварити» + «Бракує: …» instead of the batch stepper | Keep with changes | «Бракує» → «Не обрано: …». |
| 23 | Picker without the in-stock toggle | Keep | Stock is set by the form and by «Купити». Also drop the «Немає в наявності» line on «Довідник» rows. |
| 24 | Ingredient form «Наявність: В наявності / Лише в довіднику» | Keep with changes | «Лише в довіднику» → «Немає». |
| 25 | Voice hint without «партія» | Keep with changes | Also remove `batchSize` from the draft contract; keep «опис» in the hint. |

## 3. Answers

**a) `ranOut` vs `!inStock`: one flag.** In v4 `ranOut` is only ever set together with `inStock = false`
(`toggleRanOut`) and cleared together with `inStock = true` (`bought`, «Ще є»). It has two effects: it splits the
shopping list into groups, and it hides ran-out items from the brewing alert. For the user, «Закінчилось» and
«Немає в наявності» are the same fact: "I don't have it". With two flags, the form shows «Лише в довіднику» for a
box she bought last month and used up.

Recommendation: keep only `InStock`.
- In brewing, «Закінчилось» sets `InStock = false`.
- In the shopping list, «Куплено» sets `InStock = true`.
- The form shows the same flag.

The **shopping list** shows ingredients (both lines) with `InStock = false` that are used in at least one recipe.
Sort it by line, then by slot order. Show the names of the recipes that use each ingredient. When there is something
in both sections, split it into two sections derived from data the app already has:
- «Для рецептів»: used by at least one non-draft recipe. Ran-out items land here.
- «Лише для чернеток»: used only by drafts.

The «Купити» badge counts only the first section. That way, trying ideas with «Довідник» items doesn't inflate it.
No new column is needed.

**b) «Перевірений»: automatic only.** Setting it automatically on the first batch treats "brewed once" as "approved".
The manual pill adds a second way to change the same thing, and `finishBrew` silently overrides it on the next brew.
Recommendation:
- Store `IsDraft`. It is true for new recipes and variants, and false for every existing recipe at migration.
- The first recorded batch clears it; undoing that batch restores it.
- Show only the «Чернетка» tag, on the card and next to the recipe title, and make it non-interactive. Drop
  «Перевірений» and its pill. Normal is the default and needs no badge.
- If a test batch fails, she edits the recipe and brews again, or deletes the variant.
- If the owner still wants a manual switch, put «Позначити як чернетку» in «⋯», not as a pill (decision 2).

**c) Batch size moved into brewing: agree.** The recipe screen becomes about the recipe (cost per piece), and the
number of pieces is chosen when brewing. Keep the existing `BatchSize` column with a new meaning: the default for the
next brew. Each recorded batch updates it, and today's value seeds it. Don't save a count changed in brewing unless a
batch is recorded. To check the cost of N pieces: «Зварити», set N, «Вийти». With resume (§5.8), exiting is harmless.
The MCP "per batch" cost keeps using this value.

**d) Wording and behaviour of the copy.** The behaviour is right:
- the copy is a draft, with no photo and no batches;
- the copy opens immediately, with its name selected.

The wording needs one name for the concept, «варіант»:
- swipe action «Варіант» (replaces «Дублювати», same `ph-copy` icon);
- «⋯» menu «Створити варіант», subtitle «Копія-чернетка без фото й історії варіння»;
- the copy is named «… — варіант» (pre-selected, so typing replaces it);
- toast «Створено варіант».

«Новий рецепт на основі цього» is too long for a swipe button. It also clashes with «Новий рецепт», which creates an
empty recipe. The current app's swipe stays on the list, adds «(копія)» and copies the photo. Change it to match v4.

**e) Delete without confirmation + undo.** Acceptable for recipes. Both ways in (swipe → «Видалити», «⋯» →
«Видалити») already take two deliberate actions. Requirements:
- the undo button is at least 44 px and the toast stays 8 s;
- the delete is held back in a service, not the page, until the toast closes. If the app is killed in that time,
  the recipe survives, which is the safe way to fail;
- deleting from the recipe screen returns to the list and shows the toast there.

_Status: superseded. Deleting an ingredient is now a soft delete with «Повернути» and no confirmation (`v4-renewal.md`, «Undo, amounts, brewing time and labour»)._

**Ingredients keep the confirmation** (as in v4). Deleting an ingredient also removes it from every recipe, which an
undo can't cleanly restore. Make the message concrete: «Зникне з довідника і з 2 рецептів». The difference from
recipes is fine because deleting an ingredient is rare and sits behind the form's trash icon.

**f) Default sort «Нещодавні».** A good default for scenario 1. But v4 sorts by last batch only, so a variant created a
minute ago sinks to the bottom with all never-brewed recipes. Define «Нещодавні» as the newer of the last batch and
the creation time. Creation time is in the Guid v7 id, so no new column is needed. The cycle becomes «Нещодавні» →
«За назвою» → «Дешевші спершу» → back. Cut «Дорожчі спершу»: with a handful of recipes, the most expensive ones are at
the end of the cheapest-first list, and every extra state is one more tap to get back.

**g) Voice without «партія».** Fine, since batch size is no longer a recipe field. Also:
- remove `batchSize` from `RecipeDraftDto`, the JSON schema and the prompt, and drop the «Партія» review row;
- keep the description in the hint: «Назва, склад із кількістю, вага, час, опис.» v4 also dropped «кроки», but the
  server still fills «Опис».

**h) Swipe + «⋯».** The swipe stays as the only per-card menu: «Варіант» and «Видалити». Do **not** add «⋯» to cards.
The owner knows the swipe, «⋯» would duplicate both actions on every card, and in v4 it doubled the card height: the
phone shows 2.5 recipes instead of about 6 today (`proto-shots/phone-01-list.png` vs `app-shots/phone-01-list.png`).

Discoverability comes from the recipe screen's «⋯», one tap from any card. It is needed there anyway (no swipe on that
screen) and it also serves mouse users. With a trackpad or Shift+wheel the swipe actions still scroll into view. The
only visible button on a card is a compact «Зварити» (§5.1).

## 4. Vocabulary

Soap strings are shown. For perfume, see decision 1.

| UI string | Where | Replaces |
|---|---|---|
| «Зварити» | Card button (icon only on phone), cost-bar button | — |
| «Варіння» | Small heading above the recipe name in brewing | — |
| «Скільки штук» | Brewing stepper label | — |
| «Разом 504 г» · «Собівартість партії 204 грн» | Brewing totals | — |
| «Додано 2 з 5» / «Усе додано» | Brewing progress | — |
| «Ще нічого не додано» | Brewing picture title before the first tick (the same for every line) | — |
| «Основу залито» · «Додано барвник» · «Додано екстракт» · «Додано запашку» · «Додано ефірну олію» · «Пакування готове» · «Інструменти напоготові» · «Основу налито» · «Флакон на місці» · «Форма на місці» | Brewing picture title after a tick, by category of the last ticked ingredient (soap base, pigment, extract, fragrance and essential oil, packaging, tools; perfume base, bottle; mold). If that ingredient is unticked again, the title falls back to «Додано 2 з 5» | — |
| «Усе додано. Залишилось натиснути «Партію зварено»» | Brewing picture note when everything is ticked (the finish word of the line) | — |
| «Мило готове» / «Парфуми готові» · «Усе додано. Залишилось натиснути …» | Brewing picture title once everything is ticked (the finished piece shows at once) | — |
| _(removed)_ | The finished brewing screen with «Готово» / «Повернути» no longer exists: recording closes the screen and the toast offers «Повернути» | — |
| «Закінчилось» | Brewing row toggle: constant label, pressed state | «Ще є» |
| «Партію зварено» | Brewing finish button | «Готово» (side note) |
| «Партію записано: 6 шт» + «Повернути» | Toast | «… · рецепт перевірений» |
| «Вийти» | Brewing exit (the only place) | — |
| «Варили 5 дн. тому · 6 шт» («сьогодні», «вчора») | Card line 2; recipe screen under the title | «Остання партія … · усього партій: N», «Ще не варили» |
| «Чернетка» | Non-interactive tag on card and recipe title | «Перевірений» (no positive tag) |
| «Не обрано: колір, екстракт» | Under «Зварити» in the cost bar | «Бракує: …» |
| _(removed)_ «Обов’язково» · «Обов’язкові 3/5» · «Усе обов’язкове є» | Gone from the slots and the «Склад» header; «Не обрано: …» under «Зварити» stays | — |
| «В наявності» | Picker tab; ingredient form option | — |
| «Немає» | Ingredient form option (under the label «Наявність») | «Лише в довіднику» |
| «Немає в наявності» | Slot item caption; brewing row caption | «Закінчилось · у списку покупок» |
| «Немає: A, B» | Card warning line | — |
| «Довідник» | Picker tab | — |
| «Купити» (+ count) | List header button (icon only on phone); shopping sheet title | «список покупок» |
| «Куплено» | Shopping row checkbox | «Є» |
| «Для рецептів» / «Лише для чернеток» | Shopping sections | «Закінчилось» / «Потрібно для рецептів» |
| «Усе потрібне є в наявності.» | Empty shopping list | — |
| «Новий рецепт» | Floating button; default name | «З нуля», «Або на основі наявного» |
| «Варіант» | Swipe action | «Дублювати» |
| «Створити варіант» | Recipe «⋯» menu | «Новий рецепт на основі цього» |
| «… — варіант» | Name of the copy | «… (копія)» |
| «Створено варіант» | Toast | «Чернетка на основі «…»», «Рецепт продубльовано» |
| «Видалити» | Swipe, «⋯» menu, ingredient form | — |
| «Видалено: Назва» + «Повернути» | Toast (recipe or ingredient) | «„Назва“ видалено», «Рецепт видалено», «Інгредієнт видалено» |
| «Готово» | Closes sheets whose changes are already saved: picker, «Купити» | — |
| «Скасувати» | Closes without a change: ingredient form, voice, «⋯» menu, confirmation | — |
| «Додати» / «Зберегти» | Ingredient form submit (new / edit) | «Оновити» |
| «Збережено» / «Збережеться» | Recipe save indicator | Toast «Рецепт оновлено» (dropped) |
| «Нещодавні» → «За назвою» → «Дешевші спершу» | Sort chip | «Дорожчі спершу» |

Wording agreed after v4 (December 2026), applied across the app:

| UI string | Where | Replaces |
|---|---|---|
| «Барвник» | The colour category in every line (soap and candles) | «Колір» (soap) |
| «Ефірна олія» · «Ефірні олії прибрано» | Soap category and its automatic notice | «Ефірне масло», «Ефірні масла прибрано» |
| «Не знайдено в довіднику: …» | Voice draft: dictated names with no ingredient | «Немає в каталозі» |
| «Вага 1 шт» / «Об’єм 1 шт» (perfume) | Recipe header caption, brewing field (`LineDefinition.Measure`) | «Вага», no caption |
| «Час партії» | Recipe header caption, brewing field | «Час», no caption |
| «Собівартість 1 шт» · «84 г на 1 шт» · «Порція на 1 шт» · picker «порція 5 г» | Per-piece values: always «1 шт» | «Собівартість · 1 шт», «по 84 г на штуку», «Типова порція на рецепт», «типово 5 г» |
| «5 г за 24 грн» | Ingredient form «Покупка» | «5 г × 24 грн» |
| «Новий інгредієнт» / the ingredient's name, with the category under it | Picker add button, ingredient form title | «Новий: основа», «Редагувати: основа» |
| «Скасувати» · «Зберегти» | «Налаштування» (saving is an action, so not «Готово») | «Готово» |
| «Додано запашку» / «Додано ефірну олію» | Brewing picture captions | «Додано аромат» |
| «лінія» | Validation messages | «лінійка» |

Toasts follow one pattern, «Що сталося: що»: «Прибрано: Лаванда», «Замінено: Овал → Квадрат», «Видалено: Лавандове мило»,
«Видалено: Лаванда», «Збережено: Лаванда», «Додано: Лаванда», «Куплено: 2», «Партію записано: 6 шт». Exceptions that explain
a rule or need no name: «Запашки прибрано», «Фото замінено», «Створено варіант», «Додано з голосу».

Rule of thumb:
- «Немає …» always means stock.
- «Не обрано» always means an empty slot.
- «Закінчилось» is only the action in brewing.
- «Готово» never records data. «Партію зварено» and «Зберегти» do.
- «Прибрати» takes something out of a recipe; «Видалити» removes it everywhere (with «Повернути»).
- «Оновити» is only the new app version; a saved ingredient says «Збережено».
- «Довідник» is the catalog everywhere; the word «каталог» is not shown.

## 5. Findings by screen

### 5.0 Scenario check (tablet, taps)

1. **Brew an existing recipe.** Card «Зварити» → (adjust count) → ticks (optional) → «Партію зварено»: 2 taps plus
   ticks. Good. The risks are lost ticks, a lost batch on failure, and no undo; see §5.8.
2. **New recipe from scratch.** «Новий рецепт» → «З нуля» → name → for each slot «Обрати» → pick («Готово» for
   multi-pick slots): about 16 taps for the 5 required soap slots. Without the chooser sheet: 15.
   - Surprise: backing out at once leaves an empty «Новий рецепт» in the list, on top under «Нещодавні».
   - Fix: when leaving a new recipe that is still unnamed and has no ingredients, discard it.
3. **New recipe from an existing one.** v4: «Новий рецепт» → pick from an unsearchable list → rename → swap the
   fragrance: about 6 taps. Recommended: swipe → «Варіант» (or «⋯» → «Створити варіант») → same: about 6 taps, and the
   list's search and filter help find the base recipe.

### 5.1 Recipe list

- **High.** The phone header overflows: «Купити», «Мило» and «Парфуми» don't fit, and «Парфуми» is clipped
  (`proto-shots/phone-01-list.png`). Fix: below 720 px, «Купити» becomes a 44×44 icon button (cart + count badge,
  `aria-label` «Купити: 3»).
- **High.** Cards are about 210 px tall because the side column stacks «⋯» over «Зварити». Phone shows 2.5 recipes;
  landscape cards are half empty (`proto-shots/landscape-01-list.png`). Fix:
  - no «⋯»; keep the swipe container;
  - one «Зварити», `btn-secondary`, 44 px, vertically centred on the right, icon only on phone;
  - target card height of about 96 px, as today.
- **Medium.** N «Зварити» buttons in primary style compete with the primary «Новий рецепт». Fix: card button
  secondary. The floating «Новий рецепт» stays the only primary on the screen.
- **Medium.** «Зварити» also appears on recipes with no ingredients, and brewing then shows 0 rows and «Усе додано».
  Fix: hide it on empty recipes. The recipe screen already disables it.
- **Medium.** «Чернетка» and «Ще не варили» on the same card say the same thing. Fix: line 2 shows «Варили …» when
  there is a batch, otherwise the description.
- **Medium.** New recipes and variants sink to the bottom under «Нещодавні»; see (f).
- **Low.** «Немає: …» is styled `--color-accent-200`, so it reads as emphasis rather than a problem. The same applies
  to slot captions and brewing captions. Fix: one `--color-warn` defined once in `app.css`, plus `ph-warning-circle`.
  It replaces the three hard-coded `oklch(0.82 0.11 80)` values already in `app.css`.
- **Low.** Swipe «Дублювати» → «Варіант», and it opens the new variant.

### 5.2 Recipe screen

- **Medium.** The status pill is a toggle that looks like a label. It is 32 px high, right under the title, so an
  accidental tap silently flips the status, and it uses `ph-flask`, which is also the «Флакон» slot icon. Fix: remove
  it and show the non-interactive «Чернетка» tag.
- **Medium.** «Бракує: колір, екстракт» under «Зварити» reads like missing stock. Fix: «Не обрано: колір, екстракт».
- **Medium.** Controls below 44 px on the main device: item stepper buttons are 28–36 px, and the remove button (×) is
  32–40 px wide. Fix: 44 px from 720 px up; the row height already allows it.
- **Low.** The last-brew line is worded differently from the card. Fix: the same «Варили 5 дн. тому · 6 шт»; drop
  «усього партій».
- **Low.** The «⋯» sheet has no close control; on the tablet it is a centred dialog closed only by tapping outside.
  Fix: rows «Створити варіант», «Видалити», «Скасувати».
- **Low.** Out-of-stock captions («… · немає в наявності») use the accent colour. Fix: `--color-warn` (§5.1).
- **Low.** Leaving the recipe shows «Рецепт оновлено» while the indicator already says «Збережено». Fix: drop the
  toast.

### 5.3 Ingredient picker

- Keep the removal of the stock toggle. It was an unlabelled package icon (`app-shots/phone-04-picker.png`).
  The path for an item she already owns is: pick it from «Довідник» → it appears in «Купити» → tick «Куплено».
- **Low.** Every «Довідник» row gets an extra «Немає в наявності» line. Sample data has about 2,400 soap entries and
  16 in stock, so this is noise the tab name already covers. Fix: no stock line in the picker.
- **Low.** «Новий: форма» wraps into two large lines in the prototype (`proto-shots/phone-06-picker.png`). This is
  only the prototype's CSS; the app renders it on one line.

### 5.4 Ingredient form

- **Medium.** «Лише в довіднику» is wrong for an ingredient she bought and used up. Fix: segmented control
  «В наявності» | «Немає» (`app-shots/phone-05-ingredient-form.png`).
- **Low.** «Оновити» → «Зберегти», to match «Збережено».
- **Low.** The delete confirmation should name its effect: «Зникне з довідника і з 2 рецептів».

### 5.5 «Новий рецепт» sheet (only if the owner keeps it, decision 3)

- **Medium.** It adds a tap to the typical path. In the v2 design chat the owner said «З нуля» is the usual case.
  The list of recipes has no search. «Порожній склад, заповнюєте слоти по черзі» uses the word «слоти», which the UI
  never shows. If the sheet stays:
  - subtitle «Порожній рецепт»;
  - a search field when there are more than 6 recipes;
  - the same «Варіант» wording as elsewhere.

### 5.6 «⋯» menu

- **Medium.** The labels are long and inconsistent. Fix: «Створити варіант» (subtitle «Копія-чернетка без фото й
  історії варіння»), «Видалити» (no subtitle: the toast explains undo), «Скасувати». The menu exists only on the
  recipe screen.

### 5.7 Shopping list «Купити»

- **Medium.** The two groups come from two flags. Fix: derived sections, see (a).
- **Medium.** «Є» is a one-letter button, and the row disappears at once with no undo. Fix:
  - rows are checkboxes that look like the brewing rows, labelled «Куплено»;
  - ticking sets `InStock = true`;
  - ticked rows stay until the sheet closes, so unticking is the undo;
  - the whole row (at least 60 px) is the target.
- **Low.** «у 2 рец.» → the recipe names («Лавандове мило, Ромашка для малюків»). This also tells apart «Основа» and
  «Запашка», which exist in both lines.
- **Low.** Hint: «Інгредієнти з ваших рецептів, яких немає в наявності. Позначте куплене — воно повернеться в
  наявність.»

### 5.8 Brewing mode

- **High.** «Партію зварено» closes the screen immediately. If saving fails (workshop Wi-Fi), the batch is lost. Fix:
  keep the screen open with a spinner on the button. On error, show «Не вдалося записати партію» and leave the button
  ready to retry.
- **High.** The count and ticks are lost on «Вийти», on the Android back gesture, or on reload. Fix:
  - keep the brewing session for each recipe in memory and in `localStorage` until a batch is recorded (status: done, 12 h);
  - «Зварити» resumes it;
  - give brewing its own URL so that back returns to where she came from.
- **Medium.** «Партію зварено» is enabled at 0 of 4 and is a big target. An accidental tap records a batch and changes
  the status and the sort order, with no way back. Fix: «Повернути» in the toast, as for delete.
- **Medium.** The mold is shown as a consumable: «6 шт», a «додано» checkbox and «Закінчилось». It is reusable
  (amortized). Fix: show it in the count band («Форма: Прямокутник 84 г · по 84 г на штуку»), not in the checklist,
  and never offer «Закінчилось» for amortized categories. Bottles stay in the list because they are consumed.
- **Medium.** The «Закінчилось» ↔ «Ще є» button swaps its label and icon (a battery) when pressed. With `aria-pressed`
  it is announced as «Ще є, pressed». Fix: constant label «Закінчилось» with `ph-shopping-cart` (the «Купити» icon),
  the pressed state in the accent colour, and the row caption «Немає в наявності».
- **Medium.** The «… — у списку покупок» toast covers «Вийти» and the title on phone
  (`proto-shots/phone-08-brew-progress.png`). Fix: no toast; the row shows the state.
- **Low.** The «Немає в наявності: … Перевірте, чи вистачить.» box repeats what the rows say. Fix: remove it; rows of
  out-of-stock items carry the caption from the start.
- **Low.** «Екран не згасне» truncates the recipe name on phone («Кавовий бр…», `proto-shots/phone-07-brew.png`).
  Fix: drop the label; keep the wake lock and request it again when the page becomes visible.
- **Low.** In landscape the two-column grid reads across the rows (Форма | Основа, then Запашка | Пакування), not down
  the recipe order (`proto-shots/landscape-07-brew.png`). Fix: one column, at most about 880 px wide, rows about 68 px.
  7 rows fit in the 800 px height.
- **Low.** «Вийти» is 44 px. Make it 56 px, like the stepper, for gloved hands.
- Keep: the 56 px stepper, the 76 px rows, the whole row toggling, and ml shown under the drops.

### 5.9 Toasts

- **Medium.** The undo button is 32 px high and toasts with undo last 6 s. Fix: 44 px and 8 s.
- **Medium.** On phone, toasts at the top cover the header and brewing's «Вийти». Fix: below 720 px, show toasts at
  the bottom, above the floating button, cost bar or brewing footer, where the thumb reaches «Повернути». From 720 px they sit bottom-left.
- **Low.** Drop toasts that repeat what is already visible: «Рецепт оновлено» on leaving, the ran-out toast, and the
  «Є» toast. Keep delete and batch (both with undo), «Створено варіант», selection notices («Запашки прибрано») and
  errors.

### 5.10 Inconsistencies in the prototype itself (fix in the prototype)

- The side notes don't match the screens: «Готово» записує партію vs the button «Партію зварено»; «Дублювати й
  видалити — у меню «⋯»» vs «Новий рецепт на основі цього»; «екран не гасне» vs «Екран не згасне»; «у списку
  покупок» vs the list named «Купити».
- Dead code left over from v3: `toggleStock`, `.pick .stock`, `.badge-tested`, the `.batch` and `.swipe*` styles.
  Note that the swipe styles are exactly what the app keeps.
- The «Купити» count covers both lines, but rows show only a category («Запашка · у 1 рец.»), so a row doesn't say
  which line it belongs to. The recipe names fix this (§5.7).

## 6. Responsive notes

**Phone (< 720 px)**
- «Купити» is an icon button in the header. The «Зварити» card button is icon only; the swipe is unchanged.
- Toasts appear at the bottom.
- Brewing uses one column, as v4 already does:
  - the «Закінчилось» column is 72 px, icon above the label;
  - ingredient names wrap to at most 2 lines;
  - no wake-lock label.
- Sheets stay bottom sheets.

**Tablet portrait (800×1280)**
- Two-column card grid. Compact cards fit about twice as many recipes per screen as v4's cards.
- Sheets are centred dialogs (560 px). The recipe screen is one column with «Зварити» on the right of the cost bar.
- Brewing uses one column; rows can be 84 px.

**Tablet landscape (1280×800, the main device)**
- Three-column card grid. The recipe screen keeps its two columns.
- Brewing uses one centred column (at most about 880 px) under a one-line band: count, totals and the mold. The footer
  spans the full width.
- Top-right toasts must not cover the brewing band; offset them below it. (Replaced: toasts sit at the bottom.)
- Every touch target is at least 44 px. The slot steppers (36–40 px today) are the main offenders.

## 7. Decisions for the owner

1. **The verb for perfumes.** «Зварити / Варили / Партію зварено» is wrong for perfume: with the prototype's sample
   data, the «Нічний жасмин» card reads «Варили 9 дн. тому · 4 шт». The options:
   - **(A, recommended)** one set of words per line, kept next to the existing per-line label and icon in `Categories`:
     - soap: «Зварити», «Варіння», «Варили», «Партію зварено»;
     - perfume: «Змішати», «Змішування», «Змішували», «Партію змішано».
   - **(B)** one neutral set for both lines: «Зробити», «Робили», «Партію зроблено». Simpler, but flat for soap,
     the main line.
2. **A manual draft switch?** Recommendation: no. «Чернетка» clears on the first recorded batch, and undoing that
   batch restores it. If you want a manual switch anyway, put it in «⋯» as «Позначити як чернетку», never as a pill
   under the title.
3. **Keep the «Новий рецепт» chooser sheet?** Recommendation: cut it. «Новий рецепт» then creates an empty recipe
   with one tap (the typical case, per your v2 answer). Variants come from swipe → «Варіант» and from recipe «⋯» →
   «Створити варіант», where the list's search and filter help find the base recipe.
