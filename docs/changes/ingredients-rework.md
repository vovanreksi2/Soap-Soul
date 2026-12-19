# Ingredients rework — requirements, decisions and gaps

The owner's specification of ingredients per line (soap, perfume, candles), compared with the code as of
`cd618ed` (main after #74 and #75). Every item below is marked **Done**, **Open** (with its issue) or **Not doing**; the
items without an issue are under [Proposed issues](#proposed-issues). It also gathers the items still open in the
earlier documents ([carried over](#to-do--carried-over-from-earlier-documents)). UI words follow
[`docs/design/vocabulary.md`](../design/vocabulary.md); new words get rows there in the change that adds them.

## Status

- **#32** (shared materials): the category decides the lines; `Line` is gone from the ingredient (details below).
- **#74** (ingredient list, backend): `GET /api/ingredients` with `line`, `category`, `stock`, `q`, `skip`, `take` and
  `X-Total-Count`; the plain line listing reads no recipes.
- **#75** (ingredient management): the «Комора» screen (`/pantry`, `/pantry/{slug}`) lists every ingredient outside
  recipes in three groups («Треба замовити», «В наявності», «Можна замовити»), with search, category chips, paging, the
  stock mark and «+ Новий»; the shopping sheet is gone.
- Still open: units and «one of» groups, vessel sizes in the recipe item, new categories, blocking brewing, the
  picker redesign (one list component for «Комора» and the picker), consumables (#35).

## Issue #32: status

Done in #32 (decision 1, «Shared materials»): every category declares the lines it is used in; an ingredient of that
category is offered in the recipes of all of them. Adjusted while building, by the owner:

- **D1**: `Ingredient.Line` (the column and the DTO field) is dropped; an ingredient belongs to its category only.
- **D2**: a PWA that is not reloaded after the deploy breaks (like #50); devices are reloaded after the deploy.
- **D3/D5**: the catalog's perfume fragrances (about 312) appear in perfume as they are: duplicates between soap and
  perfume are not merged (that is #30), and the units are unchanged (perfume fragrances stay in drops).
- **D4**: no «Розхідні матеріали» category here. The spec contradicts itself (decision 1 says masks and gloves are shared
  by all lines, the candle table says candles have their own), so consumables are deferred to #35.
- The candle «Запашка» is its own category (`CandleFragrance`, label «Запашка», grams, candles only), as the candle table says; existing
  candle `Fragrance` rows are re-keyed by the migration.
- The mapping: `Fragrance` → soap, perfume; `Packaging` → candles, soap; every other category one line.

Not done in #32 (stay open below): vessel sizes as packs (decision 2, 10), units, «one of» groups, the brewing block
(decision 4), new categories, removing `Decor`, the stock counts, percentages, the merge tool (#30). The management screen was built later, in #74/#75 (`PantryPage.razor`).

## Owner decisions

| # | Topic | Decision |
|---|---|---|
| 1 | Shared materials | Not by copying. Every **category** declares the lines it can be used in; an ingredient of that category is available in all of them (e.g. one fragrance for soap and perfume, masks and gloves for all three lines, packaging for soap and candles). Categories may be added later and their lines refined, so the mapping is data in `Categories`, not code branches. |
| 2 | Vessel sizes | A mold or container comes in sizes, and **the sizes are its packs** («Фасовка»): soap mold in grams, candle container in millilitres (e.g. 10, 15, 120 мл). Not one ingredient per size. |
| 3 | Unit choice | As now: an ingredient whose category allows two units gets one of them in the ingredient form. |
| 4 | Required categories | A recipe with a required category missing **cannot be brewed** (today it is only the «Не обрано: …» warning). |
| 5 | Percentages | Later — see [Later](#later). |
| 6 | Soap mold unit | Grams (as now: the capacity unit of soap is г). |
| 7 | Shared ingredient in another unit | Shown converted: a fragrance kept in краплі appears in мл in perfume (1 мл = 20 крап). |
| 8 | Several waxes in one container | The amounts are typed by hand; no automatic split. |
| 9 | Stock counts | Needed, but a separate large topic — see [Later](#later). |
| 10 | Vessel size in a recipe | The recipe item of a mold, bottle or container keeps the size (pack) it uses; the base amount and the cost come from it, and «Комора» is to list the sizes the recipes use, not one chosen pack per ingredient. |
| 11 | Luffa | Soap «Додаткові матеріали» only. |

## The specification, per line

### Soap

| Category | Unit | Required | Notes |
|---|---|---|---|
| Форма | г (size) | yes | the base amount follows the mold size |
| Основа | г | yes | one |
| Барвник | краплі or г | yes | several |
| Запашка | краплі or мл | one of fragrance / essential oil | several; never together with essential oil |
| Ефірна олія | краплі or мл | one of fragrance / essential oil | |
| Екстракт | мл or г | no | |
| Додаткові матеріали | шт | no | new category, e.g. luffa |
| Пакування | шт | yes | shared with candles |
| Розхідні матеріали | шт / пари | no | renamed from «Інструменти»; masks and gloves shared with all lines |

### Perfume

| Category | Unit | Required | Notes |
|---|---|---|---|
| Флакон | мл (size), шт | yes | one; its volume ≥ the total of the recipe |
| Основа | мл | yes | one |
| Запашка | мл | yes | several; shared with soap |
| Розхідні матеріали | шт / пари | no | syringes (base, fragrances), pipettes, masks, gloves |

No dyes in perfume.

### Candles

| Category | Unit | Required | Notes |
|---|---|---|---|
| Ємність | мл (size) + diameter, шт | one of container / mold | sizes are packs (decision 2) |
| Форма (свічки) | мл (size) | one of container / mold | new |
| Ґніт | шт | yes | several |
| Віск | г | yes | **several** kinds |
| Запашка | г | yes | candle fragrances are their own category, not shared with soap/perfume |
| Барвник | тверді г, рідкі мл | no | own category, not shared with soap |
| Розхідні матеріали | шт / пари | no | own items plus the shared masks and gloves |
| Пакування | шт | yes | shared with soap |
| ~~Декор~~ | | | removed |

A candle in a jar needs no finished weight.

### Units

г — wax, soap base, solid dyes, candle fragrances, soap mold size · мл — perfume base and fragrances, liquid dyes,
container/mold volume · краплі — soap dyes, fragrances, essential oils · шт — bottles, containers, molds, wicks,
syringes, pipettes, packaging · **пари** — gloves (new unit).

### Ingredient management

Add a bought material with «+» (name, properties, category, unit) and edit materials **independently of recipes**;
a material lands in its category and is offered in the recipes of that category's lines.

## To do — gaps against the code

### Model

- ~~`IngredientDto.Line` ties an ingredient to one line and `RecipeValidator` rejects other lines → categories need a
  set of lines and ingredients lose (or stop relying on) `Line`; `CategoryKey` stays global. Migration in both
  providers; existing duplicates are not merged automatically.~~ **Done** in #32 (`Categories.LinesOf`, `Line` dropped).
- A vessel has one `Capacity`; packs count pieces → packs of a vessel become sizes, and a recipe item keeps the
  size it uses (decision 10; today `RecipeItemDto` is only ingredient + amount, costing uses the
  ingredient's chosen pack; there is no shopping sheet any more, «Комора» replaced it). **Open**: #33 (sizes as packs), plus N4 for the recipe item.
- No «пари» unit; no container diameter. **Open**: «пари» in #35, diameter in #33.
- Required is a per-category flag; «one of» groups (fragrance / essential oil, container / candle mold) are not
  expressible. **Open**: N2.

### Soap

- `Extract` is required and measured in мл/краплі → optional, мл/г. **Open**: N1.
- `Fragrance`, `EssentialOil` are drops only → drops or мл; neither is required → one of the two is. **Open**: units N1, «one of» N2.
- No «Додаткові матеріали». **Open**: N5.
- «Інструменти» → «Розхідні матеріали» (retired word in `vocabulary.md`). **Open**: #35 (decided: «Витратні матеріали», unit «пар», cost per batch, one shared optional category in all lines; supersedes the name above).

### Perfume

- Fragrance is in drops → мл. **Open**: N1.
- The base takes the whole bottle volume (`CapacityRule`), so base + fragrance exceeds the bottle; there is no
  check that the total fits the bottle. **Open**: #43, #41.
- No consumables category. **Open**: #35.

### Candles

- Container capacity is in г (the line's capacity unit) → мл; no diameter. **Open**: #33.
- No candle mold as an alternative to the container. **Open**: N3.
- Wax is `Single` → several kinds; how the container volume is split between waxes is open. **Open**: N3.
- Dye is г/краплі → г/мл. **Open**: N1.
- `Decor` is to be removed (it also has an art role and colour tokens in the brewing picture). **Open**: N3.
- No consumables category. **Open**: #35.
- The recipe always has «Вага 1 шт» → not needed for a jar. **Open**: N3.

### Management

- ~~Ingredients are created and edited only from a recipe slot; there is no catalog screen outside recipes.~~ **Done**
  in #74/#75: «Комора» (`/pantry`) lists, creates and edits ingredients outside recipes.

### Brewing

- Missing required categories do not block «Зварити» / «Змішати» / «Виготовити» (decision 4). **Open**: #44.

### Already matching

Soap mold, base, dye and packaging required; one bottle and one base in perfume; several fragrances in soap and
perfume; fragrance and essential oil exclusive in soap; several wicks; separate candle dye and fragrance; several
packs per ingredient; a new ingredient takes the category of its slot.

## To do — carried over from earlier documents

Items still open in `docs/` (checked against the code as of this change); the source is named in each.

### For the owner to decide

- **Candle fragrance on top of the wax**: the container size sets both the candle weight and the wax amount, and the
  fragrance (г) goes on top — 170 г of wax + 14 г of fragrance in a 170 г container, so «Разом» understates what is
  poured. Soap works the same (the mold sets the base, drops go on top). Ties in with percentages and several waxes. **Open**: #41, with the percentages.
  ([`v4-brewing-art.md`](../design/v4-brewing-art.md), [`v4-renewal.md`](v4-renewal.md) «Brewing picture, stage 2»)
- **No warning when the amounts exceed the vessel**: «Разом» and the weight are the mold capacity × pieces; when the
  items add up to more than the mold nothing says so (the perfume bottle check above is the same question). **Open**: #43.
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- **A batch with rows unticked**: «Партію …» records a batch with some rows unticked (the time only); decision 4 blocks a
  missing required category, not unticked rows. **Open**: #44. ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- **An untouched copy is kept**, unlike an untouched new recipe: a copy has a name and ingredients (deliberate, `RecipeActions.cs`). **Not doing** (proposed; the owner confirms).
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- **Picker filters**: tags derived from the catalog (colour for dyes; material, size and theme for molds); nothing
  decided. **Open**: #42 (not decided). ([`v4-picker.md`](../design/v4-picker.md) «Open questions»)
- **One product in мл and in г**: packs of an ingredient share one unit, so such a product is two ingredients today. **Open**: no issue yet, see N6 below.
  ([`packs.md`](../design/packs.md), rule 6)
- **Supplier catalog for candles**: the site catalog seeds only soap materials. **Open**: no issue yet, see N7 below.
  ([`v4-brewing-art.md`](../design/v4-brewing-art.md), out of scope of stage 2)

### Known issues

- An edit made less than about a second before the tab is closed can be lost (a closed tab cancels the request). **Open**: #45.
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- Touch targets under 44 px: the recipe name field (40 px) and 36 px chips; on a 320 px phone long ingredient names
  wrap onto several lines. **Open**: #54, #40. ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- `GET /api/recipes` without `?line=` shows a 500 page in development (400 in production). **Not doing** (proposed; the owner confirms).
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- «Ціни з сайтів» keeps its state in memory: it needs one App Service instance, and an undo is lost on a restart. **Open**: #47.
  ([`v4-renewal.md`](v4-renewal.md) «Ingredient packs, part 2», Notes)

### Not verified

- The wake lock and page visibility (screen off, another app) on a real Android device. **Open**: #52.
- The undo of a voice draft has no UI test (voice is off in tests). **Open**: no issue yet, see N8 below. ([`v4-renewal.md`](v4-renewal.md) «UX fixes»)

## Later

- **Percentages in recipes** (spec section 5; postponed by the owner): every line works with proportions that take
  part in the amounts — soap fragrance at most 2 % of the weight; perfume base 80 % and fragrances 20 % (several
  fragrances share the 20 %); candle fragrance (hint today: 6–10 % of the wax). Perfume scenarios: from the bottle
  volume (80/20 filled in), from the fragrance amount (base computed, e.g. 3 мл fragrance → 12 мл base), and
  manual entry with a check of the total; show the proportions and the total, keep the total within the bottle.
  Low priority.
- **Stock counts** (a large topic of its own): keep how many pieces/grams are in stock instead of yes/no. Making a
  recipe uses them up; when what is left is not enough (e.g. 6 wicks in stock, a batch needs more), the ingredient
  becomes «Треба замовити» in «Комора» by itself. Today this is ticked by hand.
- **Recipe builder** («a-la constructor»): a recipe is made of **parts**, not one flat list of categories. Example: a
  tart candle is a shell (tart mold, wax A, brown dye), a filling (wax B, white dye, fragrance, wick) and decorations
  (berries, a mandarin slice, chocolate: each a mini mold, its own wax and dye, and a count), and small candles can be
  added on top. Each part has its own ingredients, amounts typed by hand (wax need not fill the vessel), a time and a
  cost. A part can be new, taken from a **library of parts** made once and reused («Лохина» in many recipes), or
  **taken from an existing recipe**: the whole recipe as a starting point, or one of its parts (a layer, the
  decorations, the wicks, the vessel). The product is drawn as it will look (vessel, wax layers, decorations placed
  by hand on the top), so combinations are tried visually, not as a list.
  A **set** («Набір») is built the same way from finished products of any line (candles, soap, bath bombs) with a
  count each, plus the set's own packaging (box, paper shreds, tissue, card, ribbon) and assembly time. While
  building, the screen always shows the materials for one piece or a batch (all parts together), the cost per part
  and in total, the labour, and a selling price (cost × markup), with a picture that grows part by part.
  Brewing follows the parts in order (shell → setting → filling → decorations); «Комора» gathers all parts and
  products. Model: a recipe becomes a tree (recipe → parts → ingredients; a part may point to another recipe); today's
  recipe is one part, so existing recipes stay as they are. Selection rules and percentages apply within a part.
  Open: a library of parts kept in stock (made in their own batches), a selling price with markup, labour of a set,
  bath bombs as a line of their own. The category-to-lines mapping and the per-category rules above should not get
  in its way. A clickable mockup exists as a Claude Design canvas (the owner's, not in the repository).

## Proposed issues

Not created yet: the owner decides. Each is one paragraph.

- **N1: category units per specification, with a data step.** Align the units of the categories with the tables above:
  soap `Extract` optional in мл or г; soap `Fragrance` and `EssentialOil` in краплі or мл; perfume `Fragrance` in мл;
  candle dye in г or мл. Shared categories keep one definition across lines (`LineTests`), existing rows and recipe
  amounts need a data step in both providers, and a PWA that was not reloaded breaks, as in #32.
- **N2: «one of» required groups.** `Required` is a per-category flag, so «fragrance or essential oil» (soap) and
  «container or mold» (candles) cannot be expressed. Add a group concept to `Categories` that `RecipeValidator`, the
  «Не обрано: …» warning and the brewing block (#44) read, without branching on a line.
- **N3: candles.** A candle mold as an alternative to the container, several waxes in one container (amounts typed by
  hand, decision 8; wax is `Single` today), remove `Decor` (art role and colour tokens included, with a data step for
  existing items), and no «Вага 1 шт» for a jar.
- **N4: the recipe item keeps the vessel size.** Decision 10: `RecipeItemDto` is only ingredient and amount, so the
  size (pack) of a mold, bottle or container cannot be remembered per recipe. Either do it here, with costing and
  «Комора» reading the size from the item, or widen #33 to cover it.
- **N5: «Додаткові матеріали» for soap.** A new optional category (шт), e.g. luffa (decision 11), soap only.
- **N6: one product in мл and in г.** Packs share one unit, so such a product is two ingredients (`packs.md`, rule 6).
  Decide whether to allow packs in two units or keep two ingredients.
- **N7: supplier catalog for candles.** `AromasoapReader` seeds and refreshes only soap materials; decide whether a
  candle catalog is wanted and from which site.
- **N8: UI test for the undo of a voice draft.** Voice is off in tests, so the undo has no UI test; add one with a
  fake recognizer or draft service.

Proposed «Not doing» (the owner confirms): an untouched copy of a recipe stays in the list (deliberate); `GET
/api/recipes` without `?line=` stays a 500 in development and 400 in production.
