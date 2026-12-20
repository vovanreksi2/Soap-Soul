using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Domain.Contracts;

/// <summary>
/// An ingredient (component) with the packs it is sold in. It belongs to its category only: the lines it can be used in are
/// <see cref="Categories.LinesOf"/> of <see cref="Category"/>.
/// </summary>
/// <param name="Packs">
/// The sizes it is sold in (1–30): exactly one is chosen, the one bought and the one the cost uses.
/// Their unit is <see cref="Catalog.Units.PurchaseUnit"/> of <see cref="Unit"/>.
/// </param>
/// <param name="TypicalAmount">Default amount added to a recipe; 1 for mold/bottle. Unused (stored as is, may be 0) for categories with <c>AmountByHand</c>.</param>
/// <param name="Capacity">Mold weight (г) or bottle volume (мл); only for categories with capacity.</param>
/// <param name="UsesPerItem">How many recipes one purchased item serves (molds are reused); 1 otherwise.</param>
/// <param name="InStock">Whether the user has it; supplier-catalog entries start as reference only.</param>
/// <param name="Version">Optimistic-concurrency token; null when the ingredient is new.</param>
/// <param name="Color">
/// <c>#RRGGBB</c> on the brewing picture, only for categories whose art role uses colour (<see cref="Palette.UsesColor"/>);
/// <c>null</c> means «Без кольору».
/// </param>
/// <param name="ToOrder">
/// «Треба замовити»: the user has to order it. Only meaningful while <paramref name="InStock"/> is false (a save stores
/// <c>ToOrder &amp;&amp; !InStock</c>); see <see cref="Shopping.Stock"/>.
/// </param>
public sealed record IngredientDto(
    Guid Id,
    CategoryKey Category,
    string Name,
    MeasureUnit Unit,
    decimal TypicalAmount,
    IReadOnlyList<PackDto> Packs,
    decimal? Capacity,
    int UsesPerItem,
    string? PhotoUrl,
    bool InStock = true,
    Guid? Version = null,
    string? Color = null,
    bool ToOrder = false)
{
    /// <summary>The pack that is bought (a method, so it is not serialized); null only for an invalid ingredient with no packs.</summary>
    public PackDto? ChosenPack() => Packs.FirstOrDefault(p => p.Chosen) ?? Packs.FirstOrDefault();
}

/// <summary>One size an ingredient is sold in.</summary>
/// <param name="Quantity">In <see cref="Catalog.Units.PurchaseUnit"/> of the ingredient's unit.</param>
/// <param name="Price">UAH for the whole pack.</param>
/// <param name="Chosen">The pack that is bought and costed; exactly one per ingredient.</param>
/// <param name="Source">Where it came from; null for a pack typed by hand.</param>
public sealed record PackDto(Guid Id, decimal Quantity, decimal Price, bool Chosen, PackSourceDto? Source = null);

/// <summary>A supplier site a pack was read from.</summary>
/// <param name="Site">A plain host name such as <c>aromasoap.com.ua</c>.</param>
/// <param name="Url">The product page, https on <paramref name="Site"/>.</param>
/// <param name="Gone">The pack is no longer on the site.</param>
public sealed record PackSourceDto(string Site, string Url, DateTimeOffset RefreshedAt, bool Gone = false);

/// <summary>A supplier site the app can read prices from.</summary>
/// <param name="Site">A plain host name such as <c>aromasoap.com.ua</c>.</param>
/// <param name="RefreshedAt">The oldest read of the site's live packs; null while none has a source from it.</param>
public sealed record SiteDto(string Site, DateTimeOffset? RefreshedAt);

/// <summary>Starts a refresh (the client generates the id of <c>PUT /api/price-refreshes/{id}</c>, so a repeat is idempotent).</summary>
/// <param name="IngredientId">Refresh only this ingredient (no new products); null reads every site and adds new products.</param>
public sealed record PriceRefreshRequest(Guid? IngredientId = null);

/// <summary>What a refresh did.</summary>
/// <param name="Changed">Ingredients whose packs changed or were added, plus new products.</param>
/// <param name="Failed">The sites that could not be read (nothing was written for them).</param>
/// <param name="Conflict">Ingredients were saved by someone else while a site's prices were applied, so they were not (the site was fine).</param>
public sealed record PriceRefreshDto(Guid Id, int Changed, IReadOnlyList<string> Failed, bool Conflict = false);

public sealed record RecipeItemDto(Guid IngredientId, decimal Amount);

