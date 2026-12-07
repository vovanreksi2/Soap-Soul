using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Domain.Brewing;

/// <summary>One layer of the brewing picture: one mark per ingredient that is in it, in plan order.</summary>
/// <param name="Colors">
/// One entry per mark: a colour that passed <see cref="Palette.IsValid"/>, or <c>null</c> for «no colour of its own»
/// (the picture uses a neutral default).
/// </param>
public sealed record ArtLayer(ArtRole Role, IReadOnlyList<string?> Colors)
{
    public bool On => Colors.Count > 0;
}

/// <summary>
/// The brewing picture as data: which layers are drawn, and what the caption says. What is drawn depends on which
/// ingredients are ticked, never on the order they were ticked in. How a layer looks depends on the <see cref="Shape"/>,
/// never on the line.
/// </summary>
/// <param name="Layers">One per role except <see cref="ArtRole.None"/>, in role order.</param>
/// <param name="Title">Caption: the last step, the count, or the finished word.</param>
/// <param name="Note">Caption detail.</param>
/// <param name="Count">«Додано 2 з 5» / «Усе додано»; the footer shows the same text.</param>
public sealed record BrewArt(
    ArtShape Shape, bool Finished, IReadOnlyList<ArtLayer> Layers, string Title, string Note, string Count)
{
    public const string EmptyTitle = "Ще нічого не додано";
    public const string EmptyNote = "Відмічайте, що додали, і картинка складатиметься на очах";

    public ArtLayer Layer(ArtRole role) => Layers.First(l => l.Role == role);

    /// <param name="line">Needed for the shape and the words: an empty plan has no categories to ask.</param>
    /// <param name="ticked">Ids of ingredients ticked off; ids not on the checklist are ignored.</param>
    /// <param name="lastTicked">The ingredient ticked last; its caption is shown while it is still ticked.</param>
    /// <param name="finished">The batch is recorded: every ingredient of the plan counts, ticked or not.</param>
    /// <param name="pieces">The batch size, for the finished note.</param>
    public static BrewArt For(
        CosmeticLine line, BrewPlan plan, IReadOnlySet<Guid> ticked, Guid? lastTicked, bool finished, int pieces)
    {
        var definition = Categories.Line(line);
        var total = plan.Checklist.Count;
        var done = plan.Checklist.Count(i => ticked.Contains(i.Ingredient.Id));

        // Reusable items (the mold) are not ticked off: they are there from the start.
        var marks = plan.Reusable
            .Concat(plan.Checklist.Where(i => finished || ticked.Contains(i.Ingredient.Id)))
            .ToList();
        var layers = Enum.GetValues<ArtRole>()
            .Where(r => r != ArtRole.None)
            .Select(r => new ArtLayer(r, [.. marks.Where(m => m.Category.Art == r).Select(m => Palette.IsValid(m.Ingredient.Color) ? m.Ingredient.Color : null)]))
            .ToList();

        var count = done == total ? "Усе додано" : $"Додано {done} з {total}";
        var last = lastTicked is { } id && ticked.Contains(id)
            ? plan.Checklist.FirstOrDefault(i => i.Ingredient.Id == id)
            : null;

        string title, note;
        if (finished)
        {
            title = definition.Words.Finished;
            note = $"Партію записано: {pieces} шт";
        }
        else
        {
            title = last?.Category.Caption ?? (done > 0 ? count : EmptyTitle);
            note = total > 0 && done == total
                ? $"Усе додано. Залишилось натиснути «{definition.Words.Done}»"
                : EmptyNote;
        }
        return new(definition.Shape, finished, layers, title, note, count);
    }
}
