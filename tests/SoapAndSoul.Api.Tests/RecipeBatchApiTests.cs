using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Domain.Contracts;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.Api.Tests;

/// <summary>Drafts, batches made and undoing a delete.</summary>
public class RecipeBatchApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task<RecipeDto> GetAsync(Guid id) => (await _http.GetFromJsonAsync<RecipeDto>($"/api/recipes/{id}"))!;

    private Task<HttpResponseMessage> PutBatchAsync(Guid recipeId, Guid batchId, int pieces) =>
        _http.PutAsJsonAsync($"/api/recipes/{recipeId}/batches/{batchId}", new BatchRequest(pieces));

    private async Task<RecipeDto> RecordAsync(Guid recipeId, Guid batchId, int pieces)
    {
        var res = await PutBatchAsync(recipeId, batchId, pieces);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<RecipeDto>())!;
    }

    private async Task<RecipeDto> UndoAsync(Guid recipeId, Guid batchId)
    {
        var res = await _http.DeleteAsync($"/api/recipes/{recipeId}/batches/{batchId}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<RecipeDto>())!;
    }

    [Fact]
    public async Task New_recipe_is_a_draft_whatever_the_document_says()
    {
        var before = DateTimeOffset.UtcNow;
        var fake = new RecipeBatchDto(Guid.CreateVersion7(), before, 9);

        var saved = await _http.SaveAsync(Recipe(Unique("Чернетка")) with { IsDraft = false, LastBatch = fake, CreatedAt = before.AddYears(-1) });

        Assert.True(saved.IsDraft);
        Assert.Null(saved.LastBatch);
        Assert.InRange(saved.CreatedAt!.Value, before.AddSeconds(-1), DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.Equal(1, saved.NextBatchSize());
    }

    [Fact]
    public async Task Batch_clears_the_draft_and_sets_the_next_count_without_touching_the_recipe_version()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Партія")));
        var batchId = Guid.CreateVersion7();

        var after = await RecordAsync(saved.Id, batchId, 12);

        Assert.False(after.IsDraft);
        Assert.Equal(batchId, after.LastBatch!.Id);
        Assert.Equal(12, after.LastBatch.Pieces);
        Assert.Equal(12, after.NextBatchSize());
        Assert.Equal(saved.Version, after.Version);
        // An editor still holding the old version can keep saving, and its save keeps the batch.
        var edited = await _http.SaveAsync(saved with { Name = saved.Name + " змінено" });
        Assert.Equal(batchId, edited.LastBatch?.Id);
        Assert.False(edited.IsDraft);
    }

    [Fact]
    public async Task Retried_batch_is_recorded_once()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Повтор")));
        var batchId = Guid.CreateVersion7();

        await RecordAsync(saved.Id, batchId, 6);
        var again = await RecordAsync(saved.Id, batchId, 8);

        Assert.Equal(8, again.LastBatch!.Pieces);
        Assert.Equal(1, await factory.WithDbAsync(db => db.RecipeBatches.CountAsync(b => b.RecipeId == saved.Id)));
    }

    [Fact]
    public async Task Undo_brings_back_the_previous_batch_then_the_draft()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Скасування")));
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        await RecordAsync(saved.Id, first, 6);
        await Task.Delay(10);
        await RecordAsync(saved.Id, second, 10);

        var undone = await UndoAsync(saved.Id, second);
        Assert.Equal(first, undone.LastBatch!.Id);
        Assert.Equal(6, undone.NextBatchSize());

        await UndoAsync(saved.Id, first);
        var draft = await UndoAsync(saved.Id, first); // undoing twice changes nothing
        Assert.True(draft.IsDraft);
        Assert.Null(draft.LastBatch);
        Assert.Equal(saved.Version, (await GetAsync(saved.Id)).Version);
    }

    [Fact]
    public async Task Late_retry_does_not_bring_back_an_undone_batch()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Пізній повтор")));
        var batchId = Guid.CreateVersion7();
        await RecordAsync(saved.Id, batchId, 6);
        await UndoAsync(saved.Id, batchId);

        var retried = await RecordAsync(saved.Id, batchId, 6);

        Assert.True(retried.IsDraft);
        Assert.Null(retried.LastBatch);
    }

    [Fact]
    public async Task Empty_batch_id_is_rejected()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Порожній id")));

        Assert.Equal(HttpStatusCode.BadRequest, (await PutBatchAsync(saved.Id, Guid.Empty, 6)).StatusCode);
    }

    [Fact]
    public async Task Undo_on_a_deleted_recipe_changes_nothing()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Видалений з партією")));
        var batchId = Guid.CreateVersion7();
        await RecordAsync(saved.Id, batchId, 6);
        await _http.DeleteAsync($"/api/recipes/{saved.Id}");

        Assert.Equal(HttpStatusCode.NotFound, (await _http.DeleteAsync($"/api/recipes/{saved.Id}/batches/{batchId}")).StatusCode);

        await _http.PostAsync($"/api/recipes/{saved.Id}/restore", null);
        Assert.Equal(batchId, (await GetAsync(saved.Id)).LastBatch?.Id);
    }

    [Fact]
    public async Task Existing_recipe_is_not_a_draft()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Стара")));
        await factory.WithDbAsync(db => db.Recipes.Where(r => r.Id == saved.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.IsDraft, false)));

        Assert.False((await GetAsync(saved.Id)).IsDraft);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public async Task Batch_count_out_of_range_is_rejected(int pieces)
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Межі")));

        var res = await PutBatchAsync(saved.Id, Guid.CreateVersion7(), pieces);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.True((await GetAsync(saved.Id)).IsDraft);
    }

    [Fact]
    public async Task Batch_of_another_recipe_is_rejected()
    {
        var one = await _http.SaveAsync(Recipe(Unique("Перший")));
        var other = await _http.SaveAsync(Recipe(Unique("Другий")));
        var batchId = Guid.CreateVersion7();
        await RecordAsync(one.Id, batchId, 6);

        var res = await PutBatchAsync(other.Id, batchId, 6);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.True((await GetAsync(other.Id)).IsDraft);
    }

    [Fact]
    public async Task Batches_of_unknown_or_deleted_recipes_are_404()
    {
        var deleted = await _http.SaveAsync(Recipe(Unique("Видалений")));
        await _http.DeleteAsync($"/api/recipes/{deleted.Id}");

        foreach (var id in new[] { Guid.CreateVersion7(), deleted.Id })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await PutBatchAsync(id, Guid.CreateVersion7(), 6)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _http.DeleteAsync($"/api/recipes/{id}/batches/{Guid.CreateVersion7()}")).StatusCode);
        }
    }

    [Fact]
    public async Task Conflict_copy_carries_the_last_batch()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Конфлікт")));
        await _http.SaveAsync(saved with { Name = saved.Name + " 2" });
        await RecordAsync(saved.Id, Guid.CreateVersion7(), 4);

        var res = await _http.PutAsJsonAsync($"/api/recipes/{saved.Id}", saved);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal(4, (await res.Content.ReadFromJsonAsync<RecipeDto>())!.LastBatch?.Pieces);
    }

    [Fact]
    public async Task Deleted_recipe_can_be_restored_with_its_batches()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Повернути")));
        await RecordAsync(saved.Id, Guid.CreateVersion7(), 5);
        await _http.DeleteAsync($"/api/recipes/{saved.Id}");
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync($"/api/recipes/{saved.Id}")).StatusCode);

        var res = await _http.PostAsync($"/api/recipes/{saved.Id}/restore", null);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var restored = (await res.Content.ReadFromJsonAsync<RecipeDto>())!;
        Assert.Equal(5, restored.LastBatch?.Pieces);
        Assert.NotEqual(saved.Version, restored.Version);
        var list = await _http.GetFromJsonAsync<List<RecipeDto>>("/api/recipes?line=Soap");
        Assert.Contains(list!, r => r.Id == saved.Id);
        // Restoring again changes nothing.
        var again = await _http.PostAsync($"/api/recipes/{saved.Id}/restore", null);
        Assert.Equal(restored.Version, (await again.Content.ReadFromJsonAsync<RecipeDto>())!.Version);
    }

    [Fact]
    public async Task Restoring_an_unknown_recipe_is_404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsync($"/api/recipes/{Guid.CreateVersion7()}/restore", null)).StatusCode);
}
