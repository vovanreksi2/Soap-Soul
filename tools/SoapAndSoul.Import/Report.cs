using System.Globalization;
using System.Text;
using SoapAndSoul.Data.Entities;

namespace SoapAndSoul.Import;

/// <summary>What the merge does, for the owner to read before the real run. The names in it are the owner's own data.</summary>
internal static class Report
{
    /// <summary>Counts only, for the console.</summary>
    public static string Summary(MergePlan plan)
    {
        var text = new StringBuilder();
        text.Line($"Recipes added:                      {plan.AddedRecipes.Count}");
        text.Line($"Batches added:                      {plan.AddedBatches.Count}");
        text.Line($"Ingredients added:                  {plan.AddedIngredients.Count}");
        text.Line($"Catalog entries with the old state: {plan.ReplacedIngredients.Count}");
        text.Line($"Settings taken:                     {(plan.TakesSettings ? "yes" : "no")}");
        text.Line($"Kept as they are now:               {Different(plan).Count} ingredients, {plan.KeptRecipes.Count} recipes{(plan.KeptSettings is null ? "" : ", the settings")}");
        text.Line($"The same name twice:                {plan.SameNames.Count}");
        if (plan.IsEmpty) text.Line($"Nothing to import: everything from the old database is already there.");
        return text.ToString();
    }

    public static string Full(MergePlan plan)
    {
        var (old, current) = (plan.Old, plan.Current);
        var text = new StringBuilder();
        text.Line($"IMPORT OF THE OLD DATABASE");
        text.Line($"This file lists your own data: keep it on your computer.");
        text.AppendLine();
        text.Append(Summary(plan));

        var kept = Different(plan);
        text.Section("KEPT: entered into the current database, the old values were not imported", kept.Count + plan.KeptRecipes.Count + (plan.KeptSettings is null ? 0 : 1));
        foreach (var (was, now, differences) in kept)
        {
            text.Line($"- {Title(now)}");
            foreach (var d in differences) text.Line($"    {d.Field}: old {d.Old}, stays {d.Current}");
            if (was.Unit == now.Unit && was.IsDeleted == now.IsDeleted) continue;
            foreach (var recipe in plan.AddedRecipes.Select(id => old.Recipes[id]).Where(r => !r.IsDeleted))
                if (recipe.Items.FirstOrDefault(i => i.IngredientId == was.Id) is { } item)
                    text.Line($"    CHECK the recipe «{recipe.Name}»: it holds {Number(item.Amount)} {was.Unit} of it");
        }
        foreach (var (was, now) in plan.KeptRecipes)
        {
            text.Line($"- {Title(now)}");
            text.Line($"    the old one: «{was.Name}», {Number(was.Weight)} g, {was.TimeMinutes} min, {was.BatchSize} pcs, changed {Date(was.UpdatedAt)}{(was.IsDeleted ? ", deleted" : "")}");
            foreach (var item in was.Items.OrderBy(i => i.Position))
                text.Line($"      {old.Ingredients[item.IngredientId].Name}: {Number(item.Amount)} {old.Ingredients[item.IngredientId].Unit}");
        }
        if (plan.KeptSettings is { } settings)
            text.Line($"- Settings: the hourly rate was {Number(settings.Old.HourlyRate)}, stays {Number(settings.Current.HourlyRate)}");

        text.Section("THE SAME NAME TWICE: both stay, delete the one you do not need in the app", plan.SameNames.Count);
        foreach (var (kind, name) in plan.SameNames) text.Line($"- [{kind}] {name}");

        text.Section("RECIPES ADDED", plan.AddedRecipes.Count);
        foreach (var recipe in plan.AddedRecipes.Select(id => old.Recipes[id]).OrderBy(r => r.Line).ThenBy(r => r.Name))
            text.Line($"- {Title(recipe)}: {recipe.Items.Count} ingredients, {recipe.Batches.Count(b => !b.IsDeleted)} batches");
        var otherBatches = old.Batches.Count(b => plan.AddedBatches.Contains(b.Id) && !plan.AddedRecipes.Contains(b.RecipeId));
        if (otherBatches > 0) text.Line($"- and {otherBatches} batches of recipes that were there already");

        text.Section("INGREDIENTS ADDED", plan.AddedIngredients.Count);
        foreach (var ingredient in Sorted(plan.AddedIngredients.Select(id => old.Ingredients[id]))) text.Line($"- {Title(ingredient)}: {State(ingredient)}");

        var changed = Sorted(plan.ReplacedIngredients.Select(id => old.Ingredients[id]))
            .Select(i => (Ingredient: i, Differences: Differences(i, current.Ingredients[i.Id]).Where(d => d.Field != Packs).ToList())).Where(x => x.Differences.Count > 0).ToList();
        text.Section("CATALOG ENTRIES THAT GET BACK WHAT YOU SET (prices and sizes come back for all of them)", changed.Count);
        foreach (var (ingredient, differences) in changed)
            text.Line($"- {Title(ingredient)}: {string.Join(", ", differences.Select(d => $"{d.Field} {d.Old}"))}");

        return text.ToString();
    }

    private const string Packs = "packs";

    private sealed record Difference(string Field, string Old, string Current);

    /// <summary>The kept ingredients whose old values differ; one that is the same in both is not worth a line.</summary>
    private static List<(Ingredient Old, Ingredient Current, List<Difference> Differences)> Different(MergePlan plan) =>
        [.. plan.KeptIngredients.OrderBy(k => k.Current.Category).ThenBy(k => k.Current.Name)
            .Select(k => (k.Old, k.Current, Differences(k.Old, k.Current))).Where(k => k.Item3.Count > 0)];

    private static List<Difference> Differences(Ingredient old, Ingredient current)
    {
        return
        [
            .. new[]
            {
                Of("name", i => i.Name), Of("unit", i => i.Unit.ToString()), Of("state", State), Of("portion", i => Number(i.TypicalAmount)),
                Of("capacity", i => Number(i.Capacity)), Of("uses", i => Number(i.UsesPerItem)), Of("color", i => i.Color ?? "none"),
                Of("photo", i => i.PhotoUrl ?? "none"), Of(Packs, PackList),
            }.Where(d => d.Old != d.Current),
        ];

        Difference Of(string field, Func<Ingredient, string> value) => new(field, value(old), value(current));
    }

    private static IEnumerable<Ingredient> Sorted(IEnumerable<Ingredient> ingredients) => ingredients.OrderBy(i => i.Category).ThenBy(i => i.Name);

    private static string Title(Ingredient i) => $"[{i.Category}] {i.Name}";

    private static string Title(Recipe r) => $"[{r.Line} recipe] {r.Name}{(r.IsDeleted ? " (deleted)" : "")}";

    private static string State(Ingredient i) => i.IsDeleted ? "deleted" : i.InStock ? "in stock" : i.ToOrder ? "to order" : "not in stock";

    private static string PackList(Ingredient i) =>
        string.Join(" + ", i.Packs.OrderBy(p => p.Quantity).ThenBy(p => p.Price).Select(p => $"{Number(p.Quantity)} for {Number(p.Price)}{(p.IsChosen ? " (chosen)" : "")}"));

    private static string Number(decimal? value) => value?.ToString("0.####", CultureInfo.InvariantCulture) ?? "none";

    private static string Date(DateTimeOffset value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static void Section(this StringBuilder text, string title, int count)
    {
        text.AppendLine();
        text.Line($"{title} ({count})");
    }

    private static void Line(this StringBuilder text, FormattableString line) => text.AppendLine(line.ToString(CultureInfo.InvariantCulture));
}
