using System.Net.Http.Json;
using Microsoft.Playwright;
using SoapAndSoul.Api.Tests;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.UI.Tests;

/// <summary>One browser page per test; fails the test if the app showed its error bar. Tests share one app and database.</summary>
[Collection(AppCollection.Name)]
public abstract class UiTest(AppFixture app) : UiTestBase(app);

/// <summary>
/// The tests of a full price refresh, which marks and adds ingredients all over the line: they run in their own app and database,
/// so the other tests' packs and lists are not touched. The fake site is back to its fixture pages for every test.
/// </summary>
[Collection(RefreshCollection.Name)]
public abstract class RefreshUiTest(AppFixture app) : UiTestBase(app)
{
    public override async Task InitializeAsync()
    {
        Supplier.Reset();
        await base.InitializeAsync();
    }
}

public abstract class UiTestBase(AppFixture app) : IAsyncLifetime
{
    protected HttpClient Api => app.Api;

    /// <summary>The fake supplier site the app reads prices from.</summary>
    protected FakeSite Supplier => app.Site;

    protected IPage Page { get; private set; } = null!;

    public virtual async Task InitializeAsync() => Page = await app.NewPageAsync();

    public async Task DisposeAsync()
    {
        try
        {
            await Assertions.Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync(new() { Timeout = 1000 });
        }
        finally
        {
            await Page.Context.CloseAsync();
        }
    }

    /// <summary>Opens a client route and waits for the Blazor app to render its screen.</summary>
    protected async Task OpenAsync(string url)
    {
        await Page.GotoAsync(url);
        await Assertions.Expect(Page.Locator(".screen")).ToBeVisibleAsync();
    }

    protected ILocator Dialog(string label) => Page.GetByRole(AriaRole.Dialog, new() { Name = label });

    protected ILocator Toast(string text) => Page.Locator(".toast", new() { HasText = text });

    /// <summary>Waits for the debounced auto-save to reach the server.</summary>
    protected async Task<RecipeDto> SavedRecipeAsync(Guid id, Func<RecipeDto, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var recipe = await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{id}");
            if (condition(recipe!)) return recipe!;
            if (DateTime.UtcNow > deadline) Assert.Fail($"The recipe was not saved as expected. Last copy: {recipe}");
            await Task.Delay(200);
        }
    }

    protected static async Task WaitAsync(Func<Task<bool>> condition, string message)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail(message);
            await Task.Delay(200);
        }
    }

    protected async Task<IngredientDto> SavedIngredientAsync(IngredientDto ingredient) =>
        (await Api.GetFromJsonAsync<List<IngredientDto>>($"/api/ingredients?line={Categories.LinesOf(ingredient.Category)[0]}"))!.Single(i => i.Id == ingredient.Id);
}
