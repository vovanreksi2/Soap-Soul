namespace SoapAndSoul.Domain.Shopping;

/// <summary>Limits of <c>GET /api/ingredients</c> that the client's fields and requests share with the server.</summary>
public static class IngredientListing
{
    /// <summary>The longest search text, in characters.</summary>
    public const int MaxSearch = 100;

    /// <summary>The most rows one request may take.</summary>
    public const int MaxTake = 200;

    /// <summary>The page of «Можна замовити» (the rest of the reference) in «Комора» and the picker: «Показати ще» adds as many.</summary>
    public const int RestPage = 60;

    /// <summary>«Нічого не знайдено за «лаван».»: the search of «Комора» or the picker found nothing.</summary>
    public static string NothingFound(string search) => $"Нічого не знайдено за «{search.Trim()}».";

    /// <summary>The chips of the picker (not the search) leave nothing.</summary>
    public const string NothingFoundByTags = "Нічого не знайдено.";

    /// <summary>One category (the picker's, or the only chip of «Комора») holds nothing.</summary>
    public const string EmptyCategory = "У цій категорії порожньо.";
}
