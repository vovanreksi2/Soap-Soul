# UI vocabulary

The words the app shows. Every change that adds or edits a visible string — code, design canvas, prototype, MCP or voice
output a person reads — uses these words. Check this file before writing a string; if a concept is missing, add it here in
the same change.

Authority: this file wins over `v4-ux-review.md` §4 (the history of how the words were chosen) and over the wording in the
design prototypes (`soap-and-soul-v4*.html`), which keep some old words. Designers changing the Claude Design canvas use
these words too.

Section «Retired words» is checked by `VocabularyTests` (Domain tests): a retired word in `src/` fails the build.

## One word per concept

| Concept | Word | Not |
|---|---|---|
| A thing a recipe is made of | «Інгредієнт» | — |
| The supplier catalog / all known ingredients | «Довідник» | «каталог» |
| Has it at home | «В наявності» (form option, group header in «Комора» and in the picker) | «Є», «Є в наявності» |
| Doesn't have it at home | «Немає», «Немає в наявності», «Немає: A, B» | «Закінчилось · у списку покупок», «Бракує» |
| Has to be ordered (an explicit state, the pantry's first group) / the rest of the catalog | «Треба замовити» / «Можна замовити» | «Купити», «Немає» (that is only the recipe's stock line) |
| The pantry: what is at home and what to order (a screen opened from the recipe list's bottom bar, `/pantry`; its badge is the number of ingredients in «Треба замовити») | «Комора»; «Комора: 3» (`aria-label` of the bar button with its badge) | «Купити», «список покупок» |
| An empty slot of a recipe | «Не обрано: …» | «Бракує: …» |
| A recipe needs one of several categories (a «one of» group: soap's fragrance or essential oil; a candle's container or mold) | «або» between the labels: «Не обрано: основа, запашка або ефірна олія», «Не обрано: ємність або форма»; MCP «Запашка або ефірна олія». While neither is chosen both are empty slots; once one is, the other is a «Додати за бажанням» chip below 1024 px (in landscape that row is hidden; the other aroma is reached through the «+ Запашка» / «+ Ефірна олія» chips) | — |
| Categories that cannot be combined in one recipe (soap's fragrances and essential oils; a candle's container and mold) | Picking one removes the other: «Запашки прибрано» / «Ефірні олії прибрано», or «Замінено: Склянка → Форма» for a single item; the save error is «Запашки й ефірні олії не поєднуються.», ««Ємність» і «Форма» не поєднуються.» | — |
| A recipe never made | «Чернетка» (tag on the list card); on the recipe screen the last-batch line reads «Чернетка до першої партії» | «Перевірений» (no positive tag) |
| A copy of a recipe | «Дублювати» (recipe «⋯» menu, the card's swipe action), «… — копія» | «Варіант», «Створити варіант», «… — варіант», «(копія)» |
| A new blank recipe | «Новий рецепт» (the label of the list's «+ Новий рецепт» button, the blank recipe's name) | — |
| One piece | «1 шт»: «Собівартість 1 шт», «Вага 1 шт», «Порція на 1 шт», «84 г на 1 шт» | «на штуку», «на рецепт», «· 1 шт» |
| A batch | «партія»: «Час партії», «Собівартість партії», «Партію записано» | — |
| What is used up in a batch whatever the count: gloves, a mask, a syringe (one category in every line, optional) | «Витратні матеріали»; the amount is «на партію» («2 пар» over «на партію» on the brewing checklist, «Порція на партію» in the form); its cost is shared by the pieces of the batch | «Інструменти», «Розхідні матеріали», «на одну штуку» |
| What else goes into a bar of soap, counted in pieces: a luffa (soap only, optional, several) | «Додаткові матеріали»; hint «Люфа… Можна кілька.»; the brewing picture's caption is «Додаткові матеріали на місці» | — |
| A pair (gloves) | «пар» is the unit label after any number and everywhere, like «шт» (it is never declined: «2 пар», «Ціна за пар»); the brewing picture's caption is «Витратні матеріали напоготові» | «пари», «пара» |
| Colour ingredients (every line) | «Барвник» | «Колір» (that word is only the picture colour: «Колір на картинці») |
| Essential oils | «Ефірна олія», «Ефірні олії» | «Ефірне масло» |
| Fragrance oils | «Запашка», «Запашки» | «аромат» |
| Soap / perfume / candles | «лінія» (only in messages and as the line switch's `aria-label` «Лінія»; the switch shows the line names Свічки, Мило, Парфуми) | «лінійка» |
| The size an ingredient is sold in (quantity + price); the chosen one is what is bought and what the cost uses | «Фасовка», «Додати фасовку», «Прибрати фасовку»; the dashed tile shows «+» with the caption «Додати» | «Покупка», «Упаковка» («Пакування» is a category) |
| A supplier site | «сайт»: «aromasoap.com.ua · оновлено вчора», «немає на сайті» | «магазин» |
| Reading new prices and products from the supplier sites | «Ціни з сайтів» (section of «Налаштування», one row per site: «aromasoap.com.ua» / «оновлено 5 дн. тому»), «Оновити ціни», «Оновити» (grey line, `aria-label` «Оновити ціни з сайту») | «Синхронізувати», «Оновити каталог» |
| Hourly rate | «Ставка за годину, грн» in «Налаштування» | — |
| A new ingredient from the pantry | visible «Новий», `aria-label` «Новий інгредієнт» | «Новий: …» |
| All lines / all categories | «Усі» (first in the line switch, `aria-label` «Лінія», and first chip, group `aria-label` «Категорії») | «Всі» |
| Searching the pantry | placeholder «Пошук за назвою», `aria-label` «Пошук», «✕» `aria-label` «Очистити пошук» | — |
| How many ingredients the pantry lists | «1 інгредієнт», «3 інгредієнти», «5 інгредієнтів», «2 412 інгредієнтів»; while searching «Знайдено 2 з 5» (X is every group together, N the whole list of the chosen line and categories without the search) | — |
| The pantry shows nothing | search found nothing: «Нічого не знайдено за «лаван».»; one category chosen with nothing: «У цій категорії порожньо.»; several: «У цих категоріях порожньо.»; the pantry itself empty: «У коморі порожньо.»; not loaded: «Не вдалося завантажити інгредієнти.» on the screen, the toast of a page or a filter that failed: «Не вдалося завантажити інгредієнти» (no full stop, as every toast) | «нічого немає» |
| The three groups of the pantry (headers with the count, in this order; the picker uses the same names in the order «В наявності», «Треба замовити», «Можна замовити») | «Треба замовити · 3», «В наявності · 28», «Можна замовити · 2 370» | «Немає · потрібно для рецептів», «З довідника» |
| The stock button of a pantry or picker row: a pill with its text as the name (no icon-only button, no `aria-pressed`) | «Закінчилось» (in stock), «Куплено» (to order), «Треба замовити» (orderable); «Прибрати» next to «Куплено» | — |
| The form's «Наявність» options (in this order) | «Треба замовити», «В наявності», «Можна замовити» | — |
| Choosing the category of a new ingredient (when the chips leave more than one) | sheet «Оберіть категорію.», the categories (a shared one names its lines), «Скасувати» | — |
| The picker finds nothing / holds nothing | «Нічого не знайдено за «лаван».» (the same as «Комора»), «У цій категорії порожньо.» | «Шукати в довіднику» |
| A missing ingredient in the picker | «Немає в наявності: A, B.» (the footer; the rows are in «В наявності» / «Треба замовити» / «Можна замовити» groups) | «Що купити, покаже «Комора».» |
| Tag filters of the picker (chips under the search, one row per filter, no visible row label; the `aria-label` of a row is «Відтінок», «Матеріал» or «Розмір», never «Колір»; the tags are derived from the colour, the name and the capacity of the ingredient) | colour: the palette names («Білий» … «Коричневий»), «Свій колір» (a valid colour outside the palette), «Без кольору»; material of a mold: «Пластик», «Силікон», «Дерево», «Інший»; size of a mold: «До 50 г», «50–100 г», «100–150 г», «Від 150 г» (a value on a bound belongs to the band above); nothing found because of the chips: «Нічого не знайдено.» (it does not blame the search; when the search alone finds nothing: «Нічого не знайдено за «…».») | «Колір» (that word is only the picture colour), «Тег», «Інше» |
| Searching the recipe list | placeholder «Пошук за назвою чи описом», `aria-label` «Пошук», «✕» `aria-label` «Очистити пошук» | — |
| How many recipes the list holds | «1 рецепт», «3 рецепти», «5 рецептів»; while searching «Знайдено 2 з 5» | — |
| The list shows nothing | no recipes yet: «Рецептів ще немає. Створіть перший!»; a search found nothing: «Нічого не знайдено за «лаван». Спробуйте коротше слово.» | — |
| The order of the recipe list | one button «Сортування: Нещодавні» → «Сортування: За назвою» → «Сортування: Дешевші спершу» | — |
| Closing the ingredient form with unsaved changes | «Зберегти зміни?», «Ви змінили інгредієнт. Якщо не зберегти, зміни зникнуть.», «Не зберігати», «Зберегти» | — |

## Per-line words

Never hard-code them: they come from `Categories.Lines` (`LineWords`, `Measure`, `CapacityLabel`).

| | Свічки | Мило | Парфуми |
|---|---|---|---|
| Make button | «Виготовити» | «Зварити» | «Змішати» |
| Brewing heading | «Виготовлення» | «Варіння» | «Змішування» |
| Last batch | «Виготовляли …» | «Варили 5 дн. тому · 6 шт» | «Змішували …» |
| Finish button | «Партію виготовлено» | «Партію зварено» | «Партію змішано» |
| Finished picture | «Свічка готова» | «Мило готове» | «Парфуми готові» |
| Recipe measure | — (a candle has no weight, decision 18) | «Вага 1 шт» (г) | «Об’єм 1 шт» (мл) |
| Capacity field of the vessel (ingredient form) | «Місткість (г)» (container and mold; it sets only the wax: «Віск підлаштується під її/його об’єм.») | «Вага мила (г)» | «Об’єм флакона (мл)» |

Lines, in display order: Свічки, Мило, Парфуми. Categories, in order: candles — Ємність або Форма (key `CandleMold`, an alternative to the container), Ґніт, Віск, Барвник, Запашка,
Пакування, Витратні матеріали (no «Декор» since #80); soap — Форма, Основа, Барвник, Екстракт, Запашка, Ефірна олія, Додаткові матеріали, Пакування, Витратні матеріали; perfume — Флакон, Основа, Запашка, Витратні матеріали.
Inside a sentence the label is lower case («Ще барвник», «Не обрано: екстракт»).

## Actions

| Word | Means | Used for |
|---|---|---|
| «Обрати» | open the picker for an empty slot | empty slot |
| «Дублювати» | copy a recipe as a draft («… — копія», without photo and history) | recipe «⋯» menu, the card's swipe action |
| «Редагувати» | open the ingredient form; never «Редагувати: …» | the pencil on a picker row or tile |
| «Збільшити фото» | open the photo viewer | the photo of a filled slot on the recipe screen (not the picker: there a tap on the card, photo included, picks it) |
| «Сортування: …» | switch to the next order of the list | the sort button of the recipe list |
| «Замінити» (⇄) | swap the single item of a category | mold, base, bottle, container, wax |
| «Прибрати» (×) | take out of a set; the ingredient stays | recipe items, a photo in the form, «Прибрати фасовку» (a form edit saved with «Зберегти»; `ph-x`, not the trash), the «Треба замовити» row's text pill «Прибрати» (to «Можна замовити», toast «Прибрано: Лаванда») |
| «Видалити» | remove everywhere, with «Повернути» | recipe, ingredient |
| «Додати» | put something new in | ingredient form (new), voice draft, «Додати фасовку» |
| «Зберегти» | write changes that are not auto-saved | ingredient form (existing), «Налаштування» |
| «Скасувати» | close without a change | forms, voice, menus |
| «Не зберігати» | close the ingredient form and drop its changes | «Зберегти зміни?» |
| «Готово» | close a sheet whose changes are already saved; never records data | picker, amount panel |
| «Повернути» | undo the action in the toast | every undo toast |
| «Оновити» | load the new app version | «Доступна нова версія» |
| «Оновити ціни», «Оновити» | read the prices (and new products) from the supplier sites; the owner's exception to the line above, «Оновити» in the grey line only next to a site | «Налаштування» (all sites), the grey line of a pack (this ingredient) |
| «Закінчилось» | mark out of stock, which means «Треба замовити» (toast «Закінчилось: Лаванда» with «Повернути») | the pill of an «В наявності» row or tile (pantry and picker), brewing row |
| «Куплено» | mark bought (toast «Куплено: Лаванда» with «Повернути») | the pill of a «Треба замовити» row or tile |
| «Треба замовити» | put on the list to order (toast «Треба замовити: Лаванда» with «Повернути») | the pill of a «Можна замовити» row or tile |
| «Партію …» (per line) | record a batch and close brewing | brewing finish |
| «Вийти» | leave brewing without recording | brewing only |

## Rules of thumb

- «Немає …» is only about stock (not «Немає в довіднику», not «Немає з’єднання» in new strings). The one exception, by the owner's decision: a pack no longer sold on its site says «немає на сайті».
- «Не обрано» is only an empty slot.
- «Готово» never records data. «Зберегти» and «Партію …» do.
- «Прибрати» is taking out of a set (a recipe, the form's packs, «Треба замовити»); the ingredient stays. «Видалити» is everywhere.
- «Оновити» is the app («Доступна нова версія») and, by the owner's decision, prices from the sites («Оновити ціни», «Оновити» in the grey line); a saved ingredient says «Збережено».
- «Довідник» everywhere; the word «каталог» is not shown.
- Per-piece values say «1 шт»; per-batch values say «партія».

## Toasts

One pattern, «Що сталося: що»:
«Прибрано: Лаванда», «Замінено: Овал → Квадрат», «Видалено: Лавандове мило», «Збережено: Лаванда», «Додано: Лаванда»,
«Куплено: Лаванда», «Закінчилось: Лаванда», «Треба замовити: Лаванда», «Партію записано: 6 шт», «Оновлено ціни: 37» (the number of ingredients whose packs changed or were added),
«Не знайдено в довіднику: …».
Exceptions that explain a rule or need no name: «Запашки прибрано» / «Ефірні олії прибрано», «Фото замінено»,
«Створено копію», «Додано з голосу», «Ціни без змін». Errors: «Не вдалося …» («Не вдалося зберегти», «Не вдалося видалити», «Не вдалося створити копію»,
«Не вдалося оновити: aromasoap.com.ua» when a site fails, «Не вдалося оновити ціни» when our own server cannot be reached or ingredients kept changing under the refresh;
a failed undo of a refresh, or one that restored nothing because everything was saved or used since, says
«Не вдалося повернути ціни», as «Не вдалося повернути рецепт» and «Не вдалося повернути інгредієнт»).
Every toast of an action that removes, replaces or overwrites offers «Повернути».

## Numbers and units

- Units: «г», «мл», «крап», «шт», «пар» (gloves; the label is «пар» after any number, never «пари»), «грн», «хв», «кг», «л»; drops are «крап» (1 мл = 20 крап).
- Decimal comma, thin grouping: always through `Domain/Text/Formatting` («5,5», «1,2 кг»).
- Prices: unit price «4,80 грн / г», piece price «37 грн / шт», purchase «5 г за 24 грн». A pack tile shows «50 мл» over «1 290 грн»; a pantry row's meta is «Мило · 10 мл за 120 грн» (the line only while «Усі» are shown; a category shared by lines lists them «Свічки, Мило»).
- Batch amounts: «200 г × 6», approximate values with «≈».
- Dates: «сьогодні», «вчора», «5 дн. тому».

## Style

- Sentence case; short; no exclamation marks in new strings.
- Ask with the polite imperative: «Вкажіть назву.», «Сфотографуйте інгредієнт».
- Typographic characters: apostrophe ’ (об’єм), guillemets «» for names of buttons and items, ellipsis …, dash —, minus −.
- Field labels are nouns («Назва», «Фасовка», «Наявність»), button labels are verbs.

## Retired words

Never shown in the app. Each «…» below is checked as a substring of `src/` code by `VocabularyTests`.

<!-- retired:start -->
- «Ефірне масло», «Ефірні масла» → «Ефірна олія», «Ефірні олії»
- «каталог», «Каталог» → «Довідник»
- «лінійк», «Лінійк» → «лінія»
- «Покупка», «покупк» → «Фасовка»
- «Типова порція» → «Порція на 1 шт»
- «на штуку» → «на 1 шт»
- «Інгредієнт оновлено», «Інгредієнт видалено» → «Збережено: …», «Видалено: …»
- «Позначено куплене» → «Куплено: Лаванда»
- «Додано аромат» → «Додано запашку», «Додано ефірну олію»
- «Бракує» → «Не обрано» (slot) or «Немає» (stock)
- «Перевірений» → no tag
- «список покупок», «Купити» → «Комора»
- «Варіант», «варіант», «(копія)» → «Дублювати», «… — копія»
- «Є в наявності» → «В наявності»
- «Рецепт оновлено» → no toast
- «Ще є» → «Закінчилось»
- «Лише в довіднику» → «Немає»
- «Новий: », «Редагувати: » → «Новий інгредієнт», the ingredient's name
- «з іншої лінії», «не належить до цієї лінії» → «не підходить для цієї лінії» (an ingredient whose category the recipe's line does not use)
- «Спершу немає», «З довідника», «ні в коморі», «Що купити, покаже» → the three groups «Треба замовити», «В наявності», «Можна замовити» (no sort button, no «З довідника»)
- «Інструмент», «інструмент», «Розхідні матеріали» → «Витратні матеріали»
- «пари» → «пар» (the unit label; it is never declined)
- «Вага свічки» → «Місткість (г)» (the candle container's and mold's capacity; a candle has no weight)
<!-- retired:end -->
