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
            if (entity.Line != dto.Line) return SaveOutcome<RecipeDto>.Invalid.Of(nameof(dto.Line), "Лінію рецепта змінити не можна.");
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
    /// batch once (and sets its count again); a batch that was undone stays undone. A batch with only a count never
    /// touches the recipe row. One that carries minutes or weight also writes them into the recipe (<c>TimeMinutes</c>,
    /// <c>Weight</c>) and, when that changes anything, bumps its <c>Version</c>; the values it replaced are kept on the
    /// batch, so undo can restore them. In a line without a weight (candles) the weight of a piece is ignored.
    /// </summary>
    public async Task<SaveOutcome<RecipeDto>> RecordBatchAsync(Guid recipeId, Guid batchId, BatchRequest request, CancellationToken ct)
    {
        var errors = BatchValidator.Validate(request);
        if (!errors.IsValid) return new SaveOutcome<RecipeDto>.Invalid(errors);

        try
        {
            return await TryRecordBatchAsync(recipeId, batchId, request, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The recipe was saved at the same moment: read it again and apply the batch once more.
            db.ChangeTracker.Clear();
            return await TryRecordBatchAsync(recipeId, batchId, request, ct);
        }
    }

    private async Task<SaveOutcome<RecipeDto>> TryRecordBatchAsync(Guid recipeId, Guid batchId, BatchRequest request, CancellationToken ct)
    {
        var recipe = await db.Recipes.FirstOrDefaultAsync(r => r.Id == recipeId, ct);
        if (recipe is null) return new SaveOutcome<RecipeDto>.NotFound();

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

        var pieceWeight = Categories.Line(recipe.Line).HasWeight ? request.PieceWeight : null;
        batch.Pieces = request.Pieces;
        // What the recipe held is kept once, by the first request that brings the value, so a retry never overwrites it.
        if (request.Minutes is not null && batch.Minutes is null) batch.PreviousMinutes = recipe.TimeMinutes;
        if (pieceWeight is not null && batch.PieceWeight is null) batch.PreviousWeight = recipe.Weight;
        batch.Minutes = request.Minutes;
        batch.PieceWeight = pieceWeight;
        batch.UpdatedAt = now;
        batch.Version = Guid.NewGuid();

        var changed = false;
        if (request.Minutes is { } minutes && recipe.TimeMinutes != minutes) (recipe.TimeMinutes, changed) = (minutes, true);
        if (pieceWeight is { } weight && recipe.Weight != weight) (recipe.Weight, changed) = (weight, true);
        if (changed)
        {
            recipe.UpdatedAt = now;
            recipe.Version = Guid.NewGuid();
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (inserted && e is not DbUpdateConcurrencyException) // a concurrency failure goes to the caller, which reads the recipe again
        {
            // The same batch sent twice at once: the other request inserted it.
            db.ChangeTracker.Clear();
            var stored = await db.RecipeBatches.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(b => b.Id == batchId, ct);
            if (stored is null) throw;
            if (stored.RecipeId != recipeId) return OtherRecipe();
        }
        return await CurrentAsync();

        async Task<SaveOutcome<RecipeDto>> CurrentAsync() => await GetAsync(recipeId, ct) is { } current
            ? new SaveOutcome<RecipeDto>.Saved(current, Created: false)
            : new SaveOutcome<RecipeDto>.NotFound();

        static SaveOutcome<RecipeDto> OtherRecipe() => SaveOutcome<RecipeDto>.Invalid.Of("BatchId", "Ця партія належить іншому рецепту.");
    }

    /// <summary>
    /// Undoes a recorded batch; one that is unknown or already undone changes nothing. When it was the latest batch and
    /// the recipe still holds the time and weight it wrote, they go back to what they were; a later edit is kept.
    /// </summary>
    /// <returns>The recipe; null when it is unknown or deleted.</returns>
    public async Task<RecipeDto?> UndoBatchAsync(Guid recipeId, Guid batchId, CancellationToken ct)
    {
        try
        {
            return await TryUndoBatchAsync(recipeId, batchId, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return await TryUndoBatchAsync(recipeId, batchId, ct);
        }
    }

    private async Task<RecipeDto?> TryUndoBatchAsync(Guid recipeId, Guid batchId, CancellationToken ct)
    {
        var recipe = await db.Recipes.FirstOrDefaultAsync(r => r.Id == recipeId, ct);
        if (recipe is null) return null;
        var batch = await db.RecipeBatches.FirstOrDefaultAsync(b => b.Id == batchId && b.RecipeId == recipeId, ct);
        if (batch is not null)
        {
            var now = DateTimeOffset.UtcNow;
            // Picked in memory because SQLite cannot compare DateTimeOffset in SQL.
            var others = await db.RecipeBatches.Where(b => b.RecipeId == recipeId && b.Id != batchId).Select(b => b.CreatedAt).ToListAsync(ct);
            var latest = others.All(at => at <= batch.CreatedAt);
            batch.IsDeleted = true;
            batch.UpdatedAt = now;
            batch.Version = Guid.NewGuid();
            var changed = false;
            if (latest && batch.Minutes is { } minutes && batch.PreviousMinutes is { } previousMinutes && recipe.TimeMinutes == minutes
                && minutes != previousMinutes)
                (recipe.TimeMinutes, changed) = (previousMinutes, true);
            if (latest && batch.PieceWeight is { } weight && batch.PreviousWeight is { } previousWeight && recipe.Weight == weight
                && weight != previousWeight)
                (recipe.Weight, changed) = (previousWeight, true);
            if (changed)
            {
                recipe.UpdatedAt = now;
                recipe.Version = Guid.NewGuid();
            }
            await db.SaveChangesAsync(ct);
        }
        return await GetAsync(recipeId, ct);
    }

    /// <summary>
    /// Everything <see cref="Mapping.ToDto(Recipe)"/> needs. The filtered includes also hold under IgnoreQueryFilters: a save
    /// must never load the items of a deleted ingredient, or replacing the item set would delete them for good.
    /// </summary>
    private IQueryable<Recipe> Documents() =>
        db.Recipes.Include(r => r.Items.Where(i => !i.Ingredient.IsDeleted)).Include(r => r.Batches.Where(b => !b.IsDeleted)).AsSplitQuery();
}
