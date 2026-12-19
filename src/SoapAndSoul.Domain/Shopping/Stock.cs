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

    /// <summary>The name of a group («Комора» and the picker): «Треба замовити», «В наявності», «Можна замовити».</summary>
    public static string Title(StockState state) => state switch
    {
        StockState.ToOrder => "Треба замовити",
        StockState.InStock => "В наявності",
        _ => "Можна замовити",
    };

    /// <summary>
    /// The state a row's stock pill leads to: «Закінчилось» (in stock) and «Треба замовити» (the reference) both mean «Треба замовити»,
    /// «Куплено» (to order) means «В наявності».
    /// </summary>
    public static StockState After(StockState state) => state == StockState.ToOrder ? StockState.InStock : StockState.ToOrder;

    /// <summary>The ingredient in the given state.</summary>
    public static IngredientDto With(IngredientDto ingredient, StockState state) => ingredient with
    {
        InStock = state == StockState.InStock,
        ToOrder = state == StockState.ToOrder,
    };

    /// <summary>
    /// The state after the stock button of a recipe or brewing is pressed: leaving «В наявності» always means «Треба замовити»,
    /// anything else becomes «В наявності». (A row's pill in «Комора» and the picker is <see cref="After(StockState)"/>: from «Можна замовити» it
    /// leads to «Треба замовити», not to «В наявності».)
    /// </summary>
    public static StockState Toggled(IngredientDto ingredient) =>
        ingredient.InStock ? StockState.ToOrder : StockState.InStock;
}
