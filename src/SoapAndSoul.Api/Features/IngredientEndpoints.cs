using SoapAndSoul.Api.Services;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Shopping;

namespace SoapAndSoul.Api.Features;

public static class IngredientEndpoints
{
    public static void MapIngredientEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/ingredients");
        g.MapGet("", List);
        g.MapPut("/{id:guid}", Upsert);
        g.MapDelete("/{id:guid}", Delete);
        g.MapPost("/{id:guid}/restore", Restore);
    }

    /// <summary>
    /// Every parameter is optional: <c>line</c> (omitted: every line), <c>category</c> (repeatable), <c>scope</c> (<c>pantry</c> or
    /// <c>catalog</c>), <c>q</c>, <c>sort</c> (<c>missing</c> or <c>name</c>), <c>skip</c> and <c>take</c> (1–200; omitted: all of the line). Without `line`, `take` is required.
    /// The body is the page; <c>X-Total-Count</c> is how many match before paging.
    /// </summary>
    private static async Task<IResult> List(HttpContext http, CosmeticLine? line, string[]? category, string? scope, string? q,
        string? sort, int? skip, int? take, IngredientService ingredients, CancellationToken ct)
    {
        if (line is { } given && !Enum.IsDefined(given)) return ApiResults.Invalid("line", "Невідома лінія.");
        var keys = new List<CategoryKey>();
        foreach (var name in category ?? [])
        {
            if (!Enum.TryParse<CategoryKey>(name, ignoreCase: true, out var key) || !Enum.IsDefined(key) || Categories.Definition(key) is null)
                return ApiResults.Invalid("category", $"Невідома категорія: {name}.");
            keys.Add(key);
        }
        if (!TryParseOption<PantryScope>(scope, out var pantryScope)) return ApiResults.Invalid("scope", "Невідомий розділ: потрібно pantry або catalog.");
        if (!TryParseOption<IngredientSort>(sort, out var order)) return ApiResults.Invalid("sort", "Невідомий порядок: потрібно missing або name.");
        var query = new IngredientQuery(line, keys, pantryScope, q?.Trim(), order, skip ?? 0, take);
        if (query.Validate() is var (field, message)) return ApiResults.Invalid(field, message);
        // Not the whole table by accident: a line, or a page.
        if (line is null && take is null) return ApiResults.Invalid("take", "Потрібна лінія або кількість.");

        var page = await ingredients.QueryAsync(query, ct);
        http.Response.Headers["X-Total-Count"] = page.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(page.Items);
    }

    /// <summary>An omitted option is fine (null); a given one must be a name of the enum, in any case.</summary>
    private static bool TryParseOption<T>(string? text, out T? value) where T : struct, Enum
    {
        value = null;
        if (string.IsNullOrEmpty(text)) return true;
        if (!Enum.TryParse<T>(text, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed)) return false;
        value = parsed;
        return true;
    }

    private static async Task<IResult> Upsert(Guid id, IngredientDto dto, IngredientService ingredients, CancellationToken ct)
    {
        if (dto.Id != id) return ApiResults.Invalid(nameof(dto.Id), "Id у шляху й у тілі не збігаються.");
        return (await ingredients.SaveAsync(dto, ct)).ToResult(i => $"/api/ingredients/{i.Id}");
    }

    /// <summary>Soft-deletes the ingredient; recipes keep its places, hidden until it is restored.</summary>
    private static async Task<IResult> Delete(Guid id, IngredientService ingredients, CancellationToken ct)
    {
        await ingredients.DeleteAsync(id, ct);
        return Results.NoContent();
    }

    /// <summary>Undoes a delete. Returns the ingredient.</summary>
    private static async Task<IResult> Restore(Guid id, IngredientService ingredients, CancellationToken ct) =>
        await ingredients.RestoreAsync(id, ct) is { } i ? Results.Ok(i) : Results.NotFound();
}
