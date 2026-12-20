using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using SoapAndSoul.Api.Services;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Shopping;
using SoapAndSoul.Domain.Text;

namespace SoapAndSoul.Api.Mcp;

[McpServerToolType]
public sealed class IngredientTools(IngredientService ingredients)
{
    [McpServerTool(Name = "list_categories", ReadOnly = true, Idempotent = true)]
    [LinesDescription("Lists the fixed ingredient categories of a product line, in display order, with their rules: " +
                 "allowed units (the first is the default), whether the category is required in a recipe, " +
                 "oneOf (a «one of» group: a recipe needs at least one of the listed categories, this one included; such a category is not required on its own; empty when it is in no group), " +
                 "single (at most one per recipe), hasCapacity ({vessels} whose capacity sets the recipe weight) " +
                 "amortized (price spread over usesPerItem recipes), perBatch (the amount is for the whole batch, not for one piece: {perbatch}; " +
                 "its cost per piece is shared by the pieces of the batch), amountByHand (the amount is typed in each recipe: {byhand}; the form has no portion) and hasColor (the ingredient can have a colour on the brewing picture).")]
    public static IReadOnlyList<CategoryView> ListCategories(
        [LinesDescription("Product line: {lines}.")] CosmeticLine line) =>
        Categories.For(line).Select(c => c.ToView()).ToList();

    [McpServerTool(Name = "list_ingredients", ReadOnly = true, Idempotent = true)]
    [Description("Lists the ingredients usable in a product line (those of its categories, shared with other lines when the category is) with their packs (sizes it is sold in; the chosen one is bought and costed) and unit price (UAH). " +
                 "The list includes the supplier catalog (reference entries, stock Orderable); " +
                 "optionally filtered by stock, category and a typo-tolerant name search.")]
    public async Task<IReadOnlyList<IngredientView>> ListIngredients(
        [LinesDescription("Product line: {lines}.")] CosmeticLine line,
        [Description("Only this category.")] CategoryKey? category = null,
        [Description("Part of the name, in Ukrainian.")] string? search = null,
        [Description("Only this stock state: ToOrder (has to be ordered), InStock (at home) or Orderable (the rest of the catalog).")] StockState? stock = null,
        CancellationToken ct = default)
    {
        var all = await ingredients.ListAsync(line, ct);
        return all
            .Where(i => stock is null || Stock.Of(i) == stock)
            .Where(i => category is null || i.Category == category)
            .Where(i => FuzzyMatcher.Matches(search, i.Name))
            .Select(i => i.ToView())
            .ToList();
    }

    [McpServerTool(Name = "create_ingredient")]
    [Description("Adds an ingredient to the catalog with one pack (the chosen one). Prices are in UAH for purchaseQuantity units; " +
                 "drops are bought in millilitres (1 ml = 20 drops), so for a Drop ingredient give purchaseQuantity in ml.")]
    public async Task<IngredientView> CreateIngredient(
        [LinesDescription("Product line: {lines}.")] CosmeticLine line,
        [Description("Category key, see list_categories. The ingredient is available in every line that uses the category (the lines field of list_categories).")] CategoryKey category,
        [Description("Name in Ukrainian.")] string name,
        [Description("Price paid for purchaseQuantity, UAH.")] decimal purchasePrice,
        [LinesDescription("How much was bought (ml for drops, pieces for {vessels}, pairs for Pair).")] decimal purchaseQuantity,
        [Description("Unit used in recipes; defaults to the category's first unit.")] MeasureUnit? unit = null,
        [LinesDescription("Default amount added to a recipe, in unit. Required except for {vessels} and {byhand} (their amount is typed in each recipe).")] decimal? typicalAmount = null,
        [LinesDescription("Capacity of the vessel: {capacities}. Required for categories with capacity.")] decimal? capacity = null,
        [LinesDescription("How many recipes one purchased item serves. Categories reused across recipes ({reused}): default 100; 1 otherwise.")] int? usesPerItem = null,
        [Description("Stock state: ToOrder (has to be ordered), InStock (at home) or Orderable (just a catalog entry). Default InStock.")] StockState stock = StockState.InStock,
        [LinesDescription("Colour on the brewing picture as #RRGGBB; only for categories with hasColor ({colored}). Palette: {palette}. Omit or \"none\" for no colour.")] string? color = null,
        CancellationToken ct = default)
    {
        var cat = Categories.Find(line, category)
            ?? throw new McpException($"Category {category} does not exist in line {line}. Use list_categories.");
        var dto = new IngredientDto(
            Guid.CreateVersion7(), category, name, unit ?? cat.DefaultUnit,
            typicalAmount ?? (cat.HasCapacity ? 1 : 0), [new PackDto(Guid.CreateVersion7(), purchaseQuantity, purchasePrice, Chosen: true)],
            cat.HasCapacity ? capacity : null,
            usesPerItem ?? (cat.Amortized ? Categories.DefaultMoldUses : 1),
            PhotoUrl: null,
            InStock: stock == StockState.InStock,
            Color: ParseColor(color),
            ToOrder: stock == StockState.ToOrder);
        return (await ingredients.SaveAsync(dto, ct)).Unwrap("ingredient").ToView();
    }

