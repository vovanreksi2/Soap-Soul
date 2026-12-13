using SoapAndSoul.Domain.Shopping;

namespace SoapAndSoul.Domain.Tests;

public class PantryTests
{
    [Theory]
    [InlineData(true, 0, true)]
    [InlineData(true, 3, true)]
    [InlineData(false, 1, true)]   // a draft is enough
    [InlineData(false, 0, false)]  // the reference
    public void When_membership_is_checked_Then_the_pantry_holds_what_is_in_stock_or_used_by_any_recipe(bool inStock, int recipes, bool expected) =>
        Assert.Equal(expected, Pantry.Holds(inStock, recipes));

    [Theory]
    [InlineData(false, 2, 1, PantryRank.NeededByRecipes)]
    [InlineData(false, 1, 0, PantryRank.NeededByDrafts)]
    [InlineData(true, 4, 4, PantryRank.Rest)]
    [InlineData(true, 0, 0, PantryRank.Rest)]
    [InlineData(false, 0, 0, PantryRank.Rest)]
    public void When_the_rank_is_asked_Then_made_recipes_come_before_drafts_before_the_rest(bool inStock, int recipes, int made, PantryRank expected) =>
        Assert.Equal(expected, Pantry.RankOf(inStock, recipes, made));

    [Fact]
    public void When_the_ranks_are_ordered_Then_what_made_recipes_need_comes_first()
    {
        Assert.True(PantryRank.NeededByRecipes < PantryRank.NeededByDrafts);
        Assert.True(PantryRank.NeededByDrafts < PantryRank.Rest);
    }
}
