using System.Net.Http.Json;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using Xunit;

namespace SoapAndSoul.Api.Tests;

/// <summary>Valid ingredients and recipes for arranging tests, and HTTP helpers that save them.</summary>
public static class TestCatalog
{
    /// <summary>A name no other test uses, so tests sharing a database do not see each other's rows.</summary>
    public static string Unique(string name) => $"{name} {Guid.NewGuid().ToString("N")[..6]}";

    /// <summary>One chosen pack typed by hand.</summary>
    public static IReadOnlyList<PackDto> Packs(decimal quantity, decimal price) => [new(Guid.CreateVersion7(), quantity, price, true)];

    public static IngredientDto Mold(string name = "Форма", decimal capacity = 100, decimal price = 180, int uses = Categories.DefaultMoldUses) =>
        new(Guid.CreateVersion7(), CategoryKey.Mold, name, MeasureUnit.Piece, 1, Packs(1, price), capacity, uses, null);

    /// <summary>Soap base bought by the kilogram.</summary>
    public static IngredientDto SoapBase(string name = "Основа", decimal pricePerKg = 400) =>
        new(Guid.CreateVersion7(), CategoryKey.SoapBase, name, MeasureUnit.Gram, 100, Packs(1000, pricePerKg), null, 1, null);

    public static IngredientDto Pigment(string name = "Колір", decimal typicalDrops = 3) =>
        new(Guid.CreateVersion7(), CategoryKey.Pigment, name, MeasureUnit.Drop, typicalDrops, Packs(10, 100), null, 1, null);

    public static IngredientDto Fragrance(string name = "Запашка") =>
        new(Guid.CreateVersion7(), CategoryKey.Fragrance, name, MeasureUnit.Drop, 10, Packs(10, 150), null, 1, null);

    public static IngredientDto EssentialOil(string name = "Ефірна олія") =>
        new(Guid.CreateVersion7(), CategoryKey.EssentialOil, name, MeasureUnit.Drop, 10, Packs(10, 200), null, 1, null);

    public static IngredientDto Bottle(string name = "Флакон", decimal volume = 30) =>
        new(Guid.CreateVersion7(), CategoryKey.Bottle, name, MeasureUnit.Piece, 1, Packs(1, 45), volume, 1, null);

    public static IngredientDto Container(string name = "Склянка", decimal grams = 170) =>
        new(Guid.CreateVersion7(), CategoryKey.Container, name, MeasureUnit.Piece, 1, Packs(1, 38), grams, 1, null);

    public static IngredientDto CandleMold(string name = "Форма для свічки", decimal grams = 120, decimal price = 300, int uses = Categories.DefaultMoldUses) =>
        new(Guid.CreateVersion7(), CategoryKey.CandleMold, name, MeasureUnit.Piece, 1, Packs(1, price), grams, uses, null);

    public static IngredientDto Wax(string name = "Віск", decimal pricePerKg = 390) =>
        new(Guid.CreateVersion7(), CategoryKey.Wax, name, MeasureUnit.Gram, 100, Packs(1000, pricePerKg), null, 1, null);

    /// <summary>A candle ingredient of any category except the container and the mold (which need a capacity).</summary>
    public static IngredientDto CandleItem(CategoryKey category, string name, MeasureUnit unit, decimal typical = 1) =>
        new(Guid.CreateVersion7(), category, name, unit, typical, Packs(100, 100), null, 1, null);

    public static RecipeDto Recipe(CosmeticLine line, string name, params RecipeItemDto[] items) =>
        new(Guid.CreateVersion7(), line, name, "", 100, 30, 1, null, items);

    public static RecipeDto Recipe(string name, params RecipeItemDto[] items) => Recipe(CosmeticLine.Soap, name, items);

    /// <summary>Every field equal, the packs compared by their items (the record compares the list by reference).</summary>
    public static void AssertSame(IngredientDto expected, IngredientDto actual)
    {
        Assert.Equal(expected with { Packs = [] }, actual with { Packs = [] });
        Assert.Equal(expected.Packs, actual.Packs);
    }

    public static async Task<IngredientDto> SaveAsync(this HttpClient http, IngredientDto ingredient) =>
        await PutAsync(http, $"/api/ingredients/{ingredient.Id}", ingredient);

    public static async Task<RecipeDto> SaveAsync(this HttpClient http, RecipeDto recipe) =>
        await PutAsync(http, $"/api/recipes/{recipe.Id}", recipe);

    private static async Task<T> PutAsync<T>(HttpClient http, string url, T body)
    {
        var res = await http.PutAsJsonAsync(url, body);
        if (!res.IsSuccessStatusCode)
            throw new HttpRequestException($"PUT {url} → {(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>())!;
    }
}
