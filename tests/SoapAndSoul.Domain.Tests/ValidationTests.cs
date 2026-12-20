using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;
using static SoapAndSoul.Domain.Tests.TestData;

namespace SoapAndSoul.Domain.Tests;

public class ValidationTests
{
    private static RecipeDto Recipe(params RecipeItemDto[] items) =>
        new(Guid.NewGuid(), CosmeticLine.Soap, "Мило", "", 100, 30, 1, null, items);

    [Fact]
    public void When_an_ingredient_is_valid_Then_it_passes() =>
        Assert.True(IngredientValidator.Validate(Ing(CategoryKey.Pigment, MeasureUnit.Drop, typical: 3, qty: 10, price: 90)).IsValid);

    private static PackDto Pack(bool chosen = true, decimal qty = 50, decimal price = 165, PackSourceDto? source = null) =>
        new(Guid.NewGuid(), qty, price, chosen, source);

    private static IngredientDto WithPacks(params PackDto[] packs) =>
        Ing(CategoryKey.Fragrance, MeasureUnit.Drop, typical: 5) with { Packs = packs };

    private static PackSourceDto Source(string site = "aromasoap.com.ua", string url = "https://www.aromasoap.com.ua/ua/x.html") =>
        new(site, url, DateTimeOffset.Parse("2026-09-29T00:00:00Z"));

    [Fact]
    public void When_there_are_no_packs_or_too_many_Then_it_is_invalid()
    {
        Assert.Contains(nameof(IngredientDto.Packs), IngredientValidator.Validate(WithPacks()).Keys);
        var many = Enumerable.Range(0, 31).Select(i => Pack(chosen: i == 0)).ToArray();
        Assert.Contains(nameof(IngredientDto.Packs), IngredientValidator.Validate(WithPacks(many)).Keys);
        Assert.True(IngredientValidator.Validate(WithPacks(many[..30])).IsValid);
    }

    [Fact]
    public void When_not_exactly_one_pack_is_chosen_Then_it_is_invalid()
    {
        Assert.False(IngredientValidator.Validate(WithPacks(Pack(false), Pack(false))).IsValid);
        Assert.False(IngredientValidator.Validate(WithPacks(Pack(), Pack())).IsValid);
        Assert.True(IngredientValidator.Validate(WithPacks(Pack(false), Pack())).IsValid);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    [InlineData(-1, 10)]
    public void When_a_pack_has_no_quantity_or_price_Then_it_is_invalid(double qty, double price) =>
        Assert.Contains(nameof(IngredientDto.Packs), IngredientValidator.Validate(WithPacks(Pack(qty: (decimal)qty, price: (decimal)price))).Keys);

    [Fact]
    public void When_two_packs_share_an_id_Then_it_is_invalid()
    {
        var a = Pack();
        Assert.False(IngredientValidator.Validate(WithPacks(a, a with { Chosen = false })).IsValid);
    }

    [Theory]
    [InlineData("aromasoap.com.ua", "https://www.aromasoap.com.ua/ua/x.html", true)]
    [InlineData("aromasoap.com.ua", "https://aromasoap.com.ua/x", true)]
    [InlineData("aromasoap.com.ua", "http://www.aromasoap.com.ua/x", false)]
    [InlineData("aromasoap.com.ua", "https://evil.example/x", false)]
    [InlineData("aromasoap.com.ua", "https://aromasoap.com.ua.evil.example/x", false)]
    [InlineData("aromasoap.com.ua", "https://user@aromasoap.com.ua/x", false)]
    [InlineData("aromasoap.com.ua", "https://aromasoap.com.ua:8443/x", false)]
    [InlineData("aromasoap.com.ua", "javascript:alert(1)", false)]
    [InlineData("aromasoap.com.ua", "/relative", false)]
    [InlineData("AromaSoap.com.ua", "https://aromasoap.com.ua/x", false)]
    [InlineData("https://aromasoap.com.ua", "https://aromasoap.com.ua/x", false)]
    [InlineData("localhost", "https://localhost/x", false)]
    [InlineData("aromasoap.com.ua/x", "https://aromasoap.com.ua/x", false)]
    public void When_a_pack_has_a_source_Then_only_a_plain_host_with_an_https_url_on_it_is_valid(string site, string url, bool valid) =>
        Assert.Equal(valid, PackSource.IsValid(Source(site, url)));

    [Fact]
    public void When_a_pack_has_an_invalid_source_Then_the_ingredient_is_still_valid() =>
        Assert.True(IngredientValidator.Validate(WithPacks(Pack(source: Source("aromasoap.com.ua", "javascript:alert(1)")))).IsValid);

    [Fact]
    public void When_a_mold_has_no_capacity_Then_it_is_invalid()
    {
        var errors = IngredientValidator.Validate(Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: null));
        Assert.Contains(nameof(IngredientDto.Capacity), errors.Keys);
    }

