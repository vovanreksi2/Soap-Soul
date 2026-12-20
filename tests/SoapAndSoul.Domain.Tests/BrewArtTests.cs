using SoapAndSoul.Domain.Brewing;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class BrewArtTests
{
    public static TheoryData<CosmeticLine> AllLines => [.. Categories.Lines.Select(l => l.Line)];

    private static readonly IReadOnlySet<Guid> None = new HashSet<Guid>();

    /// <summary>A full soap recipe: mold (reusable), base, two pigments, an extract, a fragrance, a box.</summary>
    private static (BrewPlan Plan, IngredientDto[] All) SoapPlan()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 84, uses: 100);
        IngredientDto[] all =
        [
            mold,
            Ing(CategoryKey.SoapBase, MeasureUnit.Gram),
            Ing(CategoryKey.Pigment, MeasureUnit.Drop),
            Ing(CategoryKey.Pigment, MeasureUnit.Drop),
            Ing(CategoryKey.Extract, MeasureUnit.Milliliter),
            Ing(CategoryKey.Fragrance, MeasureUnit.Drop),
            Ing(CategoryKey.Packaging, MeasureUnit.Piece),
        ];
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 84, 0, 6, null,
            [.. all.Select(i => new RecipeItemDto(i.Id, 1))]);
        return (BrewPlan.For(recipe, Lookup(all)), all);
    }

    private static (BrewPlan Plan, IngredientDto Bottle, IngredientDto Base) PerfumePlan()
    {
        var bottle = Ing(CategoryKey.Bottle, MeasureUnit.Piece, capacity: 10);
        var perfumeBase = Ing(CategoryKey.PerfumeBase, MeasureUnit.Milliliter);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Perfume, "Парфум", "", 10, 0, 6, null,
            [new(bottle.Id, 1), new(perfumeBase.Id, 10)]);
        return (BrewPlan.For(recipe, Lookup(bottle, perfumeBase)), bottle, perfumeBase);
    }

    /// <summary>Layers hold lists, which records compare by reference: compare what they say instead.</summary>
    private static string[] Projection(BrewArt art) =>
        [.. art.Layers.Select(l => $"{l.Role}:{l.Colors.Count}"), art.Title, art.Note, art.Count];

    [Theory]
    [MemberData(nameof(AllLines))]
    public void When_a_line_is_defined_Then_every_category_has_a_caption(CosmeticLine line) =>
        Assert.All(Categories.For(line), c => Assert.False(string.IsNullOrWhiteSpace(c.Caption), c.Key.ToString()));

    [Theory]
    [MemberData(nameof(AllLines))]
    public void When_a_line_is_defined_Then_it_has_one_fill_which_is_its_base_and_at_most_one_vessel(CosmeticLine line)
    {
        var categories = Categories.For(line);

        var fill = Assert.Single(categories, c => c.Art == ArtRole.Fill);
        Assert.Equal(Categories.BaseOf(line), fill.Key);
        var vessels = categories.Where(c => c.Art == ArtRole.Vessel).ToList();
        // More than one vessel only when they exclude each other (a candle's container or mold).
        Assert.True(vessels.Count <= 1 || vessels.All(v => vessels.Any(o => o.Key == v.ExclusiveWith)));
    }

    [Theory]
    [MemberData(nameof(AllLines))]
    public void When_a_line_is_defined_Then_a_category_with_capacity_is_its_vessel(CosmeticLine line) =>
        Assert.All(Categories.For(line).Where(c => c.HasCapacity), c => Assert.Equal(ArtRole.Vessel, c.Art));

    [Fact]
    public void When_the_ingredients_are_ticked_in_any_order_Then_the_picture_is_the_same()
    {
        var (plan, _) = SoapPlan();
        var ids = plan.Checklist.Select(i => i.Ingredient.Id).ToList();
        var forward = new HashSet<Guid>();
        var backward = new HashSet<Guid>();
        foreach (var id in ids) forward.Add(id);
        foreach (var id in Enumerable.Reverse(ids)) backward.Add(id);

        var a = BrewArt.For(CosmeticLine.Soap, plan, forward, ids[0]);
        var b = BrewArt.For(CosmeticLine.Soap, plan, backward, ids[0]);

        Assert.Equal(Projection(a), Projection(b));
        Assert.Equal(2, a.Layer(ArtRole.Tint).Colors.Count);
    }

    [Fact]
    public void When_colour_is_ticked_without_the_base_Then_the_tint_is_on_and_the_fill_is_not()
    {
        var (plan, _) = SoapPlan();
        var pigment = plan.Checklist.First(i => i.Category.Key == CategoryKey.Pigment).Ingredient.Id;

        var art = BrewArt.For(CosmeticLine.Soap, plan, new HashSet<Guid> { pigment }, pigment);

        Assert.True(art.Layer(ArtRole.Tint).On);
        Assert.False(art.Layer(ArtRole.Fill).On);
    }

    [Fact]
    public void When_nothing_is_ticked_Then_the_reused_mold_is_there_and_the_rest_is_not()
    {
        var (plan, _) = SoapPlan();

        var art = BrewArt.For(CosmeticLine.Soap, plan, None, null);

        Assert.Equal(ArtShape.Mold, art.Shape);
        Assert.True(art.Layer(ArtRole.Vessel).On);
        Assert.All(art.Layers.Where(l => l.Role != ArtRole.Vessel), l => Assert.False(l.On, l.Role.ToString()));
    }

    [Fact]
    public void When_the_bottle_is_not_ticked_Then_it_is_not_drawn_and_when_ticked_it_is()
    {
        var (plan, bottle, _) = PerfumePlan();

        var before = BrewArt.For(CosmeticLine.Perfume, plan, None, null);
        var after = BrewArt.For(CosmeticLine.Perfume, plan, new HashSet<Guid> { bottle.Id }, bottle.Id);

        Assert.Equal(ArtShape.Bottle, before.Shape);
        Assert.False(before.Layer(ArtRole.Vessel).On);
        Assert.True(after.Layer(ArtRole.Vessel).On);
    }

    [Fact]
    public void When_an_item_is_ticked_Then_the_caption_is_its_category_caption()
    {
        var (plan, _) = SoapPlan();
        var soapBase = plan.Checklist.First(i => i.Category.Key == CategoryKey.SoapBase).Ingredient.Id;

        var art = BrewArt.For(CosmeticLine.Soap, plan, new HashSet<Guid> { soapBase }, soapBase);

        Assert.Equal("Основу залито", art.Title);
    }

    [Fact]
    public void When_the_last_tick_is_undone_Then_the_caption_falls_back_to_the_count()
    {
        var (plan, _) = SoapPlan();
        var ids = plan.Checklist.Select(i => i.Ingredient.Id).ToList();

        var art = BrewArt.For(CosmeticLine.Soap, plan, new HashSet<Guid> { ids[0], ids[1] }, ids[2]);

        Assert.Equal($"Додано 2 з {ids.Count}", art.Title);
        Assert.Equal(art.Title, art.Count);
    }

    [Fact]
    public void When_nothing_is_ticked_Then_the_caption_says_so()
    {
        var (plan, _) = SoapPlan();

        var art = BrewArt.For(CosmeticLine.Soap, plan, None, null);

        Assert.Equal("Ще нічого не додано", art.Title);
        Assert.Equal($"Додано 0 з {plan.Checklist.Count}", art.Count);
    }

    [Fact]
    public void When_everything_is_ticked_Then_the_note_points_at_the_finish_button_of_the_line()
    {
        var (plan, _) = SoapPlan();
        var ids = plan.Checklist.Select(i => i.Ingredient.Id).ToHashSet();

        var art = BrewArt.For(CosmeticLine.Soap, plan, ids, ids.First());

        Assert.Equal("Усе додано", art.Count);
        Assert.Equal("Усе додано. Залишилось натиснути «Партію зварено»", art.Note);
    }

    [Fact]
    public void When_the_note_has_no_line_noun_Then_it_is_the_same_for_every_line()
    {
        var soap = BrewArt.For(CosmeticLine.Soap, SoapPlan().Plan, None, null);
        var perfume = BrewArt.For(CosmeticLine.Perfume, PerfumePlan().Plan, None, null);

        Assert.Equal(soap.Note, perfume.Note);
    }

    [Fact]
    public void When_the_last_ingredient_is_ticked_Then_the_picture_is_finished_at_once_with_every_layer_on()
    {
        var (plan, _) = SoapPlan();
        var ids = plan.Checklist.Select(i => i.Ingredient.Id).ToList();

        var almost = BrewArt.For(CosmeticLine.Soap, plan, ids.Take(ids.Count - 1).ToHashSet(), ids[^2]);
        var art = BrewArt.For(CosmeticLine.Soap, plan, ids.ToHashSet(), ids[^1]);

        Assert.False(almost.Finished);
        Assert.True(art.Finished);
        Assert.Equal("Мило готове", art.Title);
        Assert.Equal("Усе додано. Залишилось натиснути «Партію зварено»", art.Note);
        // Every role the recipe has is on; roles no category of the line plays (soap has no wick) stay off.
        var played = plan.Checklist.Concat(plan.Reusable).Select(i => i.Category.Art).ToHashSet();
        Assert.All(art.Layers, l => Assert.Equal(played.Contains(l.Role), l.On));
        Assert.Equal(
            [ArtRole.Vessel, ArtRole.Fill, ArtRole.Tint, ArtRole.Scent, ArtRole.Inclusion, ArtRole.Wrap],
            art.Layers.Where(l => l.On).Select(l => l.Role));
        Assert.Equal(2, art.Layer(ArtRole.Tint).Colors.Count);
    }

    [Fact]
    public void When_a_perfume_is_finished_Then_it_says_so_in_the_words_of_perfume()
    {
        var (plan, _, _) = PerfumePlan();

        var ids = plan.Checklist.Select(i => i.Ingredient.Id).ToHashSet();

        var art = BrewArt.For(CosmeticLine.Perfume, plan, ids, ids.First());

        Assert.Equal("Парфуми готові", art.Title);
    }

    [Fact]
    public void When_a_finished_ingredient_is_unticked_Then_the_normal_picture_comes_back()
    {
        var (plan, _) = SoapPlan();
        var ids = plan.Checklist.Select(i => i.Ingredient.Id).ToHashSet();
        var removed = ids.First();
        ids.Remove(removed);

        var art = BrewArt.For(CosmeticLine.Soap, plan, ids, null);

        Assert.False(art.Finished);
        Assert.NotEqual("Мило готове", art.Title);
        Assert.Equal($"Додано {ids.Count} з {ids.Count + 1}", art.Count);
    }

    [Fact]
    public void When_the_plan_is_empty_Then_the_picture_still_has_the_shape_of_the_line_and_is_not_finished()
    {
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Perfume, "Порожній", "", 0, 0, 1, null, []);

        var art = BrewArt.For(CosmeticLine.Perfume, BrewPlan.For(recipe, Lookup()), None, null);

        Assert.Equal(ArtShape.Bottle, art.Shape);
        Assert.False(art.Finished);
    }

    [Fact]
    public void When_an_id_is_not_on_the_checklist_Then_it_is_ignored()
    {
        var (plan, _) = SoapPlan();

        var art = BrewArt.For(CosmeticLine.Soap, plan, new HashSet<Guid> { Guid.NewGuid() }, null);

        Assert.Equal("Ще нічого не додано", art.Title);
    }
}

