namespace SoapAndSoul.Domain.Shopping;

/// <summary>Which ingredients «Комора» asks for: the ones it holds, or the rest of the reference. Sent as <c>scope=pantry|catalog</c>.</summary>
public enum PantryScope { Pantry, Catalog }

/// <summary>The order of a listing: by name, or «Спершу немає» (<see cref="Missing"/>). Sent as <c>sort=name|missing</c>.</summary>
public enum IngredientSort { Name, Missing }

/// <summary>Limits of <c>GET /api/ingredients</c> that the client's fields and requests share with the server.</summary>
public static class IngredientListing
{
    /// <summary>The longest search text, in characters.</summary>
    public const int MaxSearch = 100;

    /// <summary>The most rows one request may take.</summary>
    public const int MaxTake = 200;
}
