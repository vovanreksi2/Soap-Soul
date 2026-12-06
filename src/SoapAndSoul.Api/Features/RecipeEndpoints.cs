using SoapAndSoul.Api.Services;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Api.Features;

public static class RecipeEndpoints
{
    public static void MapRecipeEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/recipes");
        g.MapGet("", List);
        g.MapGet("/{id:guid}", Get);
        g.MapPut("/{id:guid}", Upsert);
        g.MapDelete("/{id:guid}", Delete);
        g.MapPost("/{id:guid}/restore", Restore);
        g.MapPut("/{id:guid}/batches/{batchId:guid}", RecordBatch);
        g.MapDelete("/{id:guid}/batches/{batchId:guid}", UndoBatch);
    }

    private static async Task<IResult> List(CosmeticLine line, RecipeService recipes, CancellationToken ct) =>
        Results.Ok(await recipes.ListAsync(line, ct));

    private static async Task<IResult> Get(Guid id, RecipeService recipes, CancellationToken ct) =>
        await recipes.GetAsync(id, ct) is { } r ? Results.Ok(r) : Results.NotFound();

    /// <summary>Saves the whole recipe document: metadata and the full list of items.</summary>
    private static async Task<IResult> Upsert(Guid id, RecipeDto dto, RecipeService recipes, CancellationToken ct)
    {
        if (dto.Id != id) return ApiResults.Invalid(nameof(dto.Id), "Id у шляху й у тілі не збігаються.");
        if (id == Guid.Empty) return ApiResults.Invalid(nameof(dto.Id), "Рецепту потрібен ідентифікатор.");
        return (await recipes.SaveAsync(dto, ct)).ToResult(r => $"/api/recipes/{r.Id}");
    }

    private static async Task<IResult> Delete(Guid id, RecipeService recipes, CancellationToken ct)
    {
        await recipes.DeleteAsync(id, ct);
        return Results.NoContent();
    }

    /// <summary>Undoes a delete. Returns the recipe.</summary>
    private static async Task<IResult> Restore(Guid id, RecipeService recipes, CancellationToken ct) =>
        await recipes.RestoreAsync(id, ct) is { } r ? Results.Ok(r) : Results.NotFound();

    /// <summary>Records a batch made now; idempotent per batch id. Returns the recipe.</summary>
    private static async Task<IResult> RecordBatch(Guid id, Guid batchId, BatchRequest request, RecipeService recipes, CancellationToken ct)
    {
        // An empty id would get a new one from the database on every retry.
        if (batchId == Guid.Empty) return ApiResults.Invalid("BatchId", "Партії потрібен ідентифікатор.");
        return (await recipes.RecordBatchAsync(id, batchId, request, ct)).ToResult(r => $"/api/recipes/{r.Id}");
    }

    /// <summary>Undoes a recorded batch. Returns the recipe.</summary>
    private static async Task<IResult> UndoBatch(Guid id, Guid batchId, RecipeService recipes, CancellationToken ct) =>
        await recipes.UndoBatchAsync(id, batchId, ct) is { } r ? Results.Ok(r) : Results.NotFound();
}
