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

    private Task<HttpResponseMessage> PutBatchAsync(Guid recipeId, Guid batchId, int pieces, int? minutes = null, decimal? weight = null) =>
        _http.PutAsJsonAsync($"/api/recipes/{recipeId}/batches/{batchId}", new BatchRequest(pieces, minutes, weight));

    private async Task<RecipeDto> RecordAsync(Guid recipeId, Guid batchId, int pieces, int? minutes = null, decimal? weight = null)
    {
        var res = await PutBatchAsync(recipeId, batchId, pieces, minutes, weight);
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
    public async Task When_a_new_recipe_is_saved_Then_it_is_a_draft_whatever_the_document_says()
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
    public async Task When_a_batch_carries_only_a_count_Then_the_draft_clears_and_the_next_count_is_set_without_touching_the_version()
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
    public async Task When_a_batch_carries_minutes_and_weight_Then_the_recipe_takes_them_and_the_version_changes()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Час")) with { TimeMinutes = 40, Weight = 100 });

        var after = await RecordAsync(saved.Id, Guid.CreateVersion7(), 6, minutes: 75, weight: 95.5m);

        Assert.Equal(75, after.TimeMinutes);
        Assert.Equal(95.5m, after.Weight);
        Assert.NotEqual(saved.Version, after.Version);
        Assert.Equal(6, after.LastBatch!.Pieces);
        // The editor holding the old version gets the usual conflict, with the new values.
        var stale = await _http.PutAsJsonAsync($"/api/recipes/{saved.Id}", saved with { Name = "Застаріле" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(75, (await stale.Content.ReadFromJsonAsync<RecipeDto>())!.TimeMinutes);
    }

    [Fact]
    public async Task When_a_batch_carries_the_values_the_recipe_has_Then_the_version_is_kept()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Ті самі")) with { TimeMinutes = 40, Weight = 100 });

        var after = await RecordAsync(saved.Id, Guid.CreateVersion7(), 6, minutes: 40, weight: 100);

        Assert.Equal(saved.Version, after.Version);
    }

    [Fact]
    public async Task When_a_batch_with_minutes_is_undone_Then_the_recipe_gets_its_time_and_weight_back()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Назад")) with { TimeMinutes = 40, Weight = 100 });
        var batchId = Guid.CreateVersion7();
        var after = await RecordAsync(saved.Id, batchId, 6, minutes: 75, weight: 95.5m);

        var undone = await UndoAsync(saved.Id, batchId);

        Assert.Equal(40, undone.TimeMinutes);
        Assert.Equal(100, undone.Weight);
        Assert.NotEqual(after.Version, undone.Version);
        Assert.True(undone.IsDraft);
    }

    [Fact]
    public async Task When_the_recipe_was_edited_after_the_batch_Then_undo_keeps_the_later_edit()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Пізніше")) with { TimeMinutes = 40, Weight = 100 });
        var batchId = Guid.CreateVersion7();
        var after = await RecordAsync(saved.Id, batchId, 6, minutes: 75, weight: 95.5m);
        await _http.SaveAsync(after with { TimeMinutes = 90 }); // time edited by hand; the weight is still the batch's

        var undone = await UndoAsync(saved.Id, batchId);

        Assert.Equal(90, undone.TimeMinutes);
        Assert.Equal(100, undone.Weight);
    }

    [Fact]
    public async Task When_a_batch_is_not_the_latest_Then_undoing_it_restores_nothing()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Не остання")) with { TimeMinutes = 40, Weight = 100 });
        var first = Guid.CreateVersion7();
        await RecordAsync(saved.Id, first, 6, minutes: 60, weight: 90);
        await Task.Delay(10);
        await RecordAsync(saved.Id, Guid.CreateVersion7(), 6, minutes: 70, weight: 80);

        var undone = await UndoAsync(saved.Id, first);

        Assert.Equal(70, undone.TimeMinutes);
        Assert.Equal(80, undone.Weight);
    }

    [Fact]
    public async Task When_a_batch_with_minutes_is_retried_Then_what_the_recipe_held_before_is_still_what_undo_restores()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Повтор часу")) with { TimeMinutes = 40, Weight = 100 });
        var batchId = Guid.CreateVersion7();
        await RecordAsync(saved.Id, batchId, 6, minutes: 75, weight: 95);
        await RecordAsync(saved.Id, batchId, 6, minutes: 75, weight: 95);

        var undone = await UndoAsync(saved.Id, batchId);

        Assert.Equal(40, undone.TimeMinutes);
        Assert.Equal(100, undone.Weight);
        Assert.Equal(1, await factory.WithDbAsync(db => db.RecipeBatches.IgnoreQueryFilters().CountAsync(b => b.RecipeId == saved.Id)));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(10081, null)]
    [InlineData(null, 0)]
    [InlineData(null, 2_000_000)]
    public async Task When_the_minutes_or_weight_are_out_of_range_Then_the_batch_is_rejected(int? minutes, int? weight)
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Межі часу")));

        var res = await PutBatchAsync(saved.Id, Guid.CreateVersion7(), 6, minutes, weight);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.True((await GetAsync(saved.Id)).IsDraft);
    }

    [Fact]
    public async Task When_a_batch_is_retried_Then_it_is_recorded_once()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Повтор")));
        var batchId = Guid.CreateVersion7();

        await RecordAsync(saved.Id, batchId, 6);
        var again = await RecordAsync(saved.Id, batchId, 8);

        Assert.Equal(8, again.LastBatch!.Pieces);
        Assert.Equal(1, await factory.WithDbAsync(db => db.RecipeBatches.CountAsync(b => b.RecipeId == saved.Id)));
    }

    [Fact]
    public async Task When_batches_are_undone_Then_the_previous_batch_then_the_draft_come_back()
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
    public async Task When_a_retry_arrives_after_undo_Then_the_batch_stays_undone()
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
    public async Task When_the_batch_id_is_empty_Then_it_is_rejected()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Порожній id")));

        Assert.Equal(HttpStatusCode.BadRequest, (await PutBatchAsync(saved.Id, Guid.Empty, 6)).StatusCode);
    }

    [Fact]
    public async Task When_a_batch_of_a_deleted_recipe_is_undone_Then_nothing_changes()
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
    public async Task When_a_stored_recipe_is_not_a_draft_Then_the_api_says_so()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Стара")));
        await factory.WithDbAsync(db => db.Recipes.Where(r => r.Id == saved.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.IsDraft, false)));

        Assert.False((await GetAsync(saved.Id)).IsDraft);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public async Task When_the_batch_count_is_out_of_range_Then_it_is_rejected(int pieces)
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Межі")));

        var res = await PutBatchAsync(saved.Id, Guid.CreateVersion7(), pieces);

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.True((await GetAsync(saved.Id)).IsDraft);
    }

    [Fact]
    public async Task When_a_batch_belongs_to_another_recipe_Then_it_is_rejected()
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
    public async Task When_the_recipe_is_unknown_or_deleted_Then_its_batches_return_404()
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
    public async Task When_a_save_conflicts_Then_the_current_copy_carries_the_last_batch()
    {
        var saved = await _http.SaveAsync(Recipe(Unique("Конфлікт")));
        await _http.SaveAsync(saved with { Name = saved.Name + " 2" });
        await RecordAsync(saved.Id, Guid.CreateVersion7(), 4);

        var res = await _http.PutAsJsonAsync($"/api/recipes/{saved.Id}", saved);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal(4, (await res.Content.ReadFromJsonAsync<RecipeDto>())!.LastBatch?.Pieces);
    }

    [Fact]
    public async Task When_a_deleted_recipe_is_restored_Then_its_batches_come_back()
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
    public async Task When_an_unknown_recipe_is_restored_Then_404_is_returned() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _http.PostAsync($"/api/recipes/{Guid.CreateVersion7()}/restore", null)).StatusCode);
}
