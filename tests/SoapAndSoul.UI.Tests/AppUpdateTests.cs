using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SoapAndSoul.Domain.Contracts;
using static Microsoft.Playwright.Assertions;
using static SoapAndSoul.Api.Tests.TestCatalog;

namespace SoapAndSoul.UI.Tests;

/// <summary>
/// «Доступна нова версія». Service workers are blocked in the tests, so a new version taking over is simulated by
/// the event the app listens for.
/// </summary>
public class AppUpdateTests(AppFixture app) : UiTest(app)
{
    private ILocator UpdateToast => Toast("Доступна нова версія");

    private Task NewVersionTakesOverAsync() =>
        Page.EvaluateAsync("() => navigator.serviceWorker.dispatchEvent(new Event('controllerchange'))");

    [Fact]
    public async Task When_a_new_version_takes_over_while_editing_Then_Onovyty_saves_the_edit_and_reloads()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Бузок")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Оновлення"), new RecipeItemDto(pigment.Id, 3)));
        await OpenAsync($"/soap/recipes/{recipe.Id}");
        await Page.EvaluateAsync("() => window.oldVersion = true");

        await NewVersionTakesOverAsync();
        await Expect(UpdateToast).ToBeVisibleAsync();
        await Page.WaitForTimeoutAsync(9000); // longer than any other toast: this one waits for her
        await Expect(UpdateToast).ToBeVisibleAsync();

        // Right before the tap, so the edit is still waiting for auto-save.
        await Page.Locator(".slots .item", new() { HasText = pigment.Name }).GetByRole(AriaRole.Button, new() { Name = "Більше" }).ClickAsync();
        await UpdateToast.GetByRole(AriaRole.Button, new() { Name = "Оновити" }).ClickAsync();

        await Page.WaitForFunctionAsync("() => window.oldVersion === undefined");
        var saved = await Api.GetFromJsonAsync<RecipeDto>($"/api/recipes/{recipe.Id}");
        Assert.Equal(4, saved!.Items.Single().Amount);
        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await Expect(Page.Locator(".slots .item", new() { HasText = pigment.Name }).GetByLabel($"Кількість: {pigment.Name}")).ToContainTextAsync("4");
        await Expect(UpdateToast).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task When_a_new_version_takes_over_while_brewing_Then_it_is_offered_after_leaving()
    {
        var pigment = await Api.SaveAsync(Pigment(Unique("Мʼята")));
        var recipe = await Api.SaveAsync(Recipe(Unique("Варимо далі"), new RecipeItemDto(pigment.Id, 3)));
        await OpenAsync($"/soap/recipes/{recipe.Id}/brew");

        await NewVersionTakesOverAsync();
        await Page.GetByRole(AriaRole.Checkbox, new() { Name = pigment.Name }).ClickAsync();
        await Expect(UpdateToast).ToHaveCountAsync(0);

        await Page.GetByRole(AriaRole.Button, new() { Name = "Вийти" }).ClickAsync();

        await Expect(Page).ToHaveURLAsync(new Regex($"/soap/recipes/{recipe.Id}$"));
        await Expect(UpdateToast).ToBeVisibleAsync();
    }
}
