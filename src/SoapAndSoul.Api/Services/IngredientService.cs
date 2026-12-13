using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Text;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Api.Services;

/// <summary>Ingredient operations shared by the REST API and the MCP server.</summary>
public sealed class IngredientService(SoapAndSoulDbContext db)
{
    public async Task<IReadOnlyList<IngredientDto>> ListAsync(CosmeticLine line, CancellationToken ct)
    {
        // An ingredient belongs to its category; a line lists every ingredient of the categories it uses.
        if (!Enum.IsDefined(line)) return [];
        var keys = Categories.For(line).Select(c => c.Key).ToList();
        var items = await db.Ingredients.AsNoTracking().Where(i => keys.Contains(i.Category)).ToListAsync(ct);
        return items
            .OrderBy(i => i.Category)
            .ThenBy(i => i.Name, UkrainianComparer.Instance)
            .Select(i => i.ToDto())
            .ToList();
    }

    public async Task<IngredientDto?> GetAsync(Guid id, CancellationToken ct) =>
        (await db.Ingredients.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct))?.ToDto();

    public async Task<SaveOutcome<IngredientDto>> SaveAsync(IngredientDto dto, CancellationToken ct)
    {
        var errors = IngredientValidator.Validate(dto);
        if (!errors.IsValid) return new SaveOutcome<IngredientDto>.Invalid(errors);

        var now = DateTimeOffset.UtcNow;
        var entity = await db.Ingredients.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.Id == dto.Id, ct);
        var created = entity is null;
        if (entity is null)
        {
            entity = new Ingredient { Id = dto.Id, CreatedAt = now };
            db.Ingredients.Add(entity);
        }
        else
        {
            if (entity.IsDeleted) return new SaveOutcome<IngredientDto>.NotFound();
            if (entity.Version != dto.Version) return new SaveOutcome<IngredientDto>.Conflict(entity.ToDto());
            if (entity.Category != dto.Category)
                return SaveOutcome<IngredientDto>.Invalid.Of(nameof(dto.Category), "Категорію інгредієнта змінити не можна.");
        }

        entity.Apply(dto);
        entity.UpdatedAt = now;
        entity.Version = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return await GetAsync(dto.Id, ct) is { } current
                ? new SaveOutcome<IngredientDto>.Conflict(current)
                : new SaveOutcome<IngredientDto>.NotFound();
        }
        return new SaveOutcome<IngredientDto>.Saved(entity.ToDto(), created);
    }

    /// <summary>
    /// Soft-deletes the ingredient. Recipes keep its items, hidden while it is deleted (so <see cref="RestoreAsync"/> can
    /// bring back its places and amounts); their versions change, so an open editor learns about it.
    /// </summary>
    /// <returns>False when there was nothing to delete.</returns>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Ingredients.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (entity is null) return false;

        var now = DateTimeOffset.UtcNow;
        var recipes = await db.Recipes.Where(r => r.Items.Any(i => i.IngredientId == id)).ToListAsync(ct);
        foreach (var recipe in recipes) Touch(recipe, now);
        entity.IsDeleted = true;
        entity.UpdatedAt = now;
        entity.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Undoes a delete: the ingredient is back with its places in recipes. A place that would now break the recipe (another
    /// mold or base was chosen meanwhile, or an aroma that excludes it) is dropped. Not deleted: returned as it is.
    /// </summary>
    /// <returns>Null when the ingredient never existed.</returns>
    public async Task<IngredientDto?> RestoreAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Ingredients.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (entity is null) return null;
        if (!entity.IsDeleted) return entity.ToDto();

        var now = DateTimeOffset.UtcNow;
        entity.IsDeleted = false;
        entity.UpdatedAt = now;
        entity.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);

        var recipes = await db.Recipes.Include(r => r.Items).Where(r => r.Items.Any(i => i.IngredientId == id)).ToListAsync(ct);
        var ingredientIds = recipes.SelectMany(r => r.Items.Select(i => i.IngredientId)).Distinct().ToList();
        var lookup = await db.Ingredients.AsNoTracking().Where(i => ingredientIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.ToDto(), ct);
        foreach (var recipe in recipes)
        {
            if (!RecipeValidator.Validate(recipe.ToDto(), lookup.GetValueOrDefault).IsValid)
                recipe.Items.RemoveAll(i => i.IngredientId == id);
            var position = 0;
            foreach (var item in recipe.Items.OrderBy(i => i.Position)) item.Position = position++;
            Touch(recipe, now);
        }
        await db.SaveChangesAsync(ct);
        return entity.ToDto();
    }

    private static void Touch(Recipe recipe, DateTimeOffset now)
    {
        recipe.UpdatedAt = now;
        recipe.Version = Guid.NewGuid();
    }
}
