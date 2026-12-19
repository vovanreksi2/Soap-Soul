using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Shopping;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class StockTests
{
    [Theory]
    [InlineData(true, false, StockState.InStock)]
    [InlineData(true, true, StockState.InStock)] // in stock wins
    [InlineData(false, true, StockState.ToOrder)]
    [InlineData(false, false, StockState.Orderable)]
    public void When_the_state_is_read_Then_in_stock_wins_then_to_order_then_orderable(bool inStock, bool toOrder, StockState expected) =>
        Assert.Equal(expected, Stock.Of(inStock, toOrder));

    [Fact]
    public void When_the_groups_are_ordered_Then_to_order_comes_before_in_stock_before_orderable()
    {
        Assert.Equal([StockState.ToOrder, StockState.InStock, StockState.Orderable], Enum.GetValues<StockState>().Order());
    }

    [Theory]
    [InlineData(StockState.ToOrder)]
    [InlineData(StockState.InStock)]
    [InlineData(StockState.Orderable)]
    public void When_a_state_is_set_Then_it_is_read_back(StockState state)
    {
        var ingredient = Ing(CategoryKey.Pigment, MeasureUnit.Drop);

        Assert.Equal(state, Stock.Of(Stock.With(ingredient, state)));
    }

    [Fact]
    public void When_the_stock_button_is_pressed_Then_leaving_in_stock_means_to_order_and_anything_else_is_in_stock()
    {
        var ingredient = Ing(CategoryKey.Pigment, MeasureUnit.Drop);

        Assert.Equal(StockState.ToOrder, Stock.Toggled(Stock.With(ingredient, StockState.InStock)));
        Assert.Equal(StockState.InStock, Stock.Toggled(Stock.With(ingredient, StockState.ToOrder)));
        Assert.Equal(StockState.InStock, Stock.Toggled(Stock.With(ingredient, StockState.Orderable)));
    }

    [Fact]
    public void When_a_pill_is_pressed_Then_in_stock_and_orderable_lead_to_to_order_and_to_order_to_in_stock()
    {
        Assert.Equal(StockState.ToOrder, Stock.After(StockState.InStock));
        Assert.Equal(StockState.ToOrder, Stock.After(StockState.Orderable));
        Assert.Equal(StockState.InStock, Stock.After(StockState.ToOrder));
    }

    [Fact]
    public void When_a_group_is_named_Then_it_has_the_word_of_the_vocabulary()
    {
        Assert.Equal(["Треба замовити", "В наявності", "Можна замовити"], Enum.GetValues<StockState>().Select(Stock.Title));
    }
}
