using System.Text.Json.Serialization;

namespace SoapAndSoul.Domain.Catalog;

[JsonConverter(typeof(JsonStringEnumConverter<CosmeticLine>))]
public enum CosmeticLine
{
    Soap,
    Perfume,
}

[JsonConverter(typeof(JsonStringEnumConverter<MeasureUnit>))]
public enum MeasureUnit
{
    Piece,
    Gram,
    Milliliter,
    Drop,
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
    Packaging,
    Tools,

    // Perfume (Fragrance is shared with soap)
    Bottle,
    PerfumeBase,
}

/// <summary>What an ingredient category contributes to the brewing picture.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ArtRole>))]
public enum ArtRole
{
    /// <summary>Nothing is drawn.</summary>
    None,

    /// <summary>The mold or bottle that holds the product.</summary>
    Vessel,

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
}
