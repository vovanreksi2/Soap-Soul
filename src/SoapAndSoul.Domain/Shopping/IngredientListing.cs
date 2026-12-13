namespace SoapAndSoul.Domain.Shopping;

/// <summary>Limits of <c>GET /api/ingredients</c> that the client's fields and requests share with the server.</summary>
public static class IngredientListing
{
    /// <summary>The longest search text, in characters.</summary>
    public const int MaxSearch = 100;

    /// <summary>The most rows one request may take.</summary>
    public const int MaxTake = 200;
}