/// <summary>A recipe saved as one document: metadata and its full composition.</summary>
/// <param name="Weight">Weight of one piece (г for soap, мл for perfume); null in a line without one (candles,
/// <see cref="LineDefinition.HasWeight"/>): the server stores null there whatever is sent.</param>
/// <param name="BatchSize">Pieces of the first batch; later batches start from the last one's count.</param>
/// <param name="Version">Optimistic-concurrency token; null when the recipe is new.</param>
/// <param name="CreatedAt">Set by the server; ignored on input.</param>
/// <param name="IsDraft">A new recipe that has never been made. Set by the server; ignored on input.</param>
/// <param name="LastBatch">The most recent batch made. Set by the server; ignored on input.</param>
public sealed record RecipeDto(
    Guid Id,
    CosmeticLine Line,
    string Name,
    string Description,
    decimal? Weight,
    int TimeMinutes,
    int BatchSize,
    string? PhotoUrl,
    IReadOnlyList<RecipeItemDto> Items,
    Guid? Version = null,
    DateTimeOffset? UpdatedAt = null,
    DateTimeOffset? CreatedAt = null,
    bool IsDraft = false,
    RecipeBatchDto? LastBatch = null)
{
    /// <summary>Pieces the next batch starts with: the last batch's count, otherwise <see cref="BatchSize"/>.</summary>
    public int NextBatchSize() => LastBatch?.Pieces ?? BatchSize;

    /// <summary>For the «Нещодавні» sort: the last batch, or when the recipe was created if that is newer.</summary>
    public DateTimeOffset RecentAt()
    {
        var created = CreatedAt ?? DateTimeOffset.MinValue;
        return LastBatch is { } last && last.BrewedAt > created ? last.BrewedAt : created;
    }
}

/// <summary>One batch of a recipe that was made.</summary>
/// <param name="BrewedAt">When it was recorded, set by the server.</param>
public sealed record RecipeBatchDto(Guid Id, DateTimeOffset BrewedAt, int Pieces);

/// <summary>Records a batch; the batch id is in the path, so a retried request records it once.</summary>
/// <param name="Minutes">The measured time of the batch; becomes the recipe's <c>TimeMinutes</c>. Null: not measured, the recipe's time stays.</param>
/// <param name="PieceWeight">The weight of one piece as made; becomes the recipe's <c>Weight</c>. Null: the recipe's weight stays.
/// Ignored in a line without a weight (candles).</param>
public sealed record BatchRequest(int Pieces, int? Minutes = null, decimal? PieceWeight = null)
{
    public const int MinPieces = 1;
    public const int MaxPieces = 999;
    public const int MinMinutes = 1;
    public const int MaxMinutes = 10080; // a week
    public const decimal MaxPieceWeight = 1_000_000;
}

/// <summary>Settings shared by every device.</summary>
/// <param name="HourlyRate">What an hour of work costs, UAH; 0 means labour is not counted.</param>
/// <param name="Version">Optimistic-concurrency token, as for the other documents.</param>
public sealed record SettingsDto(decimal HourlyRate, Guid? Version = null)
{
    public const decimal MaxHourlyRate = 100_000;
}

public sealed record ImageUploadResult(string Url);

/// <summary>Dictated text (from speech recognition) to turn into a recipe draft.</summary>
public sealed record RecipeDraftRequest(CosmeticLine Line, string Transcript)
{
    public const int MaxTranscriptLength = 4000;
}

/// <summary>An ingredient mentioned in a dictated recipe.</summary>
/// <param name="SpokenName">How the user called it; shown when it matched nothing in the catalog.</param>
/// <param name="IngredientId">Matched catalog ingredient; null when nothing matched.</param>
/// <param name="Amount">Amount as dictated, in <paramref name="Unit"/>; null when not said.</param>
public sealed record RecipeDraftItemDto(
    string SpokenName,
    Guid? IngredientId,
    CategoryKey? Category,
    decimal? Amount,
    MeasureUnit? Unit);

/// <summary>What the user dictated, structured; null fields were not mentioned.</summary>
/// <param name="Notes">Remarks about parts of the dictation that could not be interpreted.</param>
public sealed record RecipeDraftDto(
    string? Name,
    string? Description,
    decimal? Weight,
    int? TimeMinutes,
    IReadOnlyList<RecipeDraftItemDto> Items,
    IReadOnlyList<string> Notes);

/// <summary>Optional server features the client adapts to.</summary>
public sealed record FeaturesDto(bool VoiceDrafts);