public class CandleBrewArtTests
{
    private static readonly IReadOnlySet<Guid> None = new HashSet<Guid>();

    private static (BrewPlan Plan, IngredientDto[] All) Plan()
    {
        const CosmeticLine line = CosmeticLine.Candle;
        IngredientDto[] all =
        [
            Ing(CategoryKey.Container, MeasureUnit.Piece, capacity: 170),
            Ing(CategoryKey.Wick, MeasureUnit.Piece),
            Ing(CategoryKey.Wax, MeasureUnit.Gram),
            Ing(CategoryKey.Dye, MeasureUnit.Gram),
            Ing(CategoryKey.CandleFragrance, MeasureUnit.Gram),
            Ing(CategoryKey.Decor, MeasureUnit.Gram),
            Ing(CategoryKey.Packaging, MeasureUnit.Piece),
        ];
        var recipe = new RecipeDto(Guid.NewGuid(), line, "Свічка", "", 170, 0, 4, null,
            [.. all.Select(i => new RecipeItemDto(i.Id, 1))]);
        return (BrewPlan.For(recipe, Lookup(all)), all);
    }

    private static Guid IdOf(IngredientDto[] all, CategoryKey key) => all.First(i => i.Category == key).Id;

    [Fact]
    public void When_a_candle_is_read_Then_the_picture_is_a_jar_and_the_roles_follow_the_categories()
    {
        var (plan, _) = Plan();

        var art = BrewArt.For(CosmeticLine.Candle, plan, None, null);

        Assert.Equal(ArtShape.Jar, art.Shape);
        Assert.Equal(
            [ArtRole.Vessel, ArtRole.Vessel, ArtRole.Wick, ArtRole.Fill, ArtRole.Tint, ArtRole.Scent, ArtRole.Decor, ArtRole.Wrap, ArtRole.None],
            Categories.For(CosmeticLine.Candle).Select(c => c.Art));
    }