    [Theory]
    [InlineData(MeasureUnit.Piece, true)]
    [InlineData(MeasureUnit.Pair, true)]
    [InlineData(MeasureUnit.Gram, false)]
    public void When_a_consumable_has_a_unit_Then_only_pieces_and_pairs_are_valid(MeasureUnit unit, bool valid)
    {
        var errors = IngredientValidator.Validate(Ing(CategoryKey.Tools, unit, typical: 2, qty: 100, price: 250));

        Assert.Equal(valid, !errors.ContainsKey(nameof(IngredientDto.Unit)));
    }

    [Theory]
    [InlineData(CategoryKey.Wax, MeasureUnit.Gram)]
    [InlineData(CategoryKey.Dye, MeasureUnit.Gram)]
    [InlineData(CategoryKey.CandleFragrance, MeasureUnit.Gram)]
    public void When_the_amount_is_typed_by_hand_Then_a_zero_portion_is_valid_and_a_negative_one_is_not(CategoryKey key, MeasureUnit unit)
    {
        Assert.DoesNotContain(nameof(IngredientDto.TypicalAmount), IngredientValidator.Validate(Ing(key, unit, typical: 0, qty: 100, price: 250)).Keys);
        var errors = IngredientValidator.Validate(Ing(key, unit, typical: -1, qty: 100, price: 250));
        Assert.Equal("Порція не може бути від’ємною.", Assert.Single(errors[nameof(IngredientDto.TypicalAmount)]));
    }

    [Fact]
    public void When_a_soap_pigment_has_a_zero_portion_Then_it_is_still_invalid() =>
        Assert.Contains(nameof(IngredientDto.TypicalAmount), IngredientValidator.Validate(Ing(CategoryKey.Pigment, MeasureUnit.Gram, typical: 0, qty: 100, price: 250)).Keys);

    [Fact]
    public void When_a_pair_is_the_unit_of_a_pigment_Then_it_is_invalid() =>
        Assert.Contains(nameof(IngredientDto.Unit), IngredientValidator.Validate(Ing(CategoryKey.Pigment, MeasureUnit.Pair)).Keys);

    [Theory]
    [InlineData(CosmeticLine.Soap)]
    [InlineData(CosmeticLine.Perfume)]
    [InlineData(CosmeticLine.Candle)]
    public void When_a_recipe_holds_a_consumable_Then_every_line_accepts_it(CosmeticLine line)
    {
        var gloves = Ing(CategoryKey.Tools, MeasureUnit.Pair);
        var recipe = new RecipeDto(Guid.NewGuid(), line, "R", "", 100, 0, 1, null, [new(gloves.Id, 1)]);

        Assert.DoesNotContain(nameof(RecipeDto.Items), RecipeValidator.Validate(recipe, Lookup(gloves)).Keys);
    }

    [Fact]
    public void When_the_unit_does_not_belong_to_the_category_Then_it_is_invalid()
    {
        var errors = IngredientValidator.Validate(Ing(CategoryKey.SoapBase, MeasureUnit.Drop, typical: 100, qty: 1000));
        Assert.Contains(nameof(IngredientDto.Unit), errors.Keys);
    }

