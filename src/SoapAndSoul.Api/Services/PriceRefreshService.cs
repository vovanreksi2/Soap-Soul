using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Api.Sites;
using SoapAndSoul.Data;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Api.Services;

/// <summary>
/// «Ціни з сайтів»: reads the supplier sites and applies what they list to the packs that came from them (rules in
/// <c>docs/design/packs.md</c>, «Refresh»). Writes entities directly (the client's own saves go through <c>Mapping.Apply</c>).
/// Nothing in here knows a site by name: each <see cref="ISiteReader"/> is one.
/// </summary>
public sealed class PriceRefreshService(
    SoapAndSoulDbContext db, IEnumerable<ISiteReader> readers, PriceRefreshState state, ILogger<PriceRefreshService> log)
{
    private const int ChunkSize = 500;

    /// <summary>One row per site: the oldest read among its live packs that are still on the site.</summary>
    public async Task<IReadOnlyList<SiteDto>> SitesAsync(CancellationToken ct)
    {
        var result = new List<SiteDto>();
        foreach (var reader in readers)
        {
            // Compared in memory: SQLite cannot aggregate a DateTimeOffset.
            var dates = await db.IngredientPacks.AsNoTracking()
                .Where(p => p.Site == reader.Site && !p.IsGone && p.RefreshedAt != null)
                .Select(p => p.RefreshedAt!.Value).ToListAsync(ct);
            result.Add(new SiteDto(reader.Site, dates.Count == 0 ? null : dates.Min()));
        }
        return result;
    }

    /// <summary>
    /// Reads the sites (all of them, or the ones the ingredient has packs from) and applies the result. The same <paramref name="id"/>
    /// again returns the stored answer. A full refresh also adds the sites' new products; one ingredient's does not.
    /// </summary>
    public async Task<SaveOutcome<PriceRefreshDto>> RefreshAsync(Guid id, Guid? ingredientId, CancellationToken ct)
    {
        if (id == Guid.Empty) return SaveOutcome<PriceRefreshDto>.Invalid.Of("id", "Вкажіть ідентифікатор оновлення.");
        if (state.Get(id) is { } known) return new SaveOutcome<PriceRefreshDto>.Saved(known.Result, Created: false);

        var sites = readers.ToList();
        if (ingredientId is { } one)
        {
            var ingredient = await db.Ingredients.AsNoTracking().FirstOrDefaultAsync(i => i.Id == one, ct);
            if (ingredient is null) return new SaveOutcome<PriceRefreshDto>.NotFound();
            sites = [.. sites.Where(r => ingredient.Packs.Any(p => p.Site == r.Site))];
        }

        await state.ApplyLock.WaitAsync(ct);
        try
        {
            if (state.Get(id) is { } meanwhile) return new SaveOutcome<PriceRefreshDto>.Saved(meanwhile.Result, Created: false);

            var changed = 0;
            var failed = new List<string>();
            var conflict = false;
            var ingredients = new List<IngredientUndo>();
            var products = new List<NewProductUndo>();
            foreach (var reader in sites)
            {
                try
                {
                    var site = await RefreshSiteAsync(reader, ingredientId, ct);
                    changed += site.Ingredients.Count + site.NewProducts.Count;
                    ingredients.AddRange(site.Ingredients);
                    products.AddRange(site.NewProducts);
                }
                catch (DbUpdateConcurrencyException ex)
                {
                    // Saved by someone else twice in a row: the site was fine, so it is not reported as failed.
                    log.LogWarning(ex, "Prices from {Site} were not saved: the ingredients kept changing.", reader.Site);
                    db.ChangeTracker.Clear();
                    conflict = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    // Nothing was written for this site; the reason goes to the log (the person sees only the site).
                    log.LogWarning(ex, "Reading prices from {Site} failed.", reader.Site);
                    db.ChangeTracker.Clear();
                    failed.Add(reader.Site);
                }
            }

            var dto = new PriceRefreshDto(id, changed, failed, conflict);
            state.Add(id, new StoredRefresh(dto, new RefreshUndo(ingredients, products)));
            return new SaveOutcome<PriceRefreshDto>.Saved(dto, Created: false);
        }
        finally
        {
            state.ApplyLock.Release();
        }
    }

    /// <summary>
    /// Takes a refresh back and returns how many ingredients and entries it restored (0: everything was saved or used since);
    /// null when the refresh is unknown (never made, expired, or the app restarted). Repeating it returns the same number.
    /// </summary>
    public async Task<int?> UndoAsync(Guid id, CancellationToken ct)
    {
        if (state.Get(id) is not { } stored) return null;
        await state.ApplyLock.WaitAsync(ct);
        try
        {
            if (stored.Restored is { } done) return done;
            var now = DateTimeOffset.UtcNow;
            var restored = 0;
            foreach (var chunk in stored.Undo.Ingredients.Chunk(ChunkSize)) restored += await UndoPricesAsync(chunk, now, ct);
            foreach (var chunk in stored.Undo.NewProducts.Chunk(ChunkSize)) restored += await UndoNewProductsAsync(chunk, ct);
            stored.Restored = restored;
            return restored;
        }
        finally
        {
            state.ApplyLock.Release();
        }
    }

    // ---- One site ---------------------------------------------------------------------------------------------------

    private async Task<SiteRefresh> RefreshSiteAsync(ISiteReader reader, Guid? onlyIngredient, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var site = reader.Site;
            var linked = await db.Ingredients.Where(i => i.Packs.Any(p => p.Site == site)).ToListAsync(ct);
            var linkedUrls = linked.SelectMany(i => SitePacks(i, site)).Select(p => p.SourceUrl!).ToHashSet();
            var storedIds = (await db.Ingredients.IgnoreQueryFilters().Select(i => i.Id).ToListAsync(ct)).ToHashSet();

            var read = await state.ReadAsync(site, read => reader.ReadAsync(
                url => !linkedUrls.Contains(url) && !storedIds.Contains(CatalogSeed.IdFor(url)), state.NoExtraInfo, read), ct);
            var list = read.Products!.DistinctBy(p => p.Url).ToList();
            var products = list.ToDictionary(p => p.Url);
            EnsureNotBroken(linked, site, products);

            // A catalog entry whose site packs were all removed by hand is found again by its id.
            var byId = list.ToDictionary(p => CatalogSeed.IdFor(p.Url));
            var linkedIds = linked.Select(i => i.Id).ToHashSet();
            var unlinked = new List<(Ingredient Ingredient, string Url)>();
            foreach (var chunk in byId.Keys.Where(k => !linkedIds.Contains(k)).Chunk(ChunkSize))
                foreach (var ingredient in await db.Ingredients.Where(i => chunk.Contains(i.Id)).ToListAsync(ct))
                    unlinked.Add((ingredient, byId[ingredient.Id].Url));

            var now = DateTimeOffset.UtcNow;
            var changedIngredients = (onlyIngredient is { } one ? linked.Where(i => i.Id == one) : linked)
                .Select(i => ApplyTo(i, site, null, products, read.At, now)).OfType<IngredientUndo>().ToList();
            if (onlyIngredient is null)
                changedIngredients.AddRange(unlinked.Select(u => ApplyTo(u.Ingredient, site, u.Url, products, read.At, now)).OfType<IngredientUndo>());
            var added = onlyIngredient is null ? await AddNewProductsAsync(list, linkedUrls, storedIds, site, read.At, now, ct) : [];

            try
            {
                await db.SaveChangesAsync(ct);
                return new SiteRefresh(changedIngredients, added);
            }
            catch (DbUpdateConcurrencyException) when (attempt < 2)
            {
                // Someone saved an ingredient meanwhile: read the rows again (the site read is reused).
            }
        }
    }

    private static IEnumerable<IngredientPack> SitePacks(Ingredient ingredient, string site) =>
        ingredient.Packs.Where(p => p.Site == site && p.SourceUrl is not null);

    /// <summary>
    /// A broken page must never mark everything «немає на сайті»: when, in one line and category, more of the products the app
    /// links to the site are missing than max(10, half), the whole site fails and nothing is written. Packs already marked
    /// «немає на сайті» are not counted, so discontinued products never block later refreshes.
    /// </summary>
    private static void EnsureNotBroken(List<Ingredient> linked, string site, Dictionary<string, SiteProduct> products)
    {
        foreach (var group in linked.GroupBy(i => (i.Line, i.Category)))
        {
            var urls = group.SelectMany(i => SitePacks(i, site)).Where(p => !p.IsGone).Select(p => p.SourceUrl!).Distinct().ToList();
            var missing = urls.Count(u => !products.ContainsKey(u));
            if (missing > Math.Max(10, urls.Count / 2))
                throw new InvalidOperationException($"{missing} of {urls.Count} {group.Key.Category} products are missing from {site}; the page looks broken.");
        }
    }

    /// <summary>
    /// Matches the ingredient's site packs by (product URL, quantity): a found one takes the price and clears «немає на сайті»,
    /// a missing one gets it; sizes the ingredient has no pack of become tiles (never chosen). Own packs are not touched.
    /// Dates are the time the site was read (<paramref name="readAt"/>), so a reused read writes nothing new. Null when nothing but
    /// dates changed (then the ingredient keeps its <c>Version</c>). <paramref name="foundUrl"/> is the product an ingredient
    /// without site packs is linked to by its id: only its sizes are added back, as tiles.
    /// </summary>
    private static IngredientUndo? ApplyTo(
        Ingredient ingredient, string site, string? foundUrl, Dictionary<string, SiteProduct> products, DateTimeOffset readAt, DateTimeOffset now)
    {
        var prices = new List<PackUndo>();
        var added = new List<Guid>();
        var sitePacks = SitePacks(ingredient, site).ToList();
        foreach (var pack in sitePacks)
        {
            var size = products.GetValueOrDefault(pack.SourceUrl!)?.Packs.FirstOrDefault(s => s.Quantity == pack.Quantity);
            if (size is null)
            {
                if (pack.IsGone) continue;
                prices.Add(new PackUndo(pack.Id, pack.Price, pack.IsGone));
                pack.IsGone = true;
                continue;
            }
            if (pack.Price != size.Price || pack.IsGone)
            {
                prices.Add(new PackUndo(pack.Id, pack.Price, pack.IsGone));
                pack.Price = size.Price;
                pack.IsGone = false;
            }
            pack.RefreshedAt = readAt;
        }

        foreach (var url in sitePacks.Select(p => p.SourceUrl!).Concat(foundUrl is null ? [] : [foundUrl]).Distinct())
        {
            if (products.GetValueOrDefault(url) is not { } product || product.Unit.PurchaseUnit() != ingredient.Unit.PurchaseUnit()) continue;
            foreach (var size in product.Packs)
            {
                if (ingredient.Packs.Count >= IngredientValidator.MaxPacks) break;
                if (ingredient.Packs.Any(p => p.Quantity == size.Quantity)) continue;
                var pack = new IngredientPack
                {
                    Id = Guid.CreateVersion7(), IngredientId = ingredient.Id, Quantity = size.Quantity, Price = size.Price,
                    Site = site, SourceUrl = url, RefreshedAt = readAt,
                };
                ingredient.Packs.Add(pack);
                added.Add(pack.Id);
            }
        }

        if (prices.Count == 0 && added.Count == 0) return null;
        ingredient.UpdatedAt = now;
        ingredient.Version = Guid.NewGuid();
        return new IngredientUndo(ingredient.Id, ingredient.Version, prices, added);
    }

    /// <summary>
    /// Adds the products the app has never seen (no stored id, deleted rows included, and no live ingredient of the same line,
    /// category and name) to «Довідник»: out of stock, with the reader's chosen pack and its other sizes as tiles.
    /// </summary>
    private async Task<List<NewProductUndo>> AddNewProductsAsync(
        List<SiteProduct> products, HashSet<string> linkedUrls, HashSet<Guid> storedIds, string site, DateTimeOffset readAt, DateTimeOffset now, CancellationToken ct)
    {
        var names = (await db.Ingredients.Select(i => new { i.Line, i.Category, i.Name }).ToListAsync(ct))
            .Select(i => (i.Line, i.Category, Name: i.Name.Trim().ToLowerInvariant())).ToHashSet();
        var added = new List<NewProductUndo>();
        foreach (var product in products)
        {
            var id = CatalogSeed.IdFor(product.Url);
            if (linkedUrls.Contains(product.Url) || storedIds.Contains(id)) continue;
            var ingredient = NewIngredient(product, id, site, readAt, now);
            if (!IngredientValidator.Validate(ingredient.ToDto()).IsValid) continue;
            if (!names.Add((ingredient.Line, ingredient.Category, ingredient.Name.ToLowerInvariant()))) continue;
            db.Ingredients.Add(ingredient);
            added.Add(new NewProductUndo(id, ingredient.Version));
        }
        return added;
    }

    private static Ingredient NewIngredient(SiteProduct product, Guid id, string site, DateTimeOffset readAt, DateTimeOffset now) => new()
    {
        Id = id, Line = product.Line, Category = product.Category, Name = product.Name.Trim(), Unit = product.Unit,
        TypicalAmount = product.TypicalAmount, Capacity = product.Capacity, UsesPerItem = product.UsesPerItem,
        // The photo is shown in an <img>: only an address on the site itself is kept.
        PhotoUrl = product.PhotoUrl is { Length: <= 500 } photo && PackSource.IsUrl(photo, site) ? photo : null,
        InStock = false, Color = NameColors.For(product.Category, product.Name),
        CreatedAt = now, UpdatedAt = now, Version = Guid.NewGuid(),
        // The chosen pack has the product's id, like the seeded ones.
        Packs = [.. product.Packs.Select(s => new IngredientPack
        {
            Id = s.Quantity == product.ChosenQuantity ? id : Guid.CreateVersion7(), IngredientId = id, Quantity = s.Quantity, Price = s.Price,
            IsChosen = s.Quantity == product.ChosenQuantity, Site = site, SourceUrl = product.Url, RefreshedAt = readAt,
        })],
    };

    // ---- Undo -------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Restores prices and marks and drops added tiles of the ingredients nobody saved since the refresh; returns how many were
    /// restored. Tried again once when someone saved an ingredient meanwhile.
    /// </summary>
    private async Task<int> UndoPricesAsync(IngredientUndo[] chunk, DateTimeOffset now, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var ids = chunk.Select(u => u.IngredientId).ToList();
            var ingredients = await db.Ingredients.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
            var restored = 0;
            foreach (var undo in chunk)
            {
                if (!ingredients.TryGetValue(undo.IngredientId, out var ingredient) || ingredient.Version != undo.WrittenVersion) continue;
                ingredient.Packs.RemoveAll(p => undo.AddedPacks.Contains(p.Id));
                foreach (var before in undo.Prices)
                    if (ingredient.Packs.FirstOrDefault(p => p.Id == before.PackId) is { } pack)
                    {
                        pack.Price = before.Price;
                        pack.IsGone = before.Gone; // the date stays: the site was read
                    }
                ingredient.UpdatedAt = now;
                ingredient.Version = Guid.NewGuid();
                restored++;
            }
            try
            {
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
                return restored;
            }
            catch (DbUpdateConcurrencyException) when (attempt < 2)
            {
                // Saved by someone else while undoing: look at the rows again.
            }
        }
    }

    /// <summary>
    /// Removes the entries the refresh added unless they were saved or used in a recipe (deleted recipes included) since; returns
    /// how many went. Removed for good, so the next refresh can add them again. An entry that a recipe took in the meantime
    /// (the database refuses to delete it) is kept.
    /// </summary>
    private async Task<int> UndoNewProductsAsync(NewProductUndo[] chunk, CancellationToken ct)
    {
        var ids = chunk.Select(u => u.IngredientId).ToList();
        var ingredients = await db.Ingredients.IgnoreQueryFilters().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var used = (await db.RecipeItems.IgnoreQueryFilters().Where(i => ids.Contains(i.IngredientId)).Select(i => i.IngredientId).Distinct().ToListAsync(ct)).ToHashSet();
        var removable = chunk
            .Where(u => ingredients.TryGetValue(u.IngredientId, out var i) && i.Version == u.WrittenVersion && !used.Contains(u.IngredientId))
            .Select(u => u.IngredientId).ToList();
        foreach (var id in removable) db.Ingredients.Remove(ingredients[id]);
        try
        {
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            return removable.Count;
        }
        catch (DbUpdateException)
        {
            // A recipe took one of them (foreign key) or someone saved it meanwhile: go one by one and keep what cannot go.
            db.ChangeTracker.Clear();
        }

        var removed = 0;
        foreach (var id in removable)
        {
            var undo = chunk.First(u => u.IngredientId == id);
            try
            {
                if (await db.Ingredients.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.Id == id, ct) is not { } ingredient || ingredient.Version != undo.WrittenVersion) continue;
                db.Ingredients.Remove(ingredient);
                await db.SaveChangesAsync(ct);
                removed++;
            }
            catch (DbUpdateException) { }
            finally { db.ChangeTracker.Clear(); }
        }
        return removed;
    }

    private sealed record SiteRefresh(List<IngredientUndo> Ingredients, List<NewProductUndo> NewProducts);
}
