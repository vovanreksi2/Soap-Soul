# Ingredients rework — requirements, decisions and gaps

The owner's specification of ingredients per line (soap, perfume, candles), compared with the code as of
`20c669d`. Nothing here is built yet and there is no plan yet: this is the owner's to-do list. UI words follow
[`docs/design/vocabulary.md`](../design/vocabulary.md); new words get rows there in the change that adds them.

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

- `IngredientDto.Line` ties an ingredient to one line and `RecipeValidator` rejects other lines → categories need a
  set of lines and ingredients lose (or stop relying on) `Line`; `CategoryKey` stays global. Migration in both
  providers; existing duplicates are not merged automatically.
- A vessel has one `Capacity`; packs count pieces → packs of a vessel become sizes, and a recipe item keeps the
  size it uses (decision 10; today `RecipeItemDto` is only ingredient + amount, costing and «Купити» use the
  ingredient's chosen pack).
- No «пари» unit; no container diameter.
- Required is a per-category flag; «one of» groups (fragrance / essential oil, container / candle mold) are not
  expressible.

### Soap

- `Extract` is required and measured in мл/краплі → optional, мл/г.
- `Fragrance`, `EssentialOil` are drops only → drops or мл; neither is required → one of the two is.
- No «Додаткові матеріали».
- «Інструменти» → «Розхідні матеріали» (retired word in `vocabulary.md`).

### Perfume

- Fragrance is in drops → мл.
- The base takes the whole bottle volume (`CapacityRule`), so base + fragrance exceeds the bottle; there is no
  check that the total fits the bottle.
- No consumables category.

### Candles

- Container capacity is in г (the line's capacity unit) → мл; no diameter.
- No candle mold as an alternative to the container.
- Wax is `Single` → several kinds; how the container volume is split between waxes is open.
- Dye is г/краплі → г/мл.
- `Decor` is to be removed (it also has an art role and colour tokens in the brewing picture).
- No consumables category.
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
- **Recipe builder**: richer ways to build and visualise recipes («a-la constructor»). The category-to-lines mapping
  and the per-category rules above should not get in its way.
