using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Shopping;

namespace SoapAndSoul.Api.Services;

/// <summary>
/// The parameters of <c>GET /api/ingredients</c>, every one optional.
/// </summary>
/// <param name="Line">The categories of this line; null is every line.</param>
/// <param name="Categories">Only these categories (intersected with <paramref name="Line"/>); null or empty is no narrowing.</param>
/// <param name="Stock">Only this stock state, or null for every state.</param>
/// <param name="Search">Part of the name, typo-tolerant, case-insensitive.</param>
/// <param name="Skip">Rows to skip after sorting.</param>
/// <param name="Take">Rows to return, 1–200, ordered by name; null returns everything, in the order of the categories, then the name.</param>
public sealed record IngredientQuery(
    CosmeticLine? Line = null,
    IReadOnlyList<CategoryKey>? Categories = null,
    StockState? Stock = null,
    string? Search = null,
    int Skip = 0,
    int? Take = null)
{
    public const int MaxSearch = IngredientListing.MaxSearch;
    public const int MaxTake = IngredientListing.MaxTake;

    /// <summary>The first thing wrong with the parameters as (field, readable message), or null.</summary>
    public (string Field, string Message)? Validate()
    {
        if (Skip < 0) return ("skip", "Пропуск не може бути від’ємним.");
        if (Take is < 1 or > MaxTake) return ("take", $"Кількість має бути від 1 до {MaxTake}.");
        if ((Search ?? "").Trim().Length > MaxSearch) return ("q", $"Пошук може мати не більше {MaxSearch} символів.");
        return null;
    }
}

/// <param name="Total">How many ingredients match, before <see cref="IngredientQuery.Skip"/> and <see cref="IngredientQuery.Take"/>.</param>
public sealed record IngredientPage(IReadOnlyList<SoapAndSoul.Domain.Contracts.IngredientDto> Items, int Total);
