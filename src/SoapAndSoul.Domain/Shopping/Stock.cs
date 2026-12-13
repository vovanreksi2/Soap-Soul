using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Shopping;

/// <summary>
/// Where an ingredient stands in «Комора», in the order of its groups: «Треба замовити», «В наявності», «Можна замовити»
/// (the rest of the reference). Sent as <c>stock=toorder|instock|orderable</c>.
/// </summary>
public enum StockState { ToOrder, InStock, Orderable }

/// <summary>The stock state of an ingredient, kept in <see cref="IngredientDto.InStock"/> and <see cref="IngredientDto.ToOrder"/>.</summary>
public static class Stock
{
    /// <summary>In stock wins over «to order»; neither is «Можна замовити».</summary>
    public static StockState Of(IngredientDto ingredient) => Of(ingredient.InStock, ingredient.ToOrder);

    public static StockState Of(bool inStock, bool toOrder) => inStock ? StockState.InStock : toOrder ? StockState.ToOrder : StockState.Orderable;

    /// <summary>The ingredient in the given state.</summary>
    public static IngredientDto With(IngredientDto ingredient, StockState state) => ingredient with
    {
        InStock = state == StockState.InStock,
        ToOrder = state == StockState.ToOrder,
    };

    /// <summary>
    /// The state after the stock button of a recipe or brewing is pressed: leaving «В наявності» always means «Треба замовити»,
    /// anything else becomes «В наявності».
    /// </summary>
    public static StockState Toggled(IngredientDto ingredient) =>
        ingredient.InStock ? StockState.ToOrder : StockState.InStock;
}
