using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Domain.Selection;

public interface ISelectionRule
{
    void Apply(SelectionContext ctx);
}

/// <summary>Mold, bottle and bases: a new pick replaces the previous one.</summary>
public sealed class SingleInCategoryRule : ISelectionRule
{
    public void Apply(SelectionContext ctx)
    {
        if (ctx.Category.Single) ctx.RemoveCategory(ctx.Category.Key);
    }
}

/// <summary>
/// Categories that exclude each other (<see cref="CategoryDefinition.ExclusiveWith"/>): picking one removes the other. In soap, essential
/// oils and fragrance oils do not mix; in candles, a container and a mold. A removed single item is shown by the client as a replacement;
/// a removed category of several items gets a notice.
/// </summary>
public sealed class ExclusiveRule : ISelectionRule
{
    /// <summary>The notices that explain the rule for a whole category; any other removal names its items («Прибрано: Лаванда»).</summary>
    private static readonly Dictionary<CategoryKey, string> CategoryNotices = new()
    {
        [CategoryKey.Fragrance] = "Запашки прибрано",
        [CategoryKey.EssentialOil] = "Ефірні олії прибрано",
    };

    public void Apply(SelectionContext ctx)
    {
        if (Categories.ExclusiveWith(ctx.Line, ctx.Category.Key) is not { } other) return;
        var removed = ctx.ItemsIn(other).Select(i => ctx.Lookup(i.IngredientId)?.Name).OfType<string>().ToList();
        if (ctx.RemoveCategory(other) == 0) return;
        if (Categories.Get(ctx.Line, other).Single) return;
        ctx.Notices.Add(CategoryNotices.TryGetValue(other, out var notice) ? notice : $"Прибрано: {string.Join(", ", removed)}");
    }
}

/// <summary>A mold/bottle is one piece; its capacity becomes the base amount and, in a line with a weight, the recipe weight.</summary>
public sealed class CapacityRule : ISelectionRule
{
    public void Apply(SelectionContext ctx)
    {
        if (!ctx.Category.HasCapacity) return;
        ctx.Amount ??= 1;
        if (ctx.Ingredient.Capacity is not { } capacity || capacity <= 0) return;
        ctx.Weight = Categories.Line(ctx.Line).WeightOf(capacity);
        foreach (var baseItem in ctx.ItemsIn(Categories.BaseOf(ctx.Line)).ToList())
            ctx.SetAmount(baseItem.IngredientId, capacity);
    }
}

/// <summary>The base fills the chosen mold/bottle; without one it falls back to its typical amount.</summary>
public sealed class BaseFollowsCapacityRule : ISelectionRule
{
    public void Apply(SelectionContext ctx)
    {
        if (ctx.Category.Key != Categories.BaseOf(ctx.Line) || ctx.Amount is not null) return;
        var capacity = ctx.Items
            .Select(i => ctx.Lookup(i.IngredientId))
            .FirstOrDefault(i => i is not null && Categories.Find(ctx.Line, i.Category)?.HasCapacity == true)
            ?.Capacity;
        if (capacity > 0) ctx.Amount = capacity;
    }
}

/// <summary>An amount typed in each recipe (wax, dye, candle fragrance) starts at 0 unless the vessel already set it.</summary>
public sealed class ByHandAmountRule : ISelectionRule
{
    public void Apply(SelectionContext ctx)
    {
        if (ctx.Category.AmountByHand) ctx.Amount ??= 0;
    }
}

/// <summary>Everything else starts at the ingredient's typical portion.</summary>
public sealed class DefaultAmountRule : ISelectionRule
{
    public void Apply(SelectionContext ctx) => ctx.Amount ??= ctx.Ingredient.TypicalAmount;
}
