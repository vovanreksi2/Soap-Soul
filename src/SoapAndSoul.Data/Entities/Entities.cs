using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Data.Entities;

/// <summary>
/// Common columns. Ids are client-generated Guids and <see cref="Version"/> is an
/// optimistic-concurrency token, so records can later be created offline and synced.
/// Deletes are soft (tombstones), which a future sync also needs.
/// </summary>
public abstract class TrackedEntity
{
    public Guid Id { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid Version { get; set; }
    public bool IsDeleted { get; set; }
}

public class Ingredient : TrackedEntity
{
    public CategoryKey Category { get; set; }
    public string Name { get; set; } = "";
    public MeasureUnit Unit { get; set; }
    public decimal TypicalAmount { get; set; }
    public decimal? Capacity { get; set; }
    public int UsesPerItem { get; set; } = 1;
    public string? PhotoUrl { get; set; }
    /// <summary>False for supplier-catalog entries the user only keeps for reference.</summary>
    public bool InStock { get; set; } = true;
    /// <summary>«Треба замовити»: only while not <see cref="InStock"/>; a save stores <c>ToOrder &amp;&amp; !InStock</c>.</summary>
    public bool ToOrder { get; set; }
    /// <summary><c>#RRGGBB</c> upper case for the brewing picture; null means «Без кольору».</summary>
    public string? Color { get; set; }
    /// <summary>The sizes it is sold in; replaced as a set from the DTO (no tombstones). Always loaded with the ingredient.</summary>
    public List<IngredientPack> Packs { get; set; } = [];
}

/// <summary>
/// One size an ingredient is sold in. The ingredient's <see cref="TrackedEntity.Version"/> covers its packs.
/// Exactly one is chosen (the one bought and costed). A pack read from a supplier site has a <see cref="Site"/>.
/// </summary>
public class IngredientPack
{
    public Guid Id { get; set; }
    public Guid IngredientId { get; set; }
    public decimal Quantity { get; set; }
    public decimal Price { get; set; }
    public bool IsChosen { get; set; }
    /// <summary>Host name of the supplier site, e.g. <c>aromasoap.com.ua</c>; null for a pack typed by hand.</summary>
    public string? Site { get; set; }
    public string? SourceUrl { get; set; }
    public DateTimeOffset? RefreshedAt { get; set; }
    /// <summary>The site no longer lists this pack.</summary>
    public bool IsGone { get; set; }

    public Ingredient Ingredient { get; set; } = null!;
}

public class Recipe : TrackedEntity
{
    public CosmeticLine Line { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Weight of one piece; null in a line without one (candles).</summary>
    public decimal? Weight { get; set; }
    public int TimeMinutes { get; set; }
    /// <summary>Pieces of the first batch; later batches start from the last one's count.</summary>
    public int BatchSize { get; set; } = 1;
    public string? PhotoUrl { get; set; }
    /// <summary>Set when the recipe is created; a recipe with a batch is never shown as a draft.</summary>
    public bool IsDraft { get; set; }
    public List<RecipeItem> Items { get; set; } = [];
    public List<RecipeBatch> Batches { get; set; } = [];
}

/// <summary>A batch that was made. <see cref="TrackedEntity.CreatedAt"/> is when; undo soft-deletes it.</summary>
public class RecipeBatch : TrackedEntity
{
    public Guid RecipeId { get; set; }
    public int Pieces { get; set; }
    /// <summary>The measured time the batch wrote into <see cref="Recipe.TimeMinutes"/>; null when it did not.</summary>
    public int? Minutes { get; set; }
    /// <summary>The recipe's time before this batch wrote <see cref="Minutes"/>, so undo can restore it.</summary>
    public int? PreviousMinutes { get; set; }
    /// <summary>The weight of one piece the batch wrote into <see cref="Recipe.Weight"/>; null when it did not.</summary>
    public decimal? PieceWeight { get; set; }
    /// <summary>The recipe's weight before this batch wrote <see cref="PieceWeight"/>.</summary>
    public decimal? PreviousWeight { get; set; }
}

/// <summary>The one row of settings shared by every device.</summary>
public class AppSettings
{
    public const int SingleId = 1;
    public static readonly Guid InitialVersion = new("5e771d65-0000-4000-8000-000000000001");

    public int Id { get; set; } = SingleId;
    public decimal HourlyRate { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid Version { get; set; } = InitialVersion;
}

public class RecipeItem
{
    public Guid RecipeId { get; set; }
    public Guid IngredientId { get; set; }
    public decimal Amount { get; set; }
    /// <summary>Keeps the order the user added items in.</summary>
    public int Position { get; set; }

    public Recipe Recipe { get; set; } = null!;
    public Ingredient Ingredient { get; set; } = null!;
}
