using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Tests;

internal static class TestData
{
    public static IngredientDto Ing(CategoryKey cat, MeasureUnit unit, decimal typical = 1, decimal qty = 1, decimal price = 100,
        decimal? capacity = null, int uses = 1) =>
        new(Guid.NewGuid(), cat, cat.ToString(), unit, typical, [new PackDto(Guid.NewGuid(), qty, price, true)], capacity, uses, null);

    public static Func<Guid, IngredientDto?> Lookup(params IngredientDto[] all) =>
        id => all.FirstOrDefault(i => i.Id == id);

    /// <summary>The category keys in use: every one but those marked obsolete (the removed candle «Декор»).</summary>
    public static IReadOnlyList<CategoryKey> CurrentKeys() =>
        [.. Enum.GetValues<CategoryKey>().Where(k => !IsObsolete(k))];

    public static bool IsObsolete(CategoryKey key) =>
        typeof(CategoryKey).GetField(key.ToString())!.IsDefined(typeof(ObsoleteAttribute), inherit: false);
}
