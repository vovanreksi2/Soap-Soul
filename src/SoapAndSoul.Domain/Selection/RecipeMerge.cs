using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Selection;

/// <summary>
/// Three-way merge of a recipe whose save found a newer server copy: the copy last saved is the base, what the user
/// changed since wins, what only the server changed is taken from the server.
/// </summary>
public static class RecipeMerge
{
    /// <param name="saved">The last copy this editor saved or received (the common ancestor).</param>
    /// <param name="local">The working copy with the user's unsaved edits.</param>
    /// <param name="server">The server's current copy.</param>
    /// <returns>
    /// The server's copy (its version and server-owned fields) with the local edits on top; null when the same field or
    /// item was changed on both sides to different values, which only the user can settle.
    /// </returns>
    public static RecipeDto? Merge(RecipeDto saved, RecipeDto local, RecipeDto server)
    {
        if (!PickName(saved.Name, local.Name, server.Name, out var name)
            || !Pick(saved.Description, local.Description, server.Description, out var description)
            || !Pick(saved.Weight, local.Weight, server.Weight, out var weight)
            || !Pick(saved.TimeMinutes, local.TimeMinutes, server.TimeMinutes, out var time)
            || !Pick(saved.BatchSize, local.BatchSize, server.BatchSize, out var batchSize)
            || !Pick(saved.PhotoUrl, local.PhotoUrl, server.PhotoUrl, out var photo)
            || MergeItems(saved.Items, local.Items, server.Items) is not { } items)
            return null;

        return server with
        {
            Name = name!, Description = description!, Weight = weight, TimeMinutes = time,
            BatchSize = batchSize, PhotoUrl = photo, Items = items,
        };
    }

    private static bool Pick<T>(T saved, T local, T server, out T? picked)
    {
        var localChanged = !EqualityComparer<T>.Default.Equals(local, saved);
        var serverChanged = !EqualityComparer<T>.Default.Equals(server, saved);
        picked = localChanged ? local : server;
        return !(localChanged && serverChanged && !EqualityComparer<T>.Default.Equals(local, server));
    }

    /// <summary>
    /// Like <see cref="Pick{T}"/>, but the server trims names: a name that differs only by spaces at its ends is the same name,
    /// and the local one is kept then, so a space being typed is not lost.
    /// </summary>
    private static bool PickName(string saved, string local, string server, out string picked)
    {
        var localChanged = local.Trim() != saved.Trim();
        var serverChanged = server.Trim() != saved.Trim();
        picked = serverChanged && !localChanged ? server : local;
        return !(localChanged && serverChanged && local.Trim() != server.Trim());
    }

    private static List<RecipeItemDto>? MergeItems(
        IReadOnlyList<RecipeItemDto> saved, IReadOnlyList<RecipeItemDto> local, IReadOnlyList<RecipeItemDto> server)
    {
        decimal? Amount(IReadOnlyList<RecipeItemDto> items, Guid id) =>
            items.FirstOrDefault(i => i.IngredientId == id)?.Amount;

        var result = new List<RecipeItemDto>();
        var ids = server.Select(i => i.IngredientId)
            .Concat(local.Select(i => i.IngredientId))
            .Distinct();
        foreach (var id in ids)
        {
            if (!Pick(Amount(saved, id), Amount(local, id), Amount(server, id), out var amount)) return null;
            if (amount is { } a) result.Add(new RecipeItemDto(id, a));
        }
        return result;
    }
}
