using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Api.Services;

/// <summary>Which ingredients «Комора» asks for: the ones it holds, or the rest of the reference.</summary>
public enum PantryScope { Pantry, Catalog }

/// <summary>The order of a listing: «Спершу немає» (<see cref="Missing"/>) or by name.</summary>
public enum IngredientSort { Name, Missing }

/// <summary>
/// The parameters of <c>GET /api/ingredients</c>, every one optional.
/// </summary>
/// <param name="Line">The categories of this line; null is every line.</param>
/// <param name="Categories">Only these categories (intersected with <paramref name="Line"/>); null or empty is no narrowing.</param>
/// <param name="Scope">In the pantry (in stock or used by any recipe, drafts included), outside it, or null for both.</param>
/// <param name="Search">Part of the name, typo-tolerant, case-insensitive.</param>
/// <param name="Sort">Null keeps the order of the categories, then the name.</param>
/// <param name="Skip">Rows to skip after sorting.</param>
/// <param name="Take">Rows to return, 1–200 (these answers carry <c>RecipeCount</c>); null returns everything, without it.</param>
public sealed record IngredientQuery(
    CosmeticLine? Line = null,
    IReadOnlyList<CategoryKey>? Categories = null,
    PantryScope? Scope = null,
    string? Search = null,
    IngredientSort? Sort = null,
    int Skip = 0,
    int? Take = null)
{
    public const int MaxSearch = 100;
    public const int MaxTake = 200;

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
