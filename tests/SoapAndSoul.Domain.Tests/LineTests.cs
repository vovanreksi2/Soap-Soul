using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class LineTests
{
    [Fact]
    public void When_lines_are_defined_Then_each_has_one_definition_with_its_own_slug()
    {
        Assert.Equal(Enum.GetValues<CosmeticLine>().Order(), Categories.Lines.Select(l => l.Line).Order());
        Assert.Equal(Categories.Lines.Count, Categories.Lines.Select(l => l.Slug).Distinct().Count());
        Assert.All(Categories.Lines, l => Assert.Contains(l.Categories, c => c.Key == l.Base));
        Assert.All(Categories.Lines, l => Assert.All(l.Categories, c => Assert.Equal(l.Line, c.Line)));
    }

    [Fact]
    public void When_lines_are_defined_Then_no_slug_is_a_reserved_screen_name()
    {
        // /pantry is «Комора»; a line with that slug would be taken for it.
        Assert.DoesNotContain(Categories.Lines, l => l.Slug is "pantry");
    }

    [Fact]
    public void When_line_words_are_read_Then_soap_is_boiled_and_perfume_is_mixed()
    {
        Assert.Equal(new LineWords("Зварити", "Варіння", "Варили", "Партію зварено", "Мило готове", "ph-cooking-pot"), Categories.Line(CosmeticLine.Soap).Words);
        Assert.Equal(new LineWords("Змішати", "Змішування", "Змішували", "Партію змішано", "Парфуми готові", "ph-eyedropper"), Categories.Line(CosmeticLine.Perfume).Words);
    }

    [Fact]
    public void When_line_words_are_read_Then_a_candle_is_made()
    {
        Assert.Equal(new LineWords("Виготовити", "Виготовлення", "Виготовляли", "Партію виготовлено", "Свічка готова", "ph-flame"), Categories.Line(CosmeticLine.Candle).Words);
        Assert.Equal(("candle", "Свічки", "ph-fire", CategoryKey.Wax, MeasureUnit.Gram, "Місткість (г)", ArtShape.Jar),
            (Categories.Line(CosmeticLine.Candle).Slug, Categories.Line(CosmeticLine.Candle).Label, Categories.Line(CosmeticLine.Candle).Icon,
                Categories.Line(CosmeticLine.Candle).Base, Categories.Line(CosmeticLine.Candle).CapacityUnit,
                Categories.Line(CosmeticLine.Candle).CapacityLabel, Categories.Line(CosmeticLine.Candle).Shape));
    }

    [Fact]
    public void When_lines_are_read_Then_only_candles_have_no_weight_of_a_piece()
    {
        var candle = Categories.Line(CosmeticLine.Candle);
        Assert.Equal((false, null), (candle.HasWeight, candle.Measure));
        Assert.Equal((true, "Вага"), (Categories.Line(CosmeticLine.Soap).HasWeight, Categories.Line(CosmeticLine.Soap).Measure));
        Assert.Equal((true, "Об’єм"), (Categories.Line(CosmeticLine.Perfume).HasWeight, Categories.Line(CosmeticLine.Perfume).Measure));
    }

    [Fact]
    public void When_a_line_has_no_weight_Then_none_of_its_vessels_speaks_of_a_weight()
    {
        // Every vessel (container and mold alike) of a weightless line: its hint and the form's capacity label.
        var weightless = Categories.Lines.Where(l => !l.HasWeight).ToList();
        var vessels = weightless.SelectMany(l => l.Categories.Where(c => c.HasCapacity)).ToList();

        Assert.Equal([CosmeticLine.Candle], weightless.Select(l => l.Line));
        Assert.Equal([CategoryKey.Container, CategoryKey.CandleMold], vessels.Select(c => c.Key));
        Assert.All(vessels, c => Assert.DoesNotContain("ваг", c.Hint, StringComparison.OrdinalIgnoreCase));
        Assert.All(weightless, l => Assert.DoesNotContain("ваг", l.CapacityLabel, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(CosmeticLine.Candle, 170, null)]
    [InlineData(CosmeticLine.Candle, null, null)]
    [InlineData(CosmeticLine.Soap, 71, 71)]
    [InlineData(CosmeticLine.Soap, null, 0)]
    [InlineData(CosmeticLine.Perfume, 30, 30)]
    public void When_a_weight_is_kept_for_a_line_Then_a_candle_keeps_none_and_the_others_keep_it_or_zero(CosmeticLine line, int? given, int? kept) =>
        Assert.Equal(kept, Categories.Line(line).WeightOf(given));

    [Fact]
    public void When_lines_are_listed_Then_candles_come_first_then_soap_then_perfume()
    {
        Assert.Equal([CosmeticLine.Candle, CosmeticLine.Soap, CosmeticLine.Perfume], Categories.Lines.Select(l => l.Line));
        Assert.Equal(
            [CategoryKey.Container, CategoryKey.CandleMold, CategoryKey.Wick, CategoryKey.Wax, CategoryKey.Dye, CategoryKey.CandleFragrance, CategoryKey.Packaging, CategoryKey.Tools],
            Categories.For(CosmeticLine.Candle).Select(c => c.Key));
    }

    [Theory]
    [InlineData(CategoryKey.Fragrance, new[] { CosmeticLine.Soap, CosmeticLine.Perfume })]
    [InlineData(CategoryKey.Packaging, new[] { CosmeticLine.Candle, CosmeticLine.Soap })]
    [InlineData(CategoryKey.CandleFragrance, new[] { CosmeticLine.Candle })]
    [InlineData(CategoryKey.Mold, new[] { CosmeticLine.Soap })]
    [InlineData(CategoryKey.Bottle, new[] { CosmeticLine.Perfume })]
    [InlineData(CategoryKey.Wax, new[] { CosmeticLine.Candle })]
    [InlineData(CategoryKey.Tools, new[] { CosmeticLine.Candle, CosmeticLine.Soap, CosmeticLine.Perfume })]
    [InlineData(CategoryKey.AdditionalMaterials, new[] { CosmeticLine.Soap })]
    public void When_the_lines_of_a_category_are_read_Then_they_follow_the_mapping_in_display_order(CategoryKey key, CosmeticLine[] lines) =>
        Assert.Equal(lines, Categories.LinesOf(key));

    [Fact]
    public void When_every_category_is_looked_up_Then_each_is_used_by_a_line_and_an_undefined_key_by_none()
    {
        Assert.All(CurrentKeys(), k => Assert.NotEmpty(Categories.LinesOf(k)));
        Assert.Null(Categories.Definition((CategoryKey)999));
        Assert.Empty(Categories.LinesOf((CategoryKey)999));
    }

    [Fact]
    public void When_the_removed_decor_is_looked_up_Then_it_is_the_only_obsolete_key_and_no_line_defines_it()
    {
#pragma warning disable CS0618 // the removed category is what is checked
        const CategoryKey decor = CategoryKey.Decor;
#pragma warning restore CS0618

        Assert.Equal([decor], Enum.GetValues<CategoryKey>().Where(IsObsolete));
        Assert.Null(Categories.Definition(decor));
        Assert.Empty(Categories.LinesOf(decor));
        Assert.All(Categories.Lines, l => Assert.Null(Categories.Find(l.Line, decor)));
    }

    [Fact]
    public void When_categories_are_listed_Then_exactly_wax_dye_and_candle_fragrance_are_typed_by_hand_and_none_has_a_capacity()
    {
        var byHand = Categories.Lines.SelectMany(l => l.Categories).Where(c => c.AmountByHand).ToList();

        Assert.Equal(
            new[] { CategoryKey.CandleFragrance, CategoryKey.Dye, CategoryKey.Wax }.Order(),
            byHand.Select(c => c.Key).Distinct().Order());
        Assert.DoesNotContain(byHand, c => c.HasCapacity);
    }

    [Fact]
    public void When_a_category_is_shared_by_lines_Then_it_means_the_same_thing_in_each()
    {
        var shared = Categories.Lines.SelectMany(l => l.Categories).GroupBy(c => c.Key).Where(g => g.Count() > 1).ToList();

        Assert.NotEmpty(shared);
        foreach (var group in shared)
        {
            var first = group.First();
            Assert.All(group, c =>
            {
                Assert.Equal(first.Label, c.Label);
                Assert.Equal(first.Icon, c.Icon);
                Assert.Equal(first.Units, c.Units);
                Assert.Equal(first.HasCapacity, c.HasCapacity);
                Assert.Equal(first.Amortized, c.Amortized);
                Assert.Equal(first.PerBatch, c.PerBatch);
                Assert.Equal(first.AmountByHand, c.AmountByHand);
                Assert.Equal(first.Single, c.Single);
                Assert.Equal(Palette.UsesColor(first.Art), Palette.UsesColor(c.Art));
            });
        }
    }

    [Fact]
    public void When_a_category_has_a_capacity_Then_exactly_one_line_uses_it_because_the_form_takes_its_unit_from_that_line()
    {
        foreach (var key in Categories.Lines.SelectMany(l => l.Categories).Where(c => c.HasCapacity).Select(c => c.Key).Distinct())
            Assert.Single(Categories.LinesOf(key));
    }

    [Fact]
    public void When_line_hues_are_read_Then_candles_are_yellow_soap_is_blue_and_perfume_is_pink()
    {
        Assert.Equal(70, Categories.Line(CosmeticLine.Candle).Hue);
        Assert.Equal(200, Categories.Line(CosmeticLine.Soap).Hue);
        Assert.Equal(330, Categories.Line(CosmeticLine.Perfume).Hue);
    }

    [Fact]
    public void When_line_hues_are_compared_Then_each_is_at_least_60_degrees_from_every_other()
    {
        var hues = Categories.Lines.Select(l => l.Hue).ToList();
        Assert.All(hues, h => Assert.InRange(h, 0, 359));
        foreach (var a in hues)
            foreach (var b in hues.Where(other => other != a))
            {
                var apart = Math.Min(Math.Abs(a - b), 360 - Math.Abs(a - b));
                Assert.True(apart >= 60, $"Hues {a} and {b} are only {apart} degrees apart.");
            }
        Assert.Equal(hues.Count, hues.Distinct().Count());
    }

    [Fact]
    public void When_the_line_is_unknown_Then_it_throws_instead_of_falling_back() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Categories.Line((CosmeticLine)99));

    [Fact]
    public void When_required_slots_are_empty_Then_they_are_listed_in_order()
    {
        var mold = Ing(CategoryKey.Mold, MeasureUnit.Piece);
        var fragrance = Ing(CategoryKey.Fragrance, MeasureUnit.Drop);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 100, 0, 1, null,
            [new(mold.Id, 1), new(fragrance.Id, 5), new(Guid.NewGuid(), 1)]); // the last one is unknown

        var missing = Categories.MissingRequired(recipe, Lookup(mold, fragrance));

        // The fragrance fills the «one of» group, so only single required categories are missing.
        Assert.Equal([CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Packaging], missing.Select(r => Assert.Single(r.Categories).Key));
    }

    [Theory]
    [InlineData(CosmeticLine.Soap)]
    [InlineData(CosmeticLine.Perfume)]
    [InlineData(CosmeticLine.Candle)]
    public void When_a_recipe_has_every_required_category_and_one_of_each_group_Then_nothing_is_missing(CosmeticLine line)
    {
        var items = Categories.Requirements(line)
            .Select(r => Ing(r.Categories[0].Key, r.Categories[0].DefaultUnit)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), line, "Рецепт", "", 30, 0, 1, null,
            [.. items.Select(i => new RecipeItemDto(i.Id, 1))]);

        Assert.Empty(Categories.MissingRequired(recipe, Lookup(items)));
    }

    [Fact]
    public void When_a_candle_has_nothing_Then_the_required_slots_are_listed_in_order()
    {
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Candle, "Свічка", "", 100, 0, 1, null, []);

        var missing = Categories.MissingRequired(recipe, Lookup());

        Assert.Equal([[CategoryKey.Container, CategoryKey.CandleMold], [CategoryKey.Wick], [CategoryKey.Wax], [CategoryKey.CandleFragrance], [CategoryKey.Packaging]],
            missing.Select(r => r.Categories.Select(c => c.Key).ToArray()));
    }

    [Fact]
    public void When_a_perfume_is_full_Then_nothing_is_missing()
    {
        var items = Categories.For(CosmeticLine.Perfume).Where(c => c.Required)
            .Select(c => Ing(c.Key, c.DefaultUnit)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Perfume, "Парфум", "", 30, 0, 1, null,
            [.. items.Select(i => new RecipeItemDto(i.Id, 1))]);

        Assert.Empty(Categories.MissingRequired(recipe, Lookup(items)));
    }

    [Theory]
    // Soap's fragrance and essential oil are a «one of» group: both sit with the required slots while neither is chosen; the
    // chosen one keeps its place and the other becomes an empty optional slot.
    [InlineData(CosmeticLine.Soap, new CategoryKey[0],
        new[] { CategoryKey.Mold, CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Fragrance, CategoryKey.EssentialOil, CategoryKey.Packaging,
            CategoryKey.Extract, CategoryKey.AdditionalMaterials, CategoryKey.Tools })]
    [InlineData(CosmeticLine.Soap, new[] { CategoryKey.Mold, CategoryKey.Fragrance, CategoryKey.SoapBase, CategoryKey.Packaging },
        new[] { CategoryKey.Mold, CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Fragrance, CategoryKey.Packaging,
            CategoryKey.Extract, CategoryKey.EssentialOil, CategoryKey.AdditionalMaterials, CategoryKey.Tools })]
    [InlineData(CosmeticLine.Soap, new[] { CategoryKey.Tools, CategoryKey.Pigment, CategoryKey.EssentialOil, CategoryKey.Tools },
        new[] { CategoryKey.Mold, CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.EssentialOil, CategoryKey.Packaging,
            CategoryKey.Tools, CategoryKey.Extract, CategoryKey.Fragrance, CategoryKey.AdditionalMaterials })]
    [InlineData(CosmeticLine.Soap, new[] { CategoryKey.AdditionalMaterials, CategoryKey.Extract },
        new[] { CategoryKey.Mold, CategoryKey.SoapBase, CategoryKey.Pigment, CategoryKey.Fragrance, CategoryKey.EssentialOil, CategoryKey.Packaging,
            CategoryKey.AdditionalMaterials, CategoryKey.Extract, CategoryKey.Tools })]
    [InlineData(CosmeticLine.Perfume, new[] { CategoryKey.Fragrance, CategoryKey.Bottle },
        new[] { CategoryKey.Bottle, CategoryKey.PerfumeBase, CategoryKey.Fragrance, CategoryKey.Tools })]
    [InlineData(CosmeticLine.Candle, new[] { CategoryKey.Container, CategoryKey.Tools, CategoryKey.Wax, CategoryKey.Dye, CategoryKey.Tools },
        new[] { CategoryKey.Container, CategoryKey.Wick, CategoryKey.Wax, CategoryKey.CandleFragrance, CategoryKey.Packaging, CategoryKey.Tools, CategoryKey.Dye, CategoryKey.CandleMold })]
    [InlineData(CosmeticLine.Candle, new[] { CategoryKey.CandleMold, CategoryKey.Dye },
        new[] { CategoryKey.CandleMold, CategoryKey.Wick, CategoryKey.Wax, CategoryKey.CandleFragrance, CategoryKey.Packaging, CategoryKey.Dye, CategoryKey.Container, CategoryKey.Tools })]
    public void When_slots_are_ordered_Then_required_come_first_and_optional_ones_follow_in_the_order_they_were_added(
        CosmeticLine line, CategoryKey[] added, CategoryKey[] expected)
    {
        var items = added.Select(key => Ing(key, MeasureUnit.Piece)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), line, "Рецепт", "", 100, 0, 1, null,
            [new(Guid.NewGuid(), 1), .. items.Select(i => new RecipeItemDto(i.Id, 1))]); // the first one is unknown

        Assert.Equal(expected, Categories.SlotOrder(recipe, Lookup(items)).Select(s => s.Category.Key));
    }

    [Fact]
    public void When_groups_are_defined_Then_each_has_two_or_more_members_of_its_line_none_required_and_a_key_is_in_one_group()
    {
        Assert.All(Categories.Lines, l =>
        {
            Assert.All(l.OneOf, group =>
            {
                Assert.True(group.Count >= 2, $"A group of {l.Line} has fewer than two members.");
                Assert.Equal(group.Count, group.Distinct().Count());
                Assert.All(group, key => Assert.False(Assert.Single(l.Categories, c => c.Key == key).Required, $"{key} is required on its own."));
            });
            var keys = l.OneOf.SelectMany(g => g).ToList();
            Assert.Equal(keys.Count, keys.Distinct().Count());
        });
    }

    [Fact]
    public void When_the_soap_requirements_are_read_Then_fragrance_or_essential_oil_is_one_group_in_line_order()
    {
        Assert.Equal([[CategoryKey.Fragrance, CategoryKey.EssentialOil]], Categories.Line(CosmeticLine.Soap).OneOf);
        Assert.Equal(
            [[CategoryKey.Mold], [CategoryKey.SoapBase], [CategoryKey.Pigment], [CategoryKey.Fragrance, CategoryKey.EssentialOil], [CategoryKey.Packaging]],
            Categories.Requirements(CosmeticLine.Soap).Select(r => r.Categories.Select(c => c.Key).ToArray()));
        Assert.Equal([CategoryKey.Fragrance, CategoryKey.EssentialOil], Categories.GroupOf(CosmeticLine.Soap, CategoryKey.EssentialOil));
        // A shared key is grouped per line: perfume's fragrance is simply required.
        Assert.Null(Categories.GroupOf(CosmeticLine.Perfume, CategoryKey.Fragrance));
        Assert.True(Categories.Get(CosmeticLine.Perfume, CategoryKey.Fragrance).Required);
        Assert.All(Categories.Lines.Where(l => l.Line is CosmeticLine.Perfume), l => Assert.Empty(l.OneOf));
    }

    [Fact]
    public void When_a_soap_has_neither_a_fragrance_nor_an_essential_oil_Then_the_group_is_one_missing_entry_named_with_або()
    {
        var items = Categories.For(CosmeticLine.Soap).Where(c => c.Required).Select(c => Ing(c.Key, c.DefaultUnit)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 100, 0, 1, null, [.. items.Select(i => new RecipeItemDto(i.Id, 1))]);

        var missing = Assert.Single(Categories.MissingRequired(recipe, Lookup(items)));

        Assert.True(missing.IsGroup);
        Assert.Equal([CategoryKey.Fragrance, CategoryKey.EssentialOil], missing.Categories.Select(c => c.Key));
    }

    [Theory]
    [InlineData(CategoryKey.Fragrance)]
    [InlineData(CategoryKey.EssentialOil)]
    public void When_a_soap_has_either_aroma_Then_the_group_is_not_missing(CategoryKey aroma)
    {
        var items = Categories.For(CosmeticLine.Soap).Where(c => c.Required).Append(Categories.Get(CosmeticLine.Soap, aroma))
            .Select(c => Ing(c.Key, c.DefaultUnit)).ToArray();
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 100, 0, 1, null, [.. items.Select(i => new RecipeItemDto(i.Id, 1))]);

        Assert.Empty(Categories.MissingRequired(recipe, Lookup(items)));
    }

    [Fact]
    public void When_the_aroma_group_is_empty_Then_both_members_are_needed_and_once_one_is_chosen_the_other_is_optional()
    {
        static Dictionary<CategoryKey, bool> NeededOf(params IngredientDto[] items) =>
            Categories.SlotOrder(new RecipeDto(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 100, 0, 1, null, [.. items.Select(i => new RecipeItemDto(i.Id, 1))]), Lookup(items))
                .ToDictionary(s => s.Category.Key, s => s.Needed);

        var empty = NeededOf();
        Assert.True(empty[CategoryKey.Fragrance]);
        Assert.True(empty[CategoryKey.EssentialOil]);
        Assert.True(empty[CategoryKey.Mold]);
        Assert.False(empty[CategoryKey.Extract]);

        var withOil = NeededOf(Ing(CategoryKey.EssentialOil, MeasureUnit.Drop));
        Assert.False(withOil[CategoryKey.Fragrance]);
        Assert.False(withOil[CategoryKey.EssentialOil]); // filled: it shows because it holds something
        Assert.True(withOil[CategoryKey.Mold]);
    }

    [Fact]
    public void When_consumables_are_looked_up_Then_every_line_lists_them_last_as_one_optional_per_batch_category_in_pieces_or_pairs()
    {
        Assert.All(Categories.Lines, l =>
        {
            var tools = Assert.Single(l.Categories, c => c.Key == CategoryKey.Tools);
            Assert.Same(tools, l.Categories[^1]);
            Assert.Equal("Витратні матеріали", tools.Label);
            Assert.False(tools.Required);
            Assert.True(tools.PerBatch);
            Assert.Equal([MeasureUnit.Piece, MeasureUnit.Pair], tools.Units);
            Assert.Contains("на партію", tools.Hint);
        });
    }

    [Fact]
    public void When_category_units_are_read_Then_they_follow_the_specification()
    {
        var expected = new Dictionary<CategoryKey, MeasureUnit[]>
        {
            [CategoryKey.Mold] = [MeasureUnit.Piece],
            [CategoryKey.SoapBase] = [MeasureUnit.Gram],
            [CategoryKey.Pigment] = [MeasureUnit.Drop, MeasureUnit.Milliliter, MeasureUnit.Gram],
            [CategoryKey.Extract] = [MeasureUnit.Milliliter, MeasureUnit.Gram],
            [CategoryKey.Fragrance] = [MeasureUnit.Drop, MeasureUnit.Milliliter],
            [CategoryKey.EssentialOil] = [MeasureUnit.Drop, MeasureUnit.Milliliter],
            [CategoryKey.AdditionalMaterials] = [MeasureUnit.Piece],
            [CategoryKey.Packaging] = [MeasureUnit.Piece],
            [CategoryKey.Tools] = [MeasureUnit.Piece, MeasureUnit.Pair],
            [CategoryKey.Bottle] = [MeasureUnit.Piece],
            [CategoryKey.PerfumeBase] = [MeasureUnit.Milliliter],
            [CategoryKey.Container] = [MeasureUnit.Piece],
            [CategoryKey.CandleMold] = [MeasureUnit.Piece],
            [CategoryKey.Wick] = [MeasureUnit.Piece],
            [CategoryKey.Wax] = [MeasureUnit.Gram],
            [CategoryKey.Dye] = [MeasureUnit.Gram],
            [CategoryKey.CandleFragrance] = [MeasureUnit.Gram],
        };

        Assert.Equal(CurrentKeys().Order(), expected.Keys.Order());
        // Every line that lists a category gives it the same units (the first one is the form's default).
        Assert.All(Categories.Lines.SelectMany(l => l.Categories), c => Assert.Equal(expected[c.Key], c.Units));
        Assert.Equal(MeasureUnit.Drop, Categories.Get(CosmeticLine.Perfume, CategoryKey.Fragrance).DefaultUnit);
        Assert.Equal(MeasureUnit.Milliliter, Categories.Get(CosmeticLine.Soap, CategoryKey.Extract).DefaultUnit);
        Assert.False(Categories.Get(CosmeticLine.Soap, CategoryKey.Extract).Required);
    }

    [Fact]
    public void When_additional_materials_are_looked_up_Then_soap_alone_has_them_optional_in_pieces_before_packaging()
    {
        var soap = Categories.For(CosmeticLine.Soap).Select(c => c.Key).ToList();
        var materials = Categories.Get(CosmeticLine.Soap, CategoryKey.AdditionalMaterials);

        Assert.Equal([CosmeticLine.Soap], Categories.LinesOf(CategoryKey.AdditionalMaterials));
        Assert.Equal(soap.IndexOf(CategoryKey.EssentialOil) + 1, soap.IndexOf(CategoryKey.AdditionalMaterials));
        Assert.Equal(soap.IndexOf(CategoryKey.Packaging) - 1, soap.IndexOf(CategoryKey.AdditionalMaterials));
        Assert.Equal(("Додаткові матеріали", "ph-puzzle-piece", "Люфа… Можна кілька.", "Додаткові матеріали на місці"),
            (materials.Label, materials.Icon, materials.Hint, materials.Caption));
        Assert.Equal([MeasureUnit.Piece], materials.Units);
        Assert.False(materials.Required);
        Assert.False(materials.Single);
        Assert.False(materials.PerBatch);
        Assert.False(materials.HasCapacity);
        Assert.False(materials.Amortized);
        Assert.Equal(ArtRole.None, materials.Art);
        Assert.Empty(materials.TagFilters);
        Assert.Null(Categories.ExclusiveWith(CosmeticLine.Soap, CategoryKey.AdditionalMaterials));
    }

    [Fact]
    public void When_the_candle_mold_is_read_Then_it_is_an_optional_amortized_single_vessel_that_excludes_the_container()
    {
        var mold = Categories.Get(CosmeticLine.Candle, CategoryKey.CandleMold);

        Assert.Equal(("Форма", "ph-shapes", false, true, true, true, ArtRole.Vessel), (mold.Label, mold.Icon, mold.Required, mold.Single, mold.HasCapacity, mold.Amortized, mold.Art));
        Assert.Equal([MeasureUnit.Piece], mold.Units);
        Assert.Equal([[CategoryKey.Container, CategoryKey.CandleMold]], Categories.Line(CosmeticLine.Candle).OneOf);
        Assert.False(Categories.Get(CosmeticLine.Candle, CategoryKey.Container).Required);
        Assert.Equal(CategoryKey.Container, Categories.ExclusiveWith(CosmeticLine.Candle, CategoryKey.CandleMold));
        Assert.Equal(CategoryKey.CandleMold, Categories.ExclusiveWith(CosmeticLine.Candle, CategoryKey.Container));
    }

    [Fact]
    public void When_a_candle_vessel_hint_is_read_Then_it_follows_the_wax_and_never_a_candle_weight()
    {
        // A candle has no weight (decision 18): the vessel's capacity sets only the wax.
        var vessels = Categories.For(CosmeticLine.Candle).Where(c => c.HasCapacity).ToList();

        Assert.Equal([CategoryKey.Container, CategoryKey.CandleMold], vessels.Select(c => c.Key));
        Assert.All(vessels, c =>
        {
            Assert.Contains("Віск підлаштується", c.Hint);
            Assert.DoesNotContain("ваг", c.Hint, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void When_exclusivity_is_read_Then_it_is_symmetric_within_a_line_and_soap_keeps_the_aromas()
    {
        Assert.All(Categories.Lines.SelectMany(l => l.Categories), c =>
        {
            if (c.ExclusiveWith is not { } other) return;
            Assert.Equal(c.Key, Categories.Find(c.Line, other)?.ExclusiveWith);
        });
        Assert.Equal(CategoryKey.EssentialOil, Categories.ExclusiveWith(CosmeticLine.Soap, CategoryKey.Fragrance));
        Assert.Equal(CategoryKey.Fragrance, Categories.ExclusiveWith(CosmeticLine.Soap, CategoryKey.EssentialOil));
        Assert.Null(Categories.ExclusiveWith(CosmeticLine.Perfume, CategoryKey.Fragrance));
    }

    [Theory]
    [InlineData(CategoryKey.Container)]
    [InlineData(CategoryKey.CandleMold)]
    public void When_a_candle_has_a_container_or_a_mold_Then_the_group_is_not_missing_and_the_other_goes_to_extras(CategoryKey vessel)
    {
        var item = Ing(vessel, MeasureUnit.Piece, capacity: 100);
        var recipe = new RecipeDto(Guid.NewGuid(), CosmeticLine.Candle, "Свічка", "", 100, 0, 1, null, [new(item.Id, 1)]);

        var missing = Categories.MissingRequired(recipe, Lookup(item));
        var slots = Categories.SlotOrder(recipe, Lookup(item));

        Assert.DoesNotContain(missing, r => r.Categories.Any(c => c.Key == vessel));
        Assert.Equal(vessel, slots[0].Category.Key);
        Assert.DoesNotContain(slots.Where(s => s.Needed), s => s.Category.Key is CategoryKey.Container or CategoryKey.CandleMold);
    }
}