    [Fact]
    public void When_nothing_is_ticked_Then_the_container_is_not_drawn_because_it_is_on_the_checklist()
    {
        var (plan, all) = Plan();
        var container = IdOf(all, CategoryKey.Container);

        var before = BrewArt.For(CosmeticLine.Candle, plan, None, null);
        var after = BrewArt.For(CosmeticLine.Candle, plan, new HashSet<Guid> { container }, container);

        Assert.Empty(plan.Reusable);
        Assert.Contains(plan.Checklist, i => i.Category.Key == CategoryKey.Container);
        Assert.All(before.Layers, l => Assert.False(l.On, l.Role.ToString()));
        Assert.True(after.Layer(ArtRole.Vessel).On);
        Assert.Equal("Ємність на місці", after.Title);
    }

    [Fact]
    public void When_the_wick_and_decor_are_ticked_without_wax_Then_their_layers_are_on_and_the_fill_is_not()
    {
        var (plan, all) = Plan();
        var ticked = new HashSet<Guid> { IdOf(all, CategoryKey.Wick), IdOf(all, CategoryKey.Decor) };

        var art = BrewArt.For(CosmeticLine.Candle, plan, ticked, IdOf(all, CategoryKey.Decor));

        Assert.True(art.Layer(ArtRole.Wick).On);
        Assert.True(art.Layer(ArtRole.Decor).On);
        Assert.False(art.Layer(ArtRole.Fill).On);
        Assert.Equal("Декор на поверхні", art.Title);
    }

    [Fact]
    public void When_a_candle_is_finished_Then_every_layer_is_on_and_it_says_the_candle_is_ready()
    {
        var (plan, _) = Plan();

        var ids = plan.Checklist.Select(i => i.Ingredient.Id).ToHashSet();

        var art = BrewArt.For(CosmeticLine.Candle, plan, ids, ids.First());

        var played = Categories.For(CosmeticLine.Candle).Select(c => c.Art).ToHashSet();
        Assert.All(art.Layers, l => Assert.Equal(played.Contains(l.Role), l.On));
        Assert.True(art.Layer(ArtRole.Wick).On);
        Assert.Equal("Свічка готова", art.Title);
        Assert.True(art.Finished);
    }

    [Fact]
    public void When_everything_is_ticked_Then_the_note_names_the_candle_finish_button()
    {
        var (plan, _) = Plan();
        var ids = plan.Checklist.Select(i => i.Ingredient.Id).ToHashSet();

        var art = BrewArt.For(CosmeticLine.Candle, plan, ids, ids.First());

        Assert.Equal("Усе додано. Залишилось натиснути «Партію виготовлено»", art.Note);
    }
}
