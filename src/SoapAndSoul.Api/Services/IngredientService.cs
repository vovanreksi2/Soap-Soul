using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Shopping;
using SoapAndSoul.Domain.Text;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Api.Services;

/// <summary>Ingredient operations shared by the REST API and the MCP server.</summary>
public sealed class IngredientService(SoapAndSoulDbContext db)
{
    /// <summary>The ingredients of the categories a line uses, by category and name (the same query as <see cref="QueryAsync"/>, unpaged).</summary>
    public async Task<IReadOnlyList<IngredientDto>> ListAsync(CosmeticLine line, CancellationToken ct) =>
        (await QueryAsync(new IngredientQuery(line), ct)).Items;

    /// <summary>
    /// The ingredients that match the query, sorted and paged. A paged answer (<see cref="IngredientQuery.Take"/>) also carries
    /// the number of recipes that use each one. Recipes are read only when the query needs them (a scope, the «Спершу немає»
    /// order or a page); the plain list of a line reads the ingredients once and nothing else. The filtering and sorting of a
    /// page run on a light projection (a few thousand rows at most); only the page is loaded in full.
    /// </summary>
    public async Task<IngredientPage> QueryAsync(IngredientQuery query, CancellationToken ct)
    {
        if (query.Line is { } line && !Enum.IsDefined(line)) return new([], 0);
        var keys = (query.Line is { } l ? Categories.For(l).Select(c => c.Key) : Categories.Lines.SelectMany(x => x.Categories).Select(c => c.Key))
            .Distinct().Where(k => query.Categories is not { Count: > 0 } wanted || wanted.Contains(k)).ToList();

        // Unpaged: one read of the full ingredients. Paged: a light projection, then the page's rows.
        List<Ingredient>? all = null;
        List<Row> rows;
        if (query.Take is null)
        {
            all = await db.Ingredients.AsNoTracking().Where(i => keys.Contains(i.Category)).ToListAsync(ct);
            rows = [.. all.Select(i => new Row(i.Id, i.Category, i.Name, i.InStock))];
        }
        else
        {
            rows = await db.Ingredients.AsNoTracking().Where(i => keys.Contains(i.Category))
                .Select(i => new Row(i.Id, i.Category, i.Name, i.InStock)).ToListAsync(ct);
        }

        // The places of every ingredient in recipes (a recipe holds an ingredient once): the recipes that use it, and how many
        // of them are not drafts. A recipe is a draft until its first batch. Two plain queries, joined here (SQLite has no APPLY).
        var needsUsage = query.Scope is not null || query.Sort == IngredientSort.Missing || query.Take is not null;
        var usage = new Dictionary<Guid, (int Recipes, int Made)>();
        if (needsUsage)
        {
            var drafts = await db.Recipes.AsNoTracking().Select(r => new { r.Id, Draft = r.IsDraft && !r.Batches.Any() }).ToDictionaryAsync(r => r.Id, r => r.Draft, ct);
            var places = await db.RecipeItems.AsNoTracking().Select(i => new { i.IngredientId, i.RecipeId }).ToListAsync(ct);
            usage = places.Where(p => drafts.ContainsKey(p.RecipeId)) // a deleted recipe is not in the dictionary
                .GroupBy(p => p.IngredientId)
                .ToDictionary(g => g.Key, g => (Recipes: g.Count(), Made: g.Count(p => !drafts[p.RecipeId])));
        }
        (int Recipes, int Made) UsageOf(Guid id) => usage.GetValueOrDefault(id);

        var matches = rows.Where(r => query.Scope is not { } scope
                || Pantry.Holds(r.InStock, UsageOf(r.Id).Recipes) == (scope == PantryScope.Pantry))
            .Where(r => FuzzyMatcher.Matches(query.Search, r.Name));
        var sorted = (query.Sort switch
        {
            IngredientSort.Missing => matches.OrderBy(r => Pantry.RankOf(r.InStock, UsageOf(r.Id).Recipes, UsageOf(r.Id).Made)).ThenBy(r => r.Name, UkrainianComparer.Instance),
            IngredientSort.Name => matches.OrderBy(r => r.Name, UkrainianComparer.Instance),
            _ => matches.OrderBy(r => r.Category).ThenBy(r => r.Name, UkrainianComparer.Instance),
        }).ThenBy(r => r.Id).ToList();

        var page = sorted.Skip(query.Skip).Take(query.Take ?? int.MaxValue).Select(r => r.Id).ToList();
        var entities = all ?? await db.Ingredients.AsNoTracking().Where(i => page.Contains(i.Id)).ToListAsync(ct);
        var byId = entities.ToDictionary(e => e.Id);
        var items = page.Where(byId.ContainsKey).Select(id => query.Take is null ? byId[id].ToDto() : byId[id].ToDto() with { RecipeCount = UsageOf(id).Recipes }).ToList();
        return new(items, sorted.Count);
    }

    private sealed record Row(Guid Id, CategoryKey Category, string Name, bool InStock);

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
