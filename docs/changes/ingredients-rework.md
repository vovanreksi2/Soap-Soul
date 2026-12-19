# Ingredients rework — requirements, decisions and gaps

The owner's specification of ingredients per line (soap, perfume, candles), compared with the code as of
`20c669d`. Issue #32 (shared materials through the category, below) is built; the rest is the owner's to-do list. It also gathers the
items still open in the earlier documents ([carried over](#to-do--carried-over-from-earlier-documents)). UI words follow
[`docs/design/vocabulary.md`](../design/vocabulary.md); new words get rows there in the change that adds them.

## Issue #32: status

Done in #32 (decision 1, «Shared materials»): every category declares the lines it is used in; an ingredient of that
category is offered in the recipes of all of them. Adjusted while building, by the owner:

- **D1**: `Ingredient.Line` (the column and the DTO field) is dropped; an ingredient belongs to its category only.
- **D2**: a PWA that is not reloaded after the deploy breaks (like #50); devices are reloaded after the deploy.
- **D3/D5**: the catalog's perfume fragrances (about 312) appear in perfume as they are: duplicates between soap and
  perfume are not merged (that is #30), and the units are unchanged (perfume fragrances stay in drops).
- **D4**: no «Витратні матеріали» category here. The spec contradicts itself (decision 1 says masks and gloves are shared
  by all lines, the candle table says candles have their own), so consumables were deferred to #35 (done, below).
- The candle «Запашка» is its own category (`CandleFragrance`, label «Запашка», grams, candles only), as the candle table says; existing
  candle `Fragrance` rows are re-keyed by the migration.
- The mapping: `Fragrance` → soap, perfume; `Packaging` → candles, soap; every other category one line.

Not done in #32 (stay open below): vessel sizes as packs (decision 2, 10), units, «one of» groups, the brewing block
(decision 4), new categories, removing `Decor`, the stock counts, the management screen, percentages, the merge tool (#30).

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
| 10 | Vessel size in a recipe | The recipe item of a mold, bottle or container keeps the size (pack) it uses; the base amount and the cost come from it, and «Купити» lists the sizes the recipes use, not one chosen pack per ingredient. |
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
| Витратні матеріали | шт / пар | no | renamed from «Інструменти»; masks and gloves shared with all lines |

### Perfume

| Category | Unit | Required | Notes |
|---|---|---|---|
| Флакон | мл (size), шт | yes | one; its volume ≥ the total of the recipe |
| Основа | мл | yes | one |
| Запашка | мл | yes | several; shared with soap |
| Витратні матеріали | шт / пар | no | syringes (base, fragrances), pipettes, masks, gloves |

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
| Витратні матеріали | шт / пар | no | own items plus the shared masks and gloves |
| Пакування | шт | yes | shared with soap |
| ~~Декор~~ | | | removed |

A candle in a jar needs no finished weight.

### Units

г — wax, soap base, solid dyes, candle fragrances, soap mold size · мл — perfume base and fragrances, liquid dyes,
container/mold volume · краплі — soap dyes, fragrances, essential oils · шт — bottles, containers, molds, wicks,
syringes, pipettes, packaging · **пар** — gloves (new unit).

### Ingredient management

Add a bought material with «+» (name, properties, category, unit) and edit materials **independently of recipes**;
a material lands in its category and is offered in the recipes of that category's lines.

## To do — gaps against the code

### Model

- ~~`IngredientDto.Line` ties an ingredient to one line and `RecipeValidator` rejects other lines → categories need a
  set of lines and ingredients lose (or stop relying on) `Line`; `CategoryKey` stays global. Migration in both
  providers; existing duplicates are not merged automatically.~~ Done in #32 (`Categories.LinesOf`, `Line` dropped).
- A vessel has one `Capacity`; packs count pieces → packs of a vessel become sizes, and a recipe item keeps the
  size it uses (decision 10; today `RecipeItemDto` is only ingredient + amount, costing and «Купити» use the
  ingredient's chosen pack).
- No container diameter. (The «пар» unit is done in #35.)
- Required is a per-category flag; «one of» groups (fragrance / essential oil, container / candle mold) are not
  expressible.

### Soap

- `Extract` is required and measured in мл/краплі → optional, мл/г.
- `Fragrance`, `EssentialOil` are drops only → drops or мл; neither is required → one of the two is.
- No «Додаткові матеріали».
- ~~«Інструменти» → «Витратні матеріали» (retired word in `vocabulary.md`).~~ Done in #35.

### Perfume

- Fragrance is in drops → мл.
- The base takes the whole bottle volume (`CapacityRule`), so base + fragrance exceeds the bottle; there is no
  check that the total fits the bottle.
- ~~No consumables category.~~ Done in #35.

### Candles

- Container capacity is in г (the line's capacity unit) → мл; no diameter.
- No candle mold as an alternative to the container.
- Wax is `Single` → several kinds; how the container volume is split between waxes is open.
- Dye is г/краплі → г/мл.
- `Decor` is to be removed (it also has an art role and colour tokens in the brewing picture).
- ~~No consumables category.~~ Done in #35.
- The recipe always has «Вага 1 шт» → not needed for a jar.

### Management

- Ingredients are created and edited only from a recipe slot (picker → «Новий інгредієнт» / card); there is no
  catalog screen outside recipes.

### Brewing

- Missing required categories do not block «Зварити» / «Змішати» / «Виготовити» (decision 4).

### Already matching

Soap mold, base, dye and packaging required; one bottle and one base in perfume; several fragrances in soap and
perfume; fragrance and essential oil exclusive in soap; several wicks; separate candle dye and fragrance; several
packs per ingredient; a new ingredient takes the category of its slot.

## To do — carried over from earlier documents

Items still open in `docs/` (checked against the code as of this change); the source is named in each.

### For the owner to decide

- **Candle fragrance on top of the wax**: the container size sets both the candle weight and the wax amount, and the
  fragrance (г) goes on top — 170 г of wax + 14 г of fragrance in a 170 г container, so «Разом» understates what is
  poured. Soap works the same (the mold sets the base, drops go on top). Ties in with percentages and several waxes.
  ([`v4-brewing-art.md`](../design/v4-brewing-art.md), [`v4-renewal.md`](v4-renewal.md) «Brewing picture, stage 2»)
- **No warning when the amounts exceed the vessel**: «Разом» and the weight are the mold capacity × pieces; when the
  items add up to more than the mold nothing says so (the perfume bottle check above is the same question).
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- **A batch with rows unticked**: «Партію …» records a batch with some rows unticked (the time only); decision 4 blocks a
  missing required category, not unticked rows. ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- **An untouched variant is kept**, unlike an untouched new recipe (it has a name of its own).
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- **Picker filters**: tags derived from the catalog (colour for dyes; material, size and theme for molds); nothing
  decided. ([`v4-picker.md`](../design/v4-picker.md) «Open questions»)
- **One product in мл and in г**: packs of an ingredient share one unit, so such a product is two ingredients today.
  ([`packs.md`](../design/packs.md), rule 6)
- **Supplier catalog for candles**: the site catalog seeds only soap materials.
  ([`v4-brewing-art.md`](../design/v4-brewing-art.md), out of scope of stage 2)

### Known issues

- An edit made less than about a second before the tab is closed can be lost (a closed tab cancels the request).
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- Touch targets under 44 px: the recipe name field (40 px) and 36 px chips; on a 320 px phone long ingredient names
  wrap onto several lines. ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- `GET /api/recipes` without `?line=` shows a 500 page in development (400 in production).
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- «Ціни з сайтів» keeps its state in memory: it needs one App Service instance, and an undo is lost on a restart.
  ([`v4-renewal.md`](v4-renewal.md) «Ingredient packs, part 2», Notes)

### Not verified

- The wake lock and page visibility (screen off, another app) on a real Android device.
- The undo of a voice draft has no UI test (voice is off in tests). ([`v4-renewal.md`](v4-renewal.md) «UX fixes»)

## Later

- **Percentages in recipes** (spec section 5; postponed by the owner): every line works with proportions that take
  part in the amounts — soap fragrance at most 2 % of the weight; perfume base 80 % and fragrances 20 % (several
  fragrances share the 20 %); candle fragrance (hint today: 6–10 % of the wax). Perfume scenarios: from the bottle
  volume (80/20 filled in), from the fragrance amount (base computed, e.g. 3 мл fragrance → 12 мл base), and
  manual entry with a check of the total; show the proportions and the total, keep the total within the bottle.
  Low priority.
- **Stock counts** (a large topic of its own): keep how many pieces/grams are in stock instead of yes/no. Making a
  recipe uses them up; when what is left is not enough (e.g. 6 wicks in stock, a batch needs more), the ingredient
  becomes «Немає» and goes to «Купити» by itself. Today this is ticked by hand.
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
  Brewing follows the parts in order (shell → setting → filling → decorations); «Купити» gathers all parts and
  products. Model: a recipe becomes a tree (recipe → parts → ingredients; a part may point to another recipe); today's
  recipe is one part, so existing recipes stay as they are. Selection rules and percentages apply within a part.
  Open: a library of parts kept in stock (made in their own batches), a selling price with markup, labour of a set,
  bath bombs as a line of their own. The category-to-lines mapping and the per-category rules above should not get
  in its way. A clickable mockup exists as a Claude Design canvas (the owner's, not in the repository).

## Issue #35: status

Done: «Інструменти» is now «Витратні матеріали» (owner's wording; `CategoryKey.Tools` stays, no data migration), one
optional category in soap, perfume and candles, with the new unit `MeasureUnit.Pair` («пар», for gloves; a category may
allow «шт» and «пар»). The amount is per batch (flag `PerBatch`): its cost per piece is shared by the pieces of the batch
(like labour) and the brewing checklist shows it once, «на партію». The old word is retired in `vocabulary.md`. Stale PWAs
fail on the new unit value: devices are reloaded after the deploy (as D2).

Existing soap «Інструменти» rows were counted per piece and are now per batch (the owner chose no data migration): a
soap recipe that holds gloves or other consumables keeps its amount, which now means the amount for the whole batch, so
its cost per piece drops by the batch size. Re-check such recipes.
