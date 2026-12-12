using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Selection;

namespace SoapAndSoul.Domain.Tests;

public class RecipeMergeTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    private static RecipeDto Recipe(decimal weight = 100, int time = 30, params RecipeItemDto[] items) =>
        new(Guid.Parse("00000000-0000-0000-0000-000000000001"), CosmeticLine.Soap, "R", "", weight, time, 1, null, items,
            Version: Guid.NewGuid());

    [Fact]
    public void When_the_user_nudged_an_amount_and_the_server_changed_the_time_Then_both_are_kept()
    {
        var saved = Recipe(100, 30, new RecipeItemDto(A, 10), new RecipeItemDto(B, 5));
        var local = saved with { Items = [new(A, 11), new(B, 5)] };
        var server = saved with { TimeMinutes = 50, Version = Guid.NewGuid() };

        var merged = RecipeMerge.Merge(saved, local, server);

        Assert.NotNull(merged);
        Assert.Equal(50, merged.TimeMinutes);
        Assert.Equal(11, merged.Items.Single(i => i.IngredientId == A).Amount);
        Assert.Equal(server.Version, merged.Version);
    }

    [Fact]
    public void When_the_user_added_and_removed_items_Then_they_apply_on_top_of_the_servers_items()
    {
        var saved = Recipe(100, 30, new RecipeItemDto(A, 10), new RecipeItemDto(B, 5));
        var local = saved with { Items = [new(A, 10), new(C, 2)] };
        var server = saved with { Items = [new(A, 10), new(B, 5)], Version = Guid.NewGuid(), Weight = 90 };

        var merged = RecipeMerge.Merge(saved, local, server)!;

        Assert.Equal([new RecipeItemDto(A, 10), new RecipeItemDto(C, 2)], merged.Items);
        Assert.Equal(90, merged.Weight);
    }

    [Fact]
    public void When_only_the_server_changed_an_item_Then_the_server_amount_is_taken()
    {
        var saved = Recipe(100, 30, new RecipeItemDto(A, 10));
        var local = saved with { TimeMinutes = 40 };
        var server = saved with { Items = [new(A, 12)], Version = Guid.NewGuid() };

        var merged = RecipeMerge.Merge(saved, local, server)!;

        Assert.Equal(12, merged.Items.Single().Amount);
        Assert.Equal(40, merged.TimeMinutes);
    }

    [Fact]
    public void When_the_same_amount_was_changed_to_different_values_Then_there_is_no_merge()
    {
        var saved = Recipe(100, 30, new RecipeItemDto(A, 10));
        var local = saved with { Items = [new(A, 11)] };
        var server = saved with { Items = [new(A, 13)], Version = Guid.NewGuid() };

        Assert.Null(RecipeMerge.Merge(saved, local, server));
    }

    [Fact]
    public void When_an_item_was_removed_by_the_user_and_changed_by_the_server_Then_there_is_no_merge()
    {
        var saved = Recipe(100, 30, new RecipeItemDto(A, 10), new RecipeItemDto(B, 5));
        var local = saved with { Items = [new(A, 10)] };
        var server = saved with { Items = [new(A, 10), new(B, 6)], Version = Guid.NewGuid() };

        Assert.Null(RecipeMerge.Merge(saved, local, server));
    }

    [Fact]
    public void When_both_sides_made_the_same_change_Then_it_is_not_a_conflict()
    {
        var saved = Recipe(100, 30, new RecipeItemDto(A, 10));
        var local = saved with { TimeMinutes = 40 };
        var server = saved with { TimeMinutes = 40, Version = Guid.NewGuid() };

        Assert.Equal(40, RecipeMerge.Merge(saved, local, server)!.TimeMinutes);
    }

    [Fact]
    public void When_both_sides_renamed_alike_and_the_local_name_ends_with_a_space_Then_the_typed_name_is_kept()
    {
        var saved = Recipe() with { Name = "Лаванда" };
        var local = saved with { Name = "Троянда " }; // still being typed
        var server = saved with { Name = "Троянда", Version = Guid.NewGuid() }; // the server trims names

        Assert.Equal("Троянда ", RecipeMerge.Merge(saved, local, server)!.Name);
    }

    [Fact]
    public void When_only_a_space_was_typed_and_the_server_renamed_the_recipe_Then_the_server_name_is_taken()
    {
        var saved = Recipe() with { Name = "Лаванда" };
        var local = saved with { Name = "Лаванда " };
        var server = saved with { Name = "Троянда", Version = Guid.NewGuid() };

        Assert.Equal("Троянда", RecipeMerge.Merge(saved, local, server)!.Name);
    }
}