    [Theory]
    [InlineData(CategoryKey.Extract)]
    [InlineData(CategoryKey.Dye)]
    public void When_an_extract_or_candle_dye_is_in_drops_Then_the_unit_is_refused(CategoryKey category)
    {
        var errors = IngredientValidator.Validate(Ing(category, MeasureUnit.Drop, typical: 3, qty: 5, price: 150));

        Assert.Equal("Ця одиниця не підходить для категорії.", Assert.Single(errors[nameof(IngredientDto.Unit)]));
        Assert.Single(errors); // nothing else is wrong with it
    }

    [Theory]
    [InlineData(CategoryKey.Extract, MeasureUnit.Milliliter)]
    [InlineData(CategoryKey.Extract, MeasureUnit.Gram)]
    [InlineData(CategoryKey.Dye, MeasureUnit.Gram)]
    [InlineData(CategoryKey.Fragrance, MeasureUnit.Milliliter)]
    [InlineData(CategoryKey.EssentialOil, MeasureUnit.Milliliter)]
    [InlineData(CategoryKey.EssentialOil, MeasureUnit.Drop)]
    [InlineData(CategoryKey.AdditionalMaterials, MeasureUnit.Piece)]
    public void When_an_ingredient_is_in_a_unit_its_category_allows_Then_it_is_valid(CategoryKey category, MeasureUnit unit) =>
        Assert.True(IngredientValidator.Validate(Ing(category, unit, typical: 0.5m, qty: 10, price: 90)).IsValid);

    [Fact]
    public void When_a_fragrance_is_in_millilitres_Then_it_is_valid()
    {
        var fragrance = Ing(CategoryKey.Fragrance, MeasureUnit.Milliliter, typical: 1.5m, qty: 10, price: 140);

        Assert.True(IngredientValidator.Validate(fragrance).IsValid);
        foreach (var line in Categories.LinesOf(CategoryKey.Fragrance)) // soap and perfume alike
        {
            var recipe = new RecipeDto(Guid.NewGuid(), line, "Рецепт", "", 30, 0, 1, null, [new(fragrance.Id, 1.5m)]);
            Assert.True(RecipeValidator.Validate(recipe, Lookup(fragrance)).IsValid, line.ToString());
        }
    }

    [Fact]
    public void When_additional_materials_are_in_a_recipe_Then_soap_accepts_them_and_perfume_and_candles_do_not()
    {
        var luffa = Ing(CategoryKey.AdditionalMaterials, MeasureUnit.Piece);

        foreach (var line in Categories.Lines.Select(l => l.Line))
        {
            var recipe = new RecipeDto(Guid.NewGuid(), line, "Рецепт", "", 30, 0, 1, null, [new(luffa.Id, 2)]);
            Assert.Equal(line == CosmeticLine.Soap, RecipeValidator.Validate(recipe, Lookup(luffa)).IsValid);
        }
    }

    [Fact]
    public void When_additional_materials_get_a_colour_Then_it_is_refused_because_nothing_is_drawn() =>
        Assert.Contains(nameof(IngredientDto.Color),
            IngredientValidator.Validate(Ing(CategoryKey.AdditionalMaterials, MeasureUnit.Piece) with { Color = "#8E6AD8" }).Keys);

    [Fact]
    public void When_the_category_is_not_defined_by_any_line_Then_it_is_invalid()
    {
        // JSON accepts any integer for an enum, so an undefined key can reach the validator.
        var errors = IngredientValidator.Validate(Ing((CategoryKey)999, MeasureUnit.Piece));
        Assert.Equal("Невідома категорія.", Assert.Single(errors[nameof(IngredientDto.Category)]));
    }

