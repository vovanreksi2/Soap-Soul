namespace SoapAndSoul.Domain.Shopping;

/// <summary>Where an ingredient stands in the «Спершу немає» order of the pantry.</summary>
public enum PantryRank
{
    /// <summary>Not in stock and a recipe that has been made needs it.</summary>
    NeededByRecipes = 0,

    /// <summary>Not in stock and only drafts need it.</summary>
    NeededByDrafts = 1,

    /// <summary>In stock, or not in stock and used by nothing.</summary>
    Rest = 2,
}

/// <summary>
/// «Комора»: one pantry for every line. It holds the ingredients that are in stock or used by any recipe; the rest of the
/// reference shows only as search results. Derived from the stock flag and how many recipes use an ingredient, so nothing of
/// its own is stored; the server applies these rules to the whole table (<c>GET /api/ingredients</c>).
/// </summary>
public static class Pantry
{
    /// <summary>The membership rule: in stock, or used by any recipe (drafts included).</summary>
    public static bool Holds(bool inStock, int recipes) => inStock || recipes > 0;

    /// <summary>
    /// The «Спершу немає» group of an ingredient: not in stock and needed by a made recipe, then not in stock and needed only
    /// by drafts, then the rest (in stock, or not in stock and used by nothing).
    /// </summary>
    /// <param name="recipes">Recipes that use it, drafts included.</param>
    /// <param name="made">Of them, the recipes that are not drafts.</param>
    public static PantryRank RankOf(bool inStock, int recipes, int made) => inStock ? PantryRank.Rest
        : made > 0 ? PantryRank.NeededByRecipes
        : recipes > 0 ? PantryRank.NeededByDrafts
        : PantryRank.Rest;
}
