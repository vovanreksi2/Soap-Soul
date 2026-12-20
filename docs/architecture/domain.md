# Domain architecture

`SoapAndSoul.Domain` is shared by the client and the server and must stay free of EF, ASP.NET and Blazor references.
The rules of the app live here; the server ([`server.md`](server.md)) and the client ([`client.md`](client.md)) only
call them. This page is the detail behind the rules in [`CLAUDE.md`](../../CLAUDE.md).

## Lines, categories and ingredients

- `Catalog/Categories.cs`: one `LineDefinition` per line in `Categories.Lines` (slug, label, icon, base, capacity unit,
  per-line words such as «Зварити»/«Змішати»/«Виготовити» and the make icon (`LineWords.MakeIcon`), the line's hue (`Hue`), what the recipe weight is called (`Measure`: «Вага»/«Об’єм», as in «Вага 1 шт»), categories) — never branch on a line ("soap, otherwise perfume");
  categories carry flags `Single`, `HasCapacity`, `Amortized`, `Required`, `PerBatch`, `AmountByHand` (the amount is typed in each recipe: candle wax, dye, fragrance and decor; the ingredient form has no portion, `ByHandAmountRule` starts a new item at 0 unless the container sets the wax, `IngredientValidator` accepts a stored `TypicalAmount` of 0 but not a negative one, `Amounts.Presets` ignores the stored portion, the picker meta has no «· порція …»; the stored value is kept as is). A line's «one of» groups (`LineDefinition.OneOf`; soap: `Fragrance` or `EssentialOil`) say
  that a recipe needs at least one category of each group; a member is not `Required` on its own. `Categories.Requirements(line)` lists what a
  recipe needs (each required category, each group at its first member's place), `Categories.MissingRequired` what it still
  lacks (one entry per category or group, `Formatting.NotChosen`: «Не обрано: …, запашка або ефірна олія»; MCP's `get_recipe`
  reads it too), `Categories.GroupOf` a category's group. A group and `ExclusiveWith` are separate rules: a group says what is needed (any one of its categories), `ExclusiveWith` what cannot be combined (soap's two members happen to be both). Exclusivity is data too: `CategoryDefinition.ExclusiveWith`, set on both sides (soap: `Fragrance`/`EssentialOil`; candles: `Container`/`CandleMold`), read by `Categories.ExclusiveWith`, `ExclusiveRule` and `RecipeValidator`. The candle line's group is `[Container, CandleMold]` (the candle mold, «Форма», is `Single`, `HasCapacity`, `Amortized`; both are optional on their own). `Categories.SlotOrder` is the recipe screen's slot order (rows and landscape tiles), as `CategorySlot`s with a `Needed` flag:
  required categories and group members in line order (a filled member keeps its place; an empty member of a group another member fills is not needed and goes with the optional ones), then optional ones that hold something in the order their first item was added, then the empty optional ones (the «Додати за бажанням» chips). Lines, in display order: candles («Свічки»,
  slug `candle`; container → mold → wick → wax → dye → candle fragrance → decor → packaging → consumables), soap, perfume. The `CosmeticLine` enum keeps
  its own order (Soap, Perfume, Candle), which is not the display order: always list lines from `Categories.Lines`. A new user
  still lands on soap (`ListState`'s default `LastLine`, not `Lines[0]`). Enums are stored as strings, so a new line or category needs no migration (re-keying existing rows, as `CandleFragrance` was, does: a data migration in both providers).
  «Витратні матеріали» (`CategoryKey.Tools`, last in every line, optional, units `Piece`/`Pair`: «шт»/«пар») carries the flag `PerBatch`: the amount is for the whole batch, not one piece. `CostCalculator.ItemCost(recipe, ingredient, amount)` shares its cost over `NextBatchSize()` (like labour), `CostCalculator.BatchCost` counts it once in the brewing page's batch cost, the checklist ticks it once and shows it as «на партію» (`Formatting.BatchAmount(amount, unit, pieces, perBatch)`, from `BrewItem.Amount`/`TotalFor`), the recipe item and the amount panel say «на партію», and the form's portion reads «Порція на партію». Old soap «Інструменти» rows were per piece and are now per batch (no migration): re-check recipes that hold gloves. `MeasureUnit.Pair` is counted like pieces (`Amounts`), its label is «пар» after any number.
  **An ingredient belongs to its category, not to a line** (`IngredientDto` and the table have no `Line`): each line lists its categories, and `Categories.LinesOf(key)` (display order) says which lines use a key; `Categories.Definition(key)` is the line-free lookup
  (null for an undefined key). `Fragrance` is used by soap and perfume, `Packaging` by candles and soap, `Tools` («Витратні матеріали») by all three, every other key by one line (the candle's «Запашка» is its own key, `CandleFragrance`, in grams). A key shared by lines
  has the same label, icon, units and flags in each (a domain test keeps that); only the hint and the rules of the line (`Required`, `OneOf` groups, `ExclusiveWith`, slot order) differ. `IngredientValidator` knows only the category (`Невідома категорія.`);
  `RecipeValidator` and `RecipeDraftApplier` accept an item when `Categories.Find(recipe.Line, category)` exists. Narrowing a category's lines later leaves items that no slot shows and the validator rejects: it needs a data step.

## Rules and calculations

- `Shopping/ShoppingList.cs`: `OutOfStock`, the recipe's «Немає: …» derived from `InStock`.
- `Shopping/Stock.cs`: `StockState` (`ToOrder`, `InStock`, `Orderable`: the order of «Комора»'s groups, sent as `stock=toorder|instock|orderable`), `Stock.Title`/`Stock.After` (the group names; the state a pill leads to), `Stock.Of(dto)` (in stock wins over `ToOrder`; neither is «Можна замовити»), `With` and `Toggled` (the recipe screen's and brewing's stock button: leaving «В наявності» always means «Треба замовити»; `After` is a row pill's target, which from «Можна замовити» is «Треба замовити» too). The model keeps `InStock` and adds `ToOrder` (stored as `ToOrder && !InStock` by `Mapping.Apply`); no membership rule, a recipe's use does not matter. `PagedIds` is the paging of a list that keeps its order while the server's moves (`Track` follows a row that moves between lists, see `PantryPage`).
- `Selection/`: rule chain run when an ingredient is added (`SingleInCategoryRule` → `ExclusiveRule` →
  `CapacityRule` → `BaseFollowsCapacityRule` → `ByHandAmountRule` → `DefaultAmountRule`). Add behavior as a new `ISelectionRule`.
- `Catalog/Palette.cs`: ingredient colours for the brewing picture. Only categories whose art role is Fill, Tint, Inclusion or
  Decor have one (`UsesColor`; the validator rejects others). `IsValid` is the only check (a leading `#` and six ASCII hex digits;
  no regex): a colour reaches a `style` attribute or the picture only after it, never via `MarkupString`.
- `Costing/CostCalculator.cs`: the unit price comes from the ingredient's chosen pack (`IngredientDto.ChosenPack()`); drops = ml × 20; molds amortized over `UsesPerItem`; labour per piece = hourly rate × `TimeMinutes` (the time of one batch) / `NextBatchSize()`, so a batch's labour scales with the count (an estimate from the last batch; the measured time corrects it). The rate is the single `Settings` row (`/api/settings`, the «Налаштування» sheet).
- `Selection/RecipeMerge.cs`: three-way merge of a recipe after a `409` (base = the last saved copy: local edits win, server-only changes are taken, items merge per ingredient; names are compared trimmed, as the server trims them; null when both sides changed the same thing differently, then the server copy wins with a toast).
- `Selection/RecipeUndo.cs`: `Revert(before, after, current, lookup)` takes back one action on a recipe (an item removed or replaced, a voice draft, a photo; name, description, time, weight, items)
  without undoing later edits: each part (items, amounts, weight, photo) is restored only while the current recipe still holds what the action left; an invalid result is not applied.
- `Catalog/Amounts.cs`: the amount step rule of the ± buttons (drops/pieces 1, otherwise by value range), presets for the amount panel.
- `Brewing/BrewPlan.cs`: what a batch involves; `Amortized` categories (the soap mold) are not on the checklist (the candle
  container is not amortized: one is used up per candle, so it is ticked).
- `Brewing/BrewArt.cs`: the brewing picture as data (layers, caption, count) from the plan, the ticks, the last tick and the
  all-ticked state (the finished picture). Layers come from each category's `ArtRole` and `Caption`; the line's `ArtShape` (`Mold`, `Bottle`, `Jar`) decides how they
  are drawn and what finishing looks like (no separate finish setting). Never branch on the line; order of ticks does not matter.
- `Validation/`: used by the API before saving and by the client before auto-save.
- `Drafts/RecipeDraftApplier.cs`: merges a voice draft into a recipe through the selection rules (ml ↔ drops via `Units.Convert`).
- `Contracts/Dtos.cs`: wire format. Enums serialize as strings.

## Adding a line or a category

A checklist built from the rules above:

- A line is one `LineDefinition` in `Categories.Lines` (slug, label, icon, base, capacity unit, words, `Hue`, `Measure`, categories); never branch on a line anywhere else. Its slug must not be `pantry`, and its hue stays 60° apart from the others (a domain test keeps that).
- `Categories.Lines` is the display order; the `CosmeticLine` enum keeps its own order. Enums are stored as strings, so a new line or category needs no migration.
- A category shared by lines has the same label, icon, units and flags in each (a domain test keeps that); only the hint and the line's rules differ.
- «One of» groups are data of the line (`LineDefinition.OneOf`): at least two members of that line, none `Required`, a key in at most one group (`LineTests` keeps that). `MissingRequired` and `SlotOrder` follow a new group with no other change; its words come from the labels («A або B»).
- Categories that exclude each other are data too: set `CategoryDefinition.ExclusiveWith` on both sides (`LineTests` keeps the pair symmetric). `ExclusiveRule` removes the other on a pick (a non-`Single` category's notice names its items unless it has its own, as soap's aromas), `RecipeValidator` rejects the pair (««A» і «B» не поєднуються.»), and MCP's `{exclusive}` token lists it.
- Re-keying existing rows (as `CandleFragrance` was) needs a data migration in both providers; narrowing a category's lines later leaves items no slot shows and the validator rejects, which needs a data step too.
- Narrowing a category's units (as #77 took drops from the extract and the candle dye) leaves stored ingredients the validator rejects (`IngredientValidator`: «Ця одиниця не підходить для категорії.»), so they could not be saved again: it needs a data step in both providers that converts the ingredients, their recipe amounts and their versions (the `CategoryUnits` migration), and `CatalogSeed` converts a frozen catalog entry in a unit its category no longer allows on load (`aromasoap.json` is never edited). Widening the units needs nothing.
- A line has an `ArtShape` (`Mold`, `Bottle`, `Jar`); a new shape is drawn in `BrewPicture` and in the «Brewing picture» section of `app.css` (`v4-brewing-art.md`). `LineTests` asserts each line's exact hue: update it with the new line.
- Words that depend on the line (tool descriptions, buttons) come from `Categories.Lines`, never from a hard-coded list; `docs/design/vocabulary.md` has the per-line words.
