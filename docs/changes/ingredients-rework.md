# Ingredients rework — requirements, decisions and gaps

The owner's specification of ingredients per line (soap, perfume, candles), compared with the code as of
`cd618ed` (main after #74 and #75). Every item below is marked **Done**, **Open** (with its issue), **Later** or
**Not doing** (the owner's decision); the items without an issue are under [Proposed issues](#proposed-issues), #77–#86. It also gathers the items still open in the
earlier documents ([carried over](#to-do--carried-over-from-earlier-documents)). UI words follow
[`docs/design/vocabulary.md`](../design/vocabulary.md); new words get rows there in the change that adds them.

## Status

- **#32** (shared materials): the category decides the lines; `Line` is gone from the ingredient (details below).
- **#74** (closed #30, «Редагування інгредієнтів окремо від рецептів»): the whole «Комора» screen (`/pantry`,
  `/pantry/{slug}`) outside recipes in three groups («Треба замовити», «В наявності», «Можна замовити»), with search,
  category chips, paging, the stock mark and «+ Новий»; the `ToOrder` state with its migration; the paged
  `GET /api/ingredients` (parameters in [`docs/architecture/server.md`](../architecture/server.md#ingredient-query)); the shopping sheet is gone.
- **#75**: follow-up to #74 (paging fixes: one row in one group, windows that follow rows that left, refresh).
- **#77** (category units) and **#82** («Додаткові матеріали»): done, details [below](#issues-77-and-82-status).
- **#78** («one of» groups): done (soap: fragrance or essential oil; candles: container or mold with #79, `LineDefinition.OneOf`). Details in [`v4-renewal.md`](v4-renewal.md#one-of-groups-fragrance-or-essential-oil-20-dec-2026-78).
- **#79** (candle mold «Форма»): done (the container / mold group, the two exclude each other). Details in [`v4-renewal.md`](v4-renewal.md#candle-mold-форма-20-dec-2026-79).
- **#80** (candles: no «Декор», no weight): done, details [below](#issue-80-status).
- Still open: vessel sizes in the recipe item, blocking brewing, the
  picker redesign (N10 below), consumables (#35). Merging duplicates (#86) is Later.

## Issue #32: status

Done in #32 (decision 1, «Shared materials»): every category declares the lines it is used in; an ingredient of that
category is offered in the recipes of all of them. Adjusted while building, by the owner:

- **D1**: `Ingredient.Line` (the column and the DTO field) is dropped; an ingredient belongs to its category only.
- **D2**: a PWA that is not reloaded after the deploy breaks (like #50); devices are reloaded after the deploy.
- **D3/D5**: the catalog's perfume fragrances (about 312) appear in perfume as they are: duplicates between soap and
  perfume are not merged (a merge tool is #86, not #30: #30 was the management screen, now done), and the units are unchanged (perfume fragrances stay in drops).
- **D4**: no consumables category here. The spec contradicts itself (decision 1 says masks and gloves are shared
  by all lines, the candle table says candles have their own), so consumables are deferred to #35.
- The candle «Запашка» is its own category (`CandleFragrance`, label «Запашка», grams, candles only), as the candle table says; existing
  candle `Fragrance` rows are re-keyed by the migration.
- The mapping: `Fragrance` → soap, perfume; `Packaging` → candles, soap; every other category one line.
- **D6** (owner, #73): a shared ingredient has one «Порція на 1 шт» and one stock state («В наявності» / «Треба
  замовити») for all its lines: the same fragrance, the same mask. Not per line, not separate copies. The form and the
  «Видалено: …» toast are to say which lines use it. **Open**: #73 (the wording and the display).

Not done in #32 (stay open below): vessel sizes as packs (decision 2, 10), units, «one of» groups, the brewing block
(decision 4), new categories, removing `Decor` (done in #80), the stock counts, percentages, the merge tool (#86). The management screen was built later, in #74/#75 (`PantryPage.razor`).

## Issue #35: status

Done: «Інструменти» is now «Витратні матеріали» (owner's wording; `CategoryKey.Tools` stays, no data migration), one
optional category in soap, perfume and candles, with the new unit `MeasureUnit.Pair` («пар», for gloves; a category may
allow «шт» and «пар»). The amount is per batch (flag `PerBatch`): its cost per piece is shared by the pieces of the batch
(like labour) and the brewing checklist shows it once, «на партію». The old word is retired in `vocabulary.md`. Stale PWAs
fail on the new unit value: devices are reloaded after the deploy (as D2).

Existing soap «Інструменти» rows were counted per piece and are now per batch (the owner chose no data migration): a
soap recipe that holds gloves or other consumables keeps its amount, which now means the amount for the whole batch, so
its cost per piece drops by the batch size. Re-check such recipes.

## Issues #77 and #82: status

Done in one change (decision 19, as the owner settled it while it was built):

- **Units**: soap `Extract` is optional, in мл or г (мл first); `Fragrance` (soap and perfume, one definition) and
  `EssentialOil` in краплі or мл (краплі first, the default); candle `Dye` in г only. Every other category is unchanged.
- **Data step** (`CategoryUnits`, both providers, data only): extract rows in краплі become мл and candle dye rows in
  краплі become г (÷20; 1 мл ≈ 1 г for the dye), with the amounts of their recipe items; the ingredients and the recipes
  that hold them get a new `Version` (a device with an older copy gets a `409` and the converted one); deleted rows too.
  Packs are not touched (a drop was bought in мл, so the quantity, the cost and a site pack's source stay). Soap pigments
  gain мл (краплі, мл, г; the owner's word, no conversion of existing rows) and fragrances in краплі stay in краплі. The seven CO2 extracts of the frozen catalog are converted on load by
  `CatalogSeed` (3 крап → 0,15 мл) and read in мл by the site reader.
- **«Додаткові матеріали»** (`AdditionalMaterials`, #82): soap only, optional, шт, several, after «Ефірна олія» and before
  «Пакування», hint «Люфа… Можна кілька.», nothing drawn on the brewing picture (caption «Додаткові матеріали на місці»).
  Counted per piece (not per batch).
- Devices are reloaded after the deploy (as D2): an app that was not reloaded does not know the new category.
- **Follow-ups** (not built): showing a fragrance kept in краплі in мл in perfume (decision 7); converting the recipe
  amounts when an ingredient is switched between краплі and мл in the form.

## Issue #80: status

Done (decisions 18 and 23; the owner's D1 for the data):

- **«Декор»** is gone from the candle line (its art role, the dried flowers on the jar and their colour tokens too).
  `CategoryKey.Decor` stays, obsolete, so a stored value still reads. The data step (`CandleWeightAndDecor`, both providers)
  moved every Decor row, deleted ones too, to «Витратні матеріали» (`Tools`) in шт: the numbers are kept (1,5 г → 1,5 шт, a
  pack of 50 г → 50 шт), the colour is cleared, a portion of 0 becomes 1, and the amount now counts per batch. The recipes
  that hold them get a new `Version`. The amounts are **not** scaled by the batch size (owner, on PR #106): the same number now
  covers the whole batch, so the cost per candle drops; Оленка re-checks the candle recipes that held decor.
- **Shared category**: «Витратні матеріали» is one category used by every line, so the moved decor (the seed «Сухоцвіти
  лаванди», glitter) now also shows in the soap and perfume pantries and pickers, not only in candles.
- **Weight**: «Вага 1 шт» is hidden for the whole line (recipe screen and brewing finish) and the recipe's `Weight` is null
  (`LineDefinition.HasWeight`); the data step cleared it on every candle recipe. A container or a mold (#79) sets the wax only;
  its capacity field is «Місткість (г)».
- **Several waxes**: not built (decision 23): `Wax` stays `Single`.
- Devices are reloaded after the deploy (as D2).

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
| 8 | Several waxes in one container | The amounts are typed by hand; no automatic split. For now no dedicated support is built (decision 23). |
| 9 | Stock counts | Needed, but a separate large topic — see [Later](#later). |
| 10 | Vessel size in a recipe | The recipe item of a mold, bottle or container keeps the size (pack) it uses; the base amount and the cost come from it. The pack that is ordered is the ingredient's chosen pack (`packs.md`, rule 1); «Комора» has no group built from recipes (#74, decision 3). |
| 11 | Luffa | Soap «Додаткові матеріали» only. |
| 12 | Vessel size is only the capacity | No sizes in centimetres and no other dimensions (#37, **not doing**, owner): a vessel's size is its capacity — soap mold in г, perfume bottle in мл, candle container or mold volume in мл; every other category in г. No candle diameter. |
| 13 | Picker filters (#42) | Derived automatically, shown as chips: colour (from `Color`), material (from the names) and size (capacity bands); theme later. |
| 14 | Picker groups | «Треба замовити» is its own group, after «В наявності» (the picker follows «Комора»). |
| 15 | Not doing | An untouched copy of a recipe stays in the list (deliberate, `RecipeActions.cs`). `GET /api/recipes` without `?line=` stays a 500 page in development (400 in production). |
| 16 | Candle fragrance on top of the vessel (#41), the «Разом» warning (#43) | Not now. The fragrance rule comes with percentages (see [Later](#later)); the warning that the total exceeds the vessel is deferred with it (with the base following the capacity, any fragrance would trigger it in perfume). |
| 17 | Candle wax is typed by hand | No wax amount is computed from the container volume, so no г↔мл conversion and no wax density (#33 does not wait for one). See decision 23 for several waxes. |
| 18 | Candle weight | Not a relevant characteristic of a candle: «Вага 1 шт» is hidden for the whole line, jar and mold, and its value is null (#80, #33). |
| 19 | Fragrance and extract units (#77) | A perfume row keeps the stored unit (a fragrance in краплі stays so) and is shown in мл by conversion (decision 7). Existing extract rows in краплі become мл (÷20, `DropsPerMilliliter`). Fragrances (soap and perfume) and essential oils are in краплі or мл, краплі first (the default). The candle dye is in г only (not г or мл): existing candle dye rows in краплі become г (÷20, 1 мл ≈ 1 г), in the same data step. Switching an ingredient between краплі and мл does not convert the recipe amounts, and the «shown in мл» display is not built yet: both are follow-up issues. |
| 20 | One product in мл and in г (#83) | Not doing: two ingredients. The wax density question that would have driven it is gone (decision 17). |
| 21 | Supplier catalog for candles (#84) | Later: until the candle categories settle (#33, #79, #80); the site reader is not verified outside fixtures (#48) and is blocked by Cloudflare (#93). |
| 22 | Merging duplicates (#86) | Later (the owner postponed it); not built now. |
| 23 | Several waxes (#80) | Not built in this group of tasks: nothing dedicated is done for several waxes, and `Wax` stays `Single`. Decision 8 (amounts typed by hand) applies if it is built later. The owner expects the recipe display to change later. |

## The specification, per line

### Soap

| Category | Unit | Required | Notes |
|---|---|---|---|
| Форма | г (capacity) | yes | the base amount follows the mold size |
| Основа | г | yes | one |
| Барвник | краплі or г | yes | several |
| Запашка | краплі or мл | one of fragrance / essential oil | several; never together with essential oil |
| Ефірна олія | краплі or мл | one of fragrance / essential oil | |
| Екстракт | мл or г | no | |
| Додаткові матеріали | шт | no | new category, e.g. luffa |
| Пакування | шт | yes | shared with candles |
| Витратні матеріали | пар | no | renamed from «Інструменти» (#35, done); one shared optional category in all lines; cost per batch |

### Perfume

| Category | Unit | Required | Notes |
|---|---|---|---|
| Флакон | мл (capacity), шт | yes | one; its volume ≥ the total of the recipe |
| Основа | мл | yes | one |
| Запашка | мл | yes | several; shared with soap |
| Витратні матеріали | пар | no | the shared category (#35): syringes, pipettes, masks, gloves |

No dyes in perfume.

### Candles

| Category | Unit | Required | Notes |
|---|---|---|---|
| Ємність | мл (capacity), шт | one of container / mold | sizes are packs (decision 2); no diameter (decision 12) |
| Форма | г (capacity, until #33) | one of container / mold | new (#79, key `CandleMold`; the UI label is «Форма», as the soap mold); sizes are packs (decision 2); in г, the line's capacity unit, until #33 moves the candle vessels to мл |
| Ґніт | шт | yes | several |
| Віск | г | yes | one (`Single`): several waxes are not built (decision 23) |
| Запашка | г | yes | candle fragrances are their own category, not shared with soap/perfume |
| Барвник | г | no | own category, not shared with soap; г only (decision 19) |
| Витратні матеріали | пар | no | the shared category (#35) |
| Пакування | шт | yes | shared with soap |
| ~~Декор~~ | | | removed |

A candle needs no finished weight, in a jar or in a mold (decision 18).

### Units

г — wax, soap base, candle dyes (decision 19), solid soap dyes, candle fragrances, soap mold capacity · мл — perfume base and fragrances, liquid soap dyes,
candle container/mold volume (after #33), perfume bottle volume · краплі — soap dyes, fragrances, essential oils · шт — bottles,
containers, molds, wicks, packaging · **пар** — consumables (new unit, #35; the earlier «пари» is superseded).
The table rows with units «шт / пари» and the name «Розхідні матеріали» in earlier drafts are superseded by #35.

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
  ingredient's chosen pack). **Open**: #33 (candles: sizes as packs, volume in мл), #81 (the recipe item, soap mold and
  perfume bottle). #37 (sizes in cm) is **not doing** (owner, decision 12).
- No «пар» unit. **Done** in #35. No container diameter: not asked (decision 12).
- ~~Required is a per-category flag; «one of» groups (fragrance / essential oil, container / candle mold) are not
  expressible.~~ **Done** in #78 (`LineDefinition.OneOf`, read by `Categories.MissingRequired` and `SlotOrder`); the
  container / candle mold group was added with the mold in #79.

### Soap

- `Extract` is required and measured in мл/краплі → optional, мл/г. **Done** in #77 (decision 19).
- `Fragrance`, `EssentialOil` are drops only → drops or мл (as «Unit choice», decision 3); neither is required → one of
  the two is. Units **Done** in #77 (decision 19); «one of» **Done** in #78.
- No «Додаткові матеріали». **Done** in #82.
- «Інструменти» → «Витратні матеріали». **Done** in #35 (owner's decision: the name «Витратні
  матеріали», unit «пар», cost per batch, one shared optional category in all lines; the earlier «Розхідні
  матеріали» / «пари» are superseded). «Інструменти» is a retired word in `vocabulary.md` since #35.

### Perfume

- Fragrance is in drops → мл. **Done** in #77 as drops or мл, the one definition shared with soap (decision 19); a row
  keeps its stored unit, and showing it in мл is a follow-up.
- The base takes the whole bottle volume (`CapacityRule`), so base + fragrance exceeds the bottle; there is no
  check that the total fits the bottle. **Later**: #43, #41 (decision 16).
- No consumables category. **Done** in #35.

### Candles

- Container capacity is in г (the line's capacity unit) → мл; the sizes are packs; the wax is not computed from the volume (decision 17). **Open**: #33.
- No candle mold as an alternative to the container. **Done** in #79 (`CandleMold`, «Форма»; в г until #33).
- Wax is `Single` → several kinds; the amounts are typed by hand (decision 8). **Later** (decision 23): nothing built for it now.
- The portion field is hidden for wax, dye and candle fragrance (decor until #80; `AmountByHand`; the amount is typed in each recipe, a new item starts at 0 unless the container sets it); wick, packaging and consumables keep it. **Done** in #34 (the «% від воску» part is Later: no percentage rule).
- Dye is г/краплі → г/мл. **Done** in #77 as г only (owner, decision 19); rows in краплі became г.
- `Decor` is to be removed (it also has an art role and colour tokens in the brewing picture). **Done** in #80 (its rows became consumables).
- No consumables category. **Done** in #35.
- The recipe always has «Вага 1 шт» → hidden for the whole line, value null (decision 18). **Done** in #80.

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
  poured. Soap works the same (the mold sets the base, drops go on top). Ties in with percentages and several waxes. **Later**: #41, with the percentages (decision 16).
  ([`v4-brewing-art.md`](../design/v4-brewing-art.md), [`v4-renewal.md`](v4-renewal.md) «Brewing picture, stage 2»)
- **No warning when the amounts exceed the vessel**: «Разом» and the weight are the mold capacity × pieces; when the
  items add up to more than the mold nothing says so (the perfume bottle check above is the same question). **Later**: #43, with #41 (decision 16).
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- **A batch with rows unticked**: «Партію …» records a batch with some rows unticked (the time only); decision 4 blocks a
  missing required category, not unticked rows. **Open**: #44. ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- **An untouched copy is kept**, unlike an untouched new recipe: a copy has a name and ingredients (deliberate, `RecipeActions.cs`). **Not doing** (owner, decision 15).
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- **Picker filters**: decided (decision 13): chips derived automatically, colour (from `Color`), material (from the
  names) and size (capacity bands); theme later. **Open**: #42 (to build; the design belongs to N10).
  ([`v4-picker.md`](../design/v4-picker.md) «Open questions»)
- **One product in мл and in г**: packs of an ingredient share one unit, so such a product is two ingredients. **Not doing** (owner, decision 20): #83.
  ([`packs.md`](../design/packs.md), rule 6)
- **Supplier catalog for candles**: the site catalog seeds only soap materials. **Later**: #84 (decision 21).
  ([`v4-brewing-art.md`](../design/v4-brewing-art.md), out of scope of stage 2)

### Known issues

- An edit made less than about a second before the tab is closed can be lost (a closed tab cancels the request). **Open**: #45.
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- Touch targets under 44 px: the recipe name field (40 px) and the 40 px chips (`.chip`, `app.css`); #54 asks for 48
  dp. On a 320 px phone long ingredient names wrap onto several lines: no issue covers it (#40 is about equal sizes),
  see N8b. **Open**: #54, #40. ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- `GET /api/recipes` without `?line=` shows a 500 page in development (400 in production). **Not doing** (owner, decision 15).
  ([`v4-renewal.md`](v4-renewal.md) «Stage 6»)
- «Ціни з сайтів» keeps its state in memory: it needs one App Service instance, and an undo is lost on a restart. **Open**: #47.
  ([`v4-renewal.md`](v4-renewal.md) «Ingredient packs, part 2», Notes)

### Not verified

- The wake lock and page visibility (screen off, another app) on a real Android device. **Open**: #52.
- The undo of a voice draft has no UI test (voice is off in tests). **Open**: no issue yet, see #85 below. ([`v4-renewal.md`](v4-renewal.md) «UX fixes»)

## Later

- **Percentages in recipes** — **Later** (spec section 5; postponed by the owner): every line works with proportions that take
  part in the amounts — soap fragrance at most 2 % of the weight; perfume base 80 % and fragrances 20 % (several
  fragrances share the 20 %); candle fragrance (hint today: 6–10 % of the wax); the fragrance on top of the vessel (#41) and the «Разом» warning (#43) come with it (decision 16). Perfume scenarios: from the bottle
  volume (80/20 filled in), from the fragrance amount (base computed, e.g. 3 мл fragrance → 12 мл base), and
  manual entry with a check of the total; show the proportions and the total, keep the total within the bottle.
  Low priority.
- **Stock counts** — **Later** (a large topic of its own): keep how many pieces/grams are in stock instead of yes/no. Making a
  recipe uses them up; when what is left is not enough (e.g. 6 wicks in stock, a batch needs more), the ingredient
  becomes «Треба замовити» in «Комора» by itself. Today this is ticked by hand.
- **Recipe builder** — **Later** («a-la constructor»): a recipe is made of **parts**, not one flat list of categories. Example: a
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
  Brewing follows the parts in order (shell → setting → filling → decorations); the stock list gathers all parts and
  products. Model: a recipe becomes a tree (recipe → parts → ingredients; a part may point to another recipe); today's
  recipe is one part, so existing recipes stay as they are. Selection rules and percentages apply within a part.
  Open: a library of parts kept in stock (made in their own batches), a selling price with markup, labour of a set,
  bath bombs as a line of their own. The category-to-lines mapping and the per-category rules above should not get
  in its way. A clickable mockup exists as a Claude Design canvas (the owner's, not in the repository).

## Proposed issues

Approved by the owner to be created (titles and numbering stay stable); each is one paragraph.

- **#77: category units per specification, with a data step.** Align the units of the categories with the tables above:
  soap `Extract` optional in мл or г; soap `Fragrance` and `EssentialOil` in краплі or мл; perfume `Fragrance` in мл;
  candle dye in г or мл. A shared category keeps one definition across lines (`LineTests`): a fragrance kept in краплі
  is shown in мл in perfume by conversion (decision 7), not given different units per line. Existing rows and recipe
  amounts need a data step in both providers, and a PWA that was not reloaded breaks, as in #32. **Done** (decision 19
  settled the units: candle dye in г only, fragrances in краплі or мл; [status](#issues-77-and-82-status)).
- **#78: «one of» required groups.** `Required` is a per-category flag, so «fragrance or essential oil» (soap) and
  «container or mold» (candles) cannot be expressed. Add a group concept to `Categories` that
  `Categories.MissingRequired` and `Categories.SlotOrder` read (so the «Не обрано: …» warning and the slot order
  follow it) and that the brewing block (#44, decision 4: it blocks brewing, not saving) uses, without branching on a
  line. `RecipeValidator` is not the place: it does not require categories. **Done** (soap in #78; the candle group in #79).
- **#79: candle mold.** A candle mold (key `CandleMold`, label «Форма»; мл after #33, г until then) as an alternative to the container; depends on #78. **Done** (container and mold exclude each other; [`v4-renewal.md`](v4-renewal.md)).
- **#80: candles, the rest.** Several waxes in one container are **not built** here (decision 23; wax stays `Single`). Remove `Decor` (art role and colour tokens included, with a data step for existing items), and hide «Вага 1
  шт» for the whole line (null, decision 18) are the scope of #80. Independent of #79. **Done** ([status](#issue-80-status)).
- **#81: the recipe item keeps the vessel size (soap mold, perfume bottle).** Decision 10: `RecipeItemDto` is only
  ingredient and amount, so the pack used cannot be remembered per recipe. Costing and the base amount read the size
  from the item. Candles are covered by #33 (volume in мл); the size is only the capacity (decision 12), no diameter.
- **#82: «Додаткові матеріали» for soap.** A new optional category (шт), e.g. luffa (decision 11), soap only. **Done**.
- **#83: one product in мл and in г.** *Not doing (decision 20).* Packs share one unit, so such a product is two ingredients (`packs.md`, rule 6); the owner kept two ingredients.
- **#84: supplier catalog for candles.** *Later (decision 21).* `AromasoapReader` seeds and refreshes only soap materials; decide whether a
  candle catalog is wanted and from which site.
- **#85: UI test for the undo of a voice draft.** Voice is off in tests, so the undo has no UI test; add one with a
  fake recognizer or draft service. (N8b, if wanted: long ingredient names wrapping on a 320 px phone.)
- **#86: merge tool for duplicate ingredients.** *Later (decision 22).* The soap and perfume duplicates of the same fragrance (D3/D5) are not
  merged; add a tool that merges two ingredients (recipe items, packs, stock state). Not covered by the closed #30.
- **N10: picker redesign.** One shared list component for «Комора» and the picker: the same groups («Треба замовити»
  as its own group after «В наявності», decision 14), a labelled pill stock button, the derived filter chips
  (decision 13, #42). A PR is in progress.

Not doing (owner decides, decision 15): an untouched copy of a recipe stays in the list; `GET /api/recipes` without
`?line=` stays a 500 in development and 400 in production; sizes in centimetres (#37).
