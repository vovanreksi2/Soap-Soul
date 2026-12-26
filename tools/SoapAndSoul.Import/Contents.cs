using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Entities;

namespace SoapAndSoul.Import;

/// <summary>Everything a database holds, deleted rows included.</summary>
internal sealed record Contents(IReadOnlyDictionary<Guid, Ingredient> Ingredients, IReadOnlyDictionary<Guid, Recipe> Recipes, AppSettings Settings)
{
    public IEnumerable<RecipeBatch> Batches => Recipes.Values.SelectMany(r => r.Batches);

    public static async Task<Contents> LoadAsync(SoapAndSoulDbContext db) => new(
        await db.Ingredients.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(i => i.Id),
        await db.Recipes.IgnoreQueryFilters().AsNoTracking().Include(r => r.Items).Include(r => r.Batches).AsSplitQuery().ToDictionaryAsync(r => r.Id),
        await db.Settings.AsNoTracking().SingleAsync());
}
