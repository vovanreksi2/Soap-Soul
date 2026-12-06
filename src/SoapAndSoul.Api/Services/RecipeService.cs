using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Api.Services;

/// <summary>Recipe operations shared by the REST API and the MCP server.</summary>
public sealed class RecipeService(SoapAndSoulDbContext db)
{
    public async Task<IReadOnlyList<RecipeDto>> ListAsync(CosmeticLine line, CancellationToken ct)
    {
        var recipes = await Documents().AsNoTracking().Where(r => r.Line == line).ToListAsync(ct);
        return recipes.Select(r => r.ToDto()).ToList();
    }

    public async Task<RecipeDto?> GetAsync(Guid id, CancellationToken ct) =>
        (await Documents().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct))?.ToDto();

    /// <summary>Saves the whole recipe document: metadata and the full list of items.</summary>
    public async Task<SaveOutcome<RecipeDto>> SaveAsync(RecipeDto dto, CancellationToken ct)
    {
        var ingredientIds = dto.Items.Select(i => i.IngredientId).Distinct().ToList();
        var ingredients = await db.Ingredients.AsNoTracking()
            .Where(i => ingredientIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.ToDto(), ct);
        var errors = RecipeValidator.Validate(dto, ingredients.GetValueOrDefault);
        if (!errors.IsValid) return new SaveOutcome<RecipeDto>.Invalid(errors);

        var now = DateTimeOffset.UtcNow;
        var entity = await Documents().IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == dto.Id, ct);
        var created = entity is null;
        if (entity is null)
        {
            entity = new Recipe { Id = dto.Id, Line = dto.Line, CreatedAt = now, IsDraft = true };
            db.Recipes.Add(entity);
        }
        else
        {
            if (entity.IsDeleted) return new SaveOutcome<RecipeDto>.NotFound();
            if (entity.Version != dto.Version) return new SaveOutcome<RecipeDto>.Conflict(entity.ToDto());
            if (entity.Line != dto.Line) return SaveOutcome<RecipeDto>.Invalid.Of(nameof(dto.Line), "Лінійку рецепта змінити не можна.");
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
                ? new SaveOutcome<RecipeDto>.Conflict(current)
                : new SaveOutcome<RecipeDto>.NotFound();
        }
        return new SaveOutcome<RecipeDto>.Saved(entity.ToDto(), created);
    }

    /// <returns>False when there was nothing to delete.</returns>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Recipes.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity is null) return false;
        entity.IsDeleted = true;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        entity.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Undoes a delete; a recipe that is not deleted is returned as it is.</summary>
    /// <returns>Null when the recipe never existed.</returns>
    public async Task<RecipeDto?> RestoreAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Recipes.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity is null) return null;
        if (entity.IsDeleted)
        {
            entity.IsDeleted = false;
            entity.UpdatedAt = DateTimeOffset.UtcNow;
            entity.Version = Guid.NewGuid();
            await db.SaveChangesAsync(ct);
        }
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// Records that a batch was made, now. The batch id comes from the client, so a retried request records the
    /// batch once (and sets its count again); a batch that was undone stays undone. Never changes the recipe row or
    /// its <c>Version</c>.
    /// </summary>
    public async Task<SaveOutcome<RecipeDto>> RecordBatchAsync(Guid recipeId, Guid batchId, BatchRequest request, CancellationToken ct)
    {
        var errors = BatchValidator.Validate(request);
        if (!errors.IsValid) return new SaveOutcome<RecipeDto>.Invalid(errors);
        if (!await db.Recipes.AnyAsync(r => r.Id == recipeId, ct)) return new SaveOutcome<RecipeDto>.NotFound();

        var now = DateTimeOffset.UtcNow;
        var batch = await db.RecipeBatches.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.Id == batchId, ct);
        var inserted = batch is null;
        if (batch is null)
        {
            batch = new RecipeBatch { Id = batchId, RecipeId = recipeId, CreatedAt = now };
            db.RecipeBatches.Add(batch);
        }
        else if (batch.RecipeId != recipeId) return OtherRecipe();
        else if (batch.IsDeleted) return await CurrentAsync(); // a late retry must not revive an undone batch

        batch.Pieces = request.Pieces;
        batch.UpdatedAt = now;
        batch.Version = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (inserted)
        {
            // The same batch sent twice at once: the other request inserted it.
            db.ChangeTracker.Clear();
            var stored = await db.RecipeBatches.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(b => b.Id == batchId, ct);
            if (stored is null) throw;
            if (stored.RecipeId != recipeId) return OtherRecipe();
        }
        return await CurrentAsync();

        async Task<SaveOutcome<RecipeDto>> CurrentAsync() => await GetAsync(recipeId, ct) is { } recipe
            ? new SaveOutcome<RecipeDto>.Saved(recipe, Created: false)
            : new SaveOutcome<RecipeDto>.NotFound();

        static SaveOutcome<RecipeDto> OtherRecipe() => SaveOutcome<RecipeDto>.Invalid.Of("BatchId", "Ця партія належить іншому рецепту.");
    }

    /// <summary>Undoes a recorded batch; one that is unknown or already undone changes nothing.</summary>
    /// <returns>The recipe; null when it is unknown or deleted.</returns>
    public async Task<RecipeDto?> UndoBatchAsync(Guid recipeId, Guid batchId, CancellationToken ct)
    {
        if (!await db.Recipes.AnyAsync(r => r.Id == recipeId, ct)) return null;
        var batch = await db.RecipeBatches.FirstOrDefaultAsync(b => b.Id == batchId && b.RecipeId == recipeId, ct);
        if (batch is not null)
        {
            batch.IsDeleted = true;
            batch.UpdatedAt = DateTimeOffset.UtcNow;
            batch.Version = Guid.NewGuid();
            await db.SaveChangesAsync(ct);
        }
        return await GetAsync(recipeId, ct);
    }

    /// <summary>Everything <see cref="Mapping.ToDto(Recipe)"/> needs. The filtered include also holds under IgnoreQueryFilters.</summary>
    private IQueryable<Recipe> Documents() =>
        db.Recipes.Include(r => r.Items).Include(r => r.Batches.Where(b => !b.IsDeleted)).AsSplitQuery();
}
