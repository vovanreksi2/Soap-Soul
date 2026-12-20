using SoapAndSoul.Api.Services;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Shopping;
using SoapAndSoul.Domain.Costing;
using SoapAndSoul.Domain.Text;
using ModelContextProtocol;

namespace SoapAndSoul.Api.Mcp;

// What the MCP tools return: the stored documents plus the derived facts (names, costs, missing slots)
// an assistant would otherwise have to compute itself.

/// <param name="Required">Required on its own (a member of a «one of» group is not: see <paramref name="OneOf"/>).</param>
/// <param name="OneOf">The «one of» group the category is in, in this line: a recipe needs at least one of these categories
/// (this one included). Empty when the category is in no group.</param>
public sealed record CategoryView(
    CategoryKey Key, IReadOnlyList<CosmeticLine> Lines, string Label, string Hint, IReadOnlyList<MeasureUnit> Units,
    bool Required, IReadOnlyList<CategoryKey> OneOf, bool Single, bool HasCapacity, bool Amortized, bool PerBatch, bool AmountByHand, bool HasColor);

/// <param name="Lines">The lines it can be used in: those that use its category.</param>
/// <param name="Packs">The sizes it is sold in; the chosen one is what is bought and what <paramref name="UnitPrice"/> uses.</param>
/// <param name="UnitPrice">Price of one <see cref="Unit"/> in a recipe, UAH (molds already amortized).</param>
public sealed record IngredientView(
    Guid Id, IReadOnlyList<CosmeticLine> Lines, CategoryKey Category, string Name, MeasureUnit Unit, decimal TypicalAmount,
    IReadOnlyList<PackView> Packs, decimal? Capacity, int UsesPerItem, decimal UnitPrice, StockState Stock, string? Color);

/// <param name="Quantity">In the purchase unit (ml for drops).</param>
/// <param name="Price">UAH for the whole pack.</param>
/// <param name="Chosen">The pack that is bought; exactly one per ingredient.</param>
/// <param name="Site">The supplier site it was read from; null for a pack typed by hand.</param>
/// <param name="Gone">No longer on the site.</param>
public sealed record PackView(Guid Id, decimal Quantity, decimal Price, bool Chosen, string? Site, string? Url, DateTimeOffset? RefreshedAt, bool Gone);

/// <param name="TimeMinutes">The time of making one batch.</param>
/// <param name="BatchSize">Pieces the next batch starts with (the last batch's count, otherwise the recipe's).</param>
/// <param name="CostPerPiece">Materials plus labour (hourly rate × time ÷ pieces); equal to the materials while no rate is set.</param>
/// <param name="Weight">Weight of one piece; null in a line without one (candles).</param>
/// <param name="IsDraft">Never made yet.</param>
public sealed record RecipeSummary(
    Guid Id, string Name, decimal? Weight, int TimeMinutes, int BatchSize, int ItemCount, decimal CostPerPiece, decimal MaterialsPerPiece,
    decimal LabourPerPiece, DateTimeOffset? UpdatedAt, bool IsDraft, DateTimeOffset? LastBrewedAt, int? LastBatchPieces);

/// <param name="Cost">The item's share of one piece's cost (an item of a per-batch category is divided by the batch size).</param>
public sealed record RecipeItemView(Guid IngredientId, string Name, CategoryKey Category, decimal Amount, MeasureUnit Unit, decimal Cost);

/// <param name="Weight">Weight of one piece, in <see cref="WeightUnit"/>; both null in a line without a weight (candles).</param>
/// <param name="MissingRequired">What the recipe still needs: the label of a required category with no ingredient yet, and
/// a «one of» group with none as «Запашка або ефірна олія».</param>
/// <param name="BatchSize">Pieces the next batch starts with (the last batch's count, otherwise the recipe's).</param>
/// <param name="CostPerPiece">Materials plus labour; equal to the materials while no hourly rate is set.</param>
/// <param name="CostPerBatch">Cost of <see cref="BatchSize"/> pieces, labour included.</param>
/// <param name="IsDraft">Never made yet.</param>
/// <param name="Notices">What the selection rules changed while applying the last edit.</param>
public sealed record RecipeView(
    Guid Id, CosmeticLine Line, string Name, string Description, decimal? Weight, MeasureUnit? WeightUnit,
    int TimeMinutes, int BatchSize, decimal CostPerPiece, decimal MaterialsPerPiece, decimal LabourPerPiece, decimal CostPerBatch,
    bool IsDraft, DateTimeOffset? LastBrewedAt, int? LastBatchPieces,
    IReadOnlyList<RecipeItemView> Items, IReadOnlyList<string> MissingRequired, IReadOnlyList<string> Notices);