    [Theory]
    [InlineData(MeasureUnit.Gram)]
    [InlineData(MeasureUnit.Piece)]
    public void When_an_ingredient_is_in_the_removed_candle_decor_Then_it_is_refused_as_an_unknown_category(MeasureUnit unit)
    {
#pragma warning disable CS0618 // a stale client can still send the removed category
        var errors = IngredientValidator.Validate(Ing(CategoryKey.Decor, unit, typical: 0));
#pragma warning restore CS0618
        Assert.Equal("Невідома категорія.", Assert.Single(errors[nameof(IngredientDto.Category)]));
    }

    [Theory]
    [InlineData(CategoryKey.Bottle, MeasureUnit.Piece)]
    [InlineData(CategoryKey.CandleFragrance, MeasureUnit.Gram)]
    [InlineData(CategoryKey.Fragrance, MeasureUnit.Drop)]
    public void When_the_category_is_used_by_any_line_Then_the_ingredient_is_valid_without_a_line(CategoryKey category, MeasureUnit unit) =>
        Assert.True(IngredientValidator.Validate(Ing(category, unit, capacity: category == CategoryKey.Bottle ? 30 : null)).IsValid);

    [Fact]
    public void When_a_soap_fragrance_is_in_a_perfume_recipe_Then_it_is_valid()
    {
        var fragrance = Ing(CategoryKey.Fragrance, MeasureUnit.Drop);
        var perfume = Recipe(new RecipeItemDto(fragrance.Id, 10)) with { Line = CosmeticLine.Perfume };

        Assert.True(RecipeValidator.Validate(perfume, Lookup(fragrance)).IsValid);
    }

    [Theory]
    [InlineData(CategoryKey.CandleFragrance, MeasureUnit.Gram)]
    [InlineData(CategoryKey.Bottle, MeasureUnit.Piece)]
    [InlineData(CategoryKey.Container, MeasureUnit.Piece)]
    public void When_an_ingredient_of_a_category_the_line_does_not_use_is_in_a_soap_recipe_Then_it_is_invalid(CategoryKey category, MeasureUnit unit)
    {
        var foreign = Ing(category, unit, capacity: category is CategoryKey.Bottle or CategoryKey.Container ? 30 : null);

        var errors = RecipeValidator.Validate(Recipe(new RecipeItemDto(foreign.Id, 1)), Lookup(foreign));

        Assert.Equal($"«{foreign.Name}» не підходить для цієї лінії.", Assert.Single(errors[nameof(RecipeDto.Items)]));
    }

    [Fact]
    public void When_a_recipe_has_two_molds_or_mixed_aromas_Then_it_is_invalid()
    {
        var m1 = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 100);
        var m2 = Ing(CategoryKey.Mold, MeasureUnit.Piece, capacity: 120);
        var f = Ing(CategoryKey.Fragrance, MeasureUnit.Drop);
        var e = Ing(CategoryKey.EssentialOil, MeasureUnit.Drop);

        var errors = RecipeValidator.Validate(Recipe(new(m1.Id, 1), new(m2.Id, 1), new(f.Id, 1), new(e.Id, 1)), Lookup(m1, m2, f, e));