    [McpServerTool(Name = "update_ingredient", Idempotent = true)]
    [Description("Changes fields of an ingredient; omitted fields stay as they are. The category cannot change. " +
                 "purchasePrice and purchaseQuantity change the chosen pack; editing them makes a pack that came from a site the user's own.")]
    public async Task<IngredientView> UpdateIngredient(
        [Description("Ingredient id.")] Guid id,
        [Description("New name.")] string? name = null,
        [Description("Price of the chosen pack, UAH.")] decimal? purchasePrice = null,
        [Description("Quantity of the chosen pack (ml for drops).")] decimal? purchaseQuantity = null,
        [Description("Unit used in recipes.")] MeasureUnit? unit = null,
        [LinesDescription("Default amount added to a recipe. Unused for {byhand} (their amount is typed in each recipe).")] decimal? typicalAmount = null,
        [LinesDescription("Capacity of the vessel: {capacities}.")] decimal? capacity = null,
        [Description("How many recipes one purchased item serves.")] int? usesPerItem = null,
        [Description("Stock state: ToOrder, InStock or Orderable; omitted keeps it.")] StockState? stock = null,
        [LinesDescription("Colour on the brewing picture as #RRGGBB, only for categories with hasColor ({colored}); \"none\" removes it; omitted keeps it. Palette: {palette}.")] string? color = null,
        CancellationToken ct = default)
    {
        var current = await ingredients.GetAsync(id, ct) ?? throw new McpException($"Ingredient {id} not found.");
        var dto = (stock is { } state ? Stock.With(current, state) : current) with
        {
            Name = name ?? current.Name,
            Packs = [.. current.Packs.Select(p => p.Chosen
                ? p with { Price = purchasePrice ?? p.Price, Quantity = purchaseQuantity ?? p.Quantity }
                : p)],
            Unit = unit ?? current.Unit,
            TypicalAmount = typicalAmount ?? current.TypicalAmount,
            Capacity = capacity ?? current.Capacity,
            UsesPerItem = usesPerItem ?? current.UsesPerItem,
            Color = color is null ? current.Color : ParseColor(color),
        };
        return (await ingredients.SaveAsync(dto, ct)).Unwrap("ingredient").ToView();
    }

    /// <summary>Trimmed; "none" (any case) means no colour. Validation of the format is the service's.</summary>
    private static string? ParseColor(string? color) =>
        color?.Trim() is { } c && !c.Equals("none", StringComparison.OrdinalIgnoreCase) ? c : null;

    [McpServerTool(Name = "delete_ingredient", Destructive = true, Idempotent = true)]
    [Description("Deletes an ingredient; recipes stop showing it until the app restores it.")]
    public async Task<string> DeleteIngredient([Description("Ingredient id.")] Guid id, CancellationToken ct = default) =>
        await ingredients.DeleteAsync(id, ct) ? "Deleted." : "Nothing to delete: the ingredient does not exist.";
}