internal static class McpViews
{
    public static CategoryView ToView(this CategoryDefinition c) =>
        new(c.Key, Categories.LinesOf(c.Key), c.Label, c.Hint, c.Units, c.Required, Categories.GroupOf(c.Line, c.Key) ?? [], c.Single, c.HasCapacity, c.Amortized, c.PerBatch, c.AmountByHand, Palette.UsesColor(c.Art));

    public static IngredientView ToView(this IngredientDto i) =>
        new(i.Id, Categories.LinesOf(i.Category), i.Category, i.Name, i.Unit, i.TypicalAmount,
            i.Packs.Select(p => new PackView(p.Id, p.Quantity, p.Price, p.Chosen, p.Source?.Site, p.Source?.Url, p.Source?.RefreshedAt, p.Source?.Gone ?? false)).ToList(),
            i.Capacity, i.UsesPerItem, Money(CostCalculator.UnitPrice(i)), Stock.Of(i), i.Color);

    public static RecipeSummary ToSummary(this RecipeDto r, Func<Guid, IngredientDto?> lookup, decimal hourlyRate)
    {
        var cost = CostCalculator.PieceCost(r, lookup, hourlyRate);
        return new(r.Id, r.Name, r.Weight, r.TimeMinutes, r.NextBatchSize(), r.Items.Count, Money(cost.Total), Money(cost.Materials),
            Money(cost.Labour), r.UpdatedAt, r.IsDraft, r.LastBatch?.BrewedAt, r.LastBatch?.Pieces);
    }

    public static RecipeView ToView(this RecipeDto r, Func<Guid, IngredientDto?> lookup, decimal hourlyRate, IReadOnlyList<string>? notices = null)
    {
        var items = r.Items
            .Select(item => (item, ing: lookup(item.IngredientId)))
            .Where(x => x.ing is not null)
            .Select(x => new RecipeItemView(x.ing!.Id, x.ing.Name, x.ing.Category, x.item.Amount, x.ing.Unit,
                Money(CostCalculator.ItemCost(r, x.ing, x.item.Amount))))
            .ToList();
        var missing = Categories.MissingRequired(r, lookup).Select(Formatting.RequirementLabel).ToList();
        var cost = CostCalculator.PieceCost(r, lookup, hourlyRate);
        return new RecipeView(r.Id, r.Line, r.Name, r.Description, r.Weight, Categories.Line(r.Line).HasWeight ? Categories.CapacityUnit(r.Line) : null,
            r.TimeMinutes, r.NextBatchSize(), Money(cost.Total), Money(cost.Materials), Money(cost.Labour), Money(cost.Total * r.NextBatchSize()),
            r.IsDraft, r.LastBatch?.BrewedAt, r.LastBatch?.Pieces, items, missing, notices ?? []);
    }

    /// <summary>Unwraps a save, turning every failure into an error the assistant can read and act on.</summary>
    public static T Unwrap<T>(this SaveOutcome<T> outcome, string what) => outcome switch
    {
        SaveOutcome<T>.Saved { Value: var v } => v,
        SaveOutcome<T>.Invalid { Errors: var e } =>
            throw new McpException($"The {what} is invalid: " + string.Join(" ", e.Values.SelectMany(m => m))),
        SaveOutcome<T>.Conflict => throw new McpException($"The {what} was changed by someone else at the same time. Read it again and retry."),
        _ => throw new McpException($"The {what} was not found (it may have been deleted)."),
    };

    private static decimal Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