        Assert.Equal(2, errors[nameof(RecipeDto.Items)].Length);
    }

    [Fact]
    public void When_a_recipe_has_unknown_or_foreign_ingredients_Then_it_is_invalid()
    {
        var bottle = Ing(CategoryKey.Bottle, MeasureUnit.Piece, capacity: 30);

        var errors = RecipeValidator.Validate(Recipe(new(bottle.Id, 1), new(Guid.NewGuid(), 1)), Lookup(bottle));

        Assert.Equal(2, errors[nameof(RecipeDto.Items)].Length);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(999, true)]
    [InlineData(0, false)]
    [InlineData(1000, false)]
    public void When_a_batch_count_is_checked_Then_it_must_be_between_1_and_999(int pieces, bool valid) =>
        Assert.Equal(valid, BatchValidator.Validate(new BatchRequest(pieces)).IsValid);

    [Fact]
    public void When_the_next_batch_is_proposed_Then_it_starts_from_the_last_batch_otherwise_the_recipe_count()
    {
        var recipe = Recipe() with { BatchSize = 6 };

        Assert.Equal(6, recipe.NextBatchSize());
        Assert.Equal(12, (recipe with { LastBatch = new RecipeBatchDto(Guid.NewGuid(), DateTimeOffset.UtcNow, 12) }).NextBatchSize());
    }

    [Fact]
    public void When_recency_is_computed_Then_the_newer_of_the_last_batch_and_the_creation_wins()
    {
        var created = new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);
        var recipe = Recipe() with { CreatedAt = created };

        Assert.Equal(created, recipe.RecentAt());
        Assert.Equal(created.AddDays(2), (recipe with { LastBatch = new(Guid.NewGuid(), created.AddDays(2), 6) }).RecentAt());
        // A variant created today counts as recent even though its source was made earlier.
        Assert.Equal(created, (recipe with { LastBatch = new(Guid.NewGuid(), created.AddDays(-5), 6) }).RecentAt());
        Assert.Equal(DateTimeOffset.MinValue, (recipe with { CreatedAt = null }).RecentAt());
    }

    [Theory]
    [InlineData(6, 30, 95, true)]
    [InlineData(6, null, null, true)]
    [InlineData(6, 0, null, false)]
    [InlineData(6, 20000, null, false)]
    [InlineData(6, null, 0, false)]
    [InlineData(6, null, 2_000_000, false)]
    [InlineData(0, 30, null, false)]
    public void When_a_batch_carries_minutes_and_weight_Then_they_are_bounded(int pieces, int? minutes, int? weight, bool valid) =>
        Assert.Equal(valid, BatchValidator.Validate(new BatchRequest(pieces, minutes, weight)).IsValid);

    [Theory]
    [InlineData(0, true)]
    [InlineData(120.5, true)]
    [InlineData(-1, false)]
    [InlineData(1_000_000, false)]
    public void When_the_hourly_rate_is_set_Then_it_is_bounded(double rate, bool valid) =>
        Assert.Equal(valid, SettingsValidator.Validate(new SettingsDto((decimal)rate)).IsValid);

    [Fact]
    public void When_a_candle_has_a_container_and_a_mold_Then_it_is_invalid_with_both_names()
    {
        var container = Ing(CategoryKey.Container, MeasureUnit.Piece, capacity: 170);
        var mold = Ing(CategoryKey.CandleMold, MeasureUnit.Piece, capacity: 100);
        var recipe = Recipe(new RecipeItemDto(container.Id, 1), new RecipeItemDto(mold.Id, 1)) with { Line = CosmeticLine.Candle };

        var errors = RecipeValidator.Validate(recipe, Lookup(container, mold));

        Assert.Equal("«Ємність» і «Форма» не поєднуються.", Assert.Single(errors[nameof(RecipeDto.Items)]));
    }

    [Fact]
    public void When_a_candle_has_only_a_mold_Then_it_is_valid()
    {
        var mold = Ing(CategoryKey.CandleMold, MeasureUnit.Piece, capacity: 100);
        var recipe = Recipe(new RecipeItemDto(mold.Id, 1)) with { Line = CosmeticLine.Candle };

        Assert.True(RecipeValidator.Validate(recipe, Lookup(mold)).IsValid);
    }

    [Fact]
    public void When_a_soap_has_mixed_aromas_Then_the_message_is_unchanged()
    {
        var f = Ing(CategoryKey.Fragrance, MeasureUnit.Drop);
        var e = Ing(CategoryKey.EssentialOil, MeasureUnit.Drop);

        var errors = RecipeValidator.Validate(Recipe(new(f.Id, 1), new(e.Id, 1)), Lookup(f, e));

        Assert.Equal("Запашки й ефірні олії не поєднуються.", Assert.Single(errors[nameof(RecipeDto.Items)]));
    }
}
