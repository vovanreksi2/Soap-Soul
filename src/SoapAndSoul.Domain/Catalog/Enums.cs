using System.Text.Json.Serialization;

namespace SoapAndSoul.Domain.Catalog;

[JsonConverter(typeof(JsonStringEnumConverter<CosmeticLine>))]
public enum CosmeticLine
{
    Soap,
    Perfume,
    Candle,
}

[JsonConverter(typeof(JsonStringEnumConverter<MeasureUnit>))]
public enum MeasureUnit
{
    Piece,
    Gram,
    Milliliter,
    Drop,

    /// <summary>A pair (gloves); the label is «пар» after any number.</summary>
    Pair,
}

[JsonConverter(typeof(JsonStringEnumConverter<CategoryKey>))]
public enum CategoryKey
{
    // Soap
    Mold,
    SoapBase,
    Pigment,
    Extract,
    Fragrance,
    EssentialOil,

    /// <summary>«Додаткові матеріали»: what else goes into a bar, counted in pieces (a luffa).</summary>
    AdditionalMaterials,
    Packaging,
    Tools,

    // Perfume (Fragrance is shared with soap: a category is used in every line that lists it, see Categories.LinesOf)
    Bottle,
    PerfumeBase,

    // Candles (Packaging is shared with soap; the candle fragrance is its own category, in grams)
    Container,

    /// <summary>«Форма» of a candle: a mold the candle is poured into and taken out of; it excludes the container.</summary>
    CandleMold,
    Wick,
    Wax,
    Dye,
    CandleFragrance,

    /// <summary>
    /// The candle «Декор», removed in #80: no line lists it, and the data step moved its rows to <see cref="Tools"/>. Kept
    /// only so a stored or sent value still reads (and is refused as an unknown category); never use it in new code.
    /// </summary>
    [Obsolete("No line uses Decor since #80; its rows are consumables now.")]
    Decor,
}

/// <summary>What an ingredient category contributes to the brewing picture.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ArtRole>))]
public enum ArtRole
{
    /// <summary>Nothing is drawn.</summary>
    None,

    /// <summary>The mold, bottle or container that holds the product.</summary>
    Vessel,

    /// <summary>The wick standing in the container.</summary>
    Wick,

    /// <summary>The base that fills the vessel.</summary>
    Fill,

    /// <summary>Colour.</summary>
    Tint,

    /// <summary>Fragrance: wisps above the product.</summary>
    Scent,

    /// <summary>Specks inside the fill.</summary>
    Inclusion,

    /// <summary>Packaging around the finished piece.</summary>
    Wrap,
}

/// <summary>The silhouette of the brewing picture; it also decides what the finished state looks like.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ArtShape>))]
public enum ArtShape
{
    /// <summary>A mold; finished: the mold lets go of the bar.</summary>
    Mold,

    /// <summary>A bottle; finished: the cap goes on.</summary>
    Bottle,

    /// <summary>A jar with a wick; finished: the candle lights.</summary>
    Jar,
}
