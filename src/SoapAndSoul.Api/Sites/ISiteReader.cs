using SoapAndSoul.Domain.Catalog;

namespace SoapAndSoul.Api.Sites;

/// <summary>One size of a product on a supplier site.</summary>
/// <param name="Quantity">In the purchase unit of the product's unit (мл for drops).</param>
/// <param name="Price">UAH for the whole pack.</param>
public sealed record SitePack(decimal Quantity, decimal Price);

/// <summary>A product as a supplier site lists it, already in the app's terms (line, category, unit).</summary>
/// <param name="Url">The product page; with the quantity it identifies a pack.</param>
/// <param name="Capacity">Mold weight; only known for molds that are new to the app (an existing product needs none).</param>
/// <param name="Packs">Every size on the site, one per quantity, all in one unit family.</param>
/// <param name="ChosenQuantity">The size the app picks when it adds the product (its quantity is one of <paramref name="Packs"/>).</param>
public sealed record SiteProduct(
    string Url, CosmeticLine Line, CategoryKey Category, string Name, MeasureUnit Unit, decimal TypicalAmount,
    decimal? Capacity, int UsesPerItem, string? PhotoUrl, IReadOnlyList<SitePack> Packs, decimal ChosenQuantity);

/// <summary>
/// Reads the products of one supplier site. A site is one class that implements this; nothing else in the app knows which
/// sites exist (see <see cref="SiteSetup.AddSiteReader{T}"/>).
/// </summary>
public interface ISiteReader
{
    /// <summary>A plain host name such as <c>aromasoap.com.ua</c>; the <c>Site</c> of the packs it reads.</summary>
    string Site { get; }

    /// <summary>
    /// Reads every product of the site. <paramref name="isNew"/> says whether the app has never seen a product page, so the
    /// reader only fetches extra pages for products that need them. <paramref name="noExtraInfo"/> holds the product pages that
    /// were fetched before and gave nothing (or failed): they are skipped, and the reader adds the ones that gave nothing now (so the
    /// page budget goes to other products). Throws when the site cannot be read.
    /// </summary>
    Task<IReadOnlyList<SiteProduct>> ReadAsync(Func<string, bool> isNew, ISet<string> noExtraInfo, CancellationToken ct);
}
