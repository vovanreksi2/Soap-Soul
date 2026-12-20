using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Domain.Validation;

/// <summary>Field name → messages; empty when valid. Shape matches ASP.NET validation problems.</summary>
public sealed class ValidationErrors : Dictionary<string, string[]>
{
    public bool IsValid => Count == 0;

    public void Add(string field, string message) =>
        this[field] = TryGetValue(field, out var existing) ? [.. existing, message] : [message];
}

public static class IngredientValidator
{
    public const int MaxNameLength = 200;
    public const int MaxPacks = 30;

    public static ValidationErrors Validate(IngredientDto i)
    {
        var e = new ValidationErrors();
        if (Categories.Definition(i.Category) is not { } cat)
        {
            e.Add(nameof(i.Category), "Невідома категорія.");
            return e;
        }
        if (string.IsNullOrWhiteSpace(i.Name)) e.Add(nameof(i.Name), "Вкажіть назву.");
        else if (i.Name.Trim().Length > MaxNameLength) e.Add(nameof(i.Name), $"Назва довша за {MaxNameLength} символів.");
        if (!cat.Units.Contains(i.Unit)) e.Add(nameof(i.Unit), "Ця одиниця не підходить для категорії.");
        if (cat.HasCapacity)
        {
            if (i.Capacity is not > 0) e.Add(nameof(i.Capacity), "Вкажіть об’єм більше нуля.");
        }
        else if (cat.AmountByHand)
        {
            if (i.TypicalAmount < 0) e.Add(nameof(i.TypicalAmount), "Порція не може бути від’ємною.");
        }
        else if (i.TypicalAmount <= 0) e.Add(nameof(i.TypicalAmount), "Порція має бути більше нуля.");
        ValidatePacks(i.Packs ?? [], e); // null: a client from before the packs left them out
        if (i.UsesPerItem < 1) e.Add(nameof(i.UsesPerItem), "Кількість використань — щонайменше 1.");
        if (i.Color is not null)
        {
            if (!Palette.UsesColor(cat.Art)) e.Add(nameof(i.Color), "Ця категорія не має кольору на картинці.");
            else if (!Palette.IsValid(i.Color)) e.Add(nameof(i.Color), "Колір має бути у вигляді #RRGGBB.");
        }
        return e;
    }

    private static void ValidatePacks(IReadOnlyList<PackDto> packs, ValidationErrors e)
    {
        const string field = nameof(IngredientDto.Packs);
        if (packs.Count is < 1 or > MaxPacks)
        {
            e.Add(field, $"Фасовок має бути від 1 до {MaxPacks}.");
            return;
        }
        if (packs.Count(p => p.Chosen) != 1) e.Add(field, "Оберіть одну фасовку.");
        if (packs.Any(p => p.Quantity <= 0)) e.Add(field, "Кількість у фасовці має бути більше нуля.");
        if (packs.Any(p => p.Price <= 0)) e.Add(field, "Ціна має бути більше нуля.");
        if (packs.Select(p => p.Id).Distinct().Count() != packs.Count) e.Add(field, "Фасовка повторюється.");
    }
}

/// <summary>
/// The only check before a pack's source reaches an <c>href</c> or the database: a plain lower-case host name and an
/// https address on that host (with or without <c>www.</c>), no credentials, port or fragment.
/// </summary>
public static class PackSource
{
    public const int MaxSiteLength = 100;
    public const int MaxUrlLength = 2000;

    public static bool IsValid(PackSourceDto source) => IsSite(source.Site) && IsUrl(source.Url, source.Site);

    public static bool IsSite(string? site)
    {
        if (site is not { Length: > 0 and <= MaxSiteLength } || !site.Contains('.')) return false;
        return site.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '-')
            && !site.StartsWith('.') && !site.EndsWith('.') && !site.Contains("..") && !site.StartsWith('-')
            && Uri.CheckHostName(site) == UriHostNameType.Dns;
    }

    public static bool IsUrl(string? url, string site)
    {
        if (url is not { Length: > 0 and <= MaxUrlLength } || url.Any(c => c <= ' ' || c == '\\')) return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        return uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 && uri.IsDefaultPort && uri.Fragment.Length == 0
            && (uri.Host == site || uri.Host == "www." + site);
    }
}

public static class RecipeValidator
{
    public const int MaxNameLength = 200;
    public const int MaxDescriptionLength = 4000;

    /// <param name="lookup">Resolves ingredients referenced by the recipe (null = unknown or deleted).</param>
    public static ValidationErrors Validate(RecipeDto r, Func<Guid, IngredientDto?> lookup)
    {
        var e = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(r.Name)) e.Add(nameof(r.Name), "Вкажіть назву.");
        else if (r.Name.Length > MaxNameLength) e.Add(nameof(r.Name), $"Назва довша за {MaxNameLength} символів.");
        if (r.Description.Length > MaxDescriptionLength) e.Add(nameof(r.Description), "Опис задовгий.");
        if (r.Weight < 0) e.Add(nameof(r.Weight), "Вага не може бути від’ємною.");
        if (r.TimeMinutes < 0) e.Add(nameof(r.TimeMinutes), "Час не може бути від’ємним.");
        if (r.BatchSize < 1) e.Add(nameof(r.BatchSize), "Партія — щонайменше 1 шт.");

        if (r.Items.GroupBy(i => i.IngredientId).Any(g => g.Count() > 1))
            e.Add(nameof(r.Items), "Інгредієнт додано двічі.");

        var categories = new List<CategoryKey>();
        foreach (var item in r.Items)
        {
            var ing = lookup(item.IngredientId);
            if (ing is null) e.Add(nameof(r.Items), $"Інгредієнт {item.IngredientId} не знайдено.");
            else if (Categories.Find(r.Line, ing.Category) is null) e.Add(nameof(r.Items), $"«{ing.Name}» не підходить для цієї лінії.");
            else categories.Add(ing.Category);
            if (item.Amount < 0) e.Add(nameof(r.Items), "Кількість не може бути від’ємною.");
        }

        foreach (var cat in Categories.For(r.Line))
        {
            if (cat.Single && categories.Count(c => c == cat.Key) > 1)
                e.Add(nameof(r.Items), $"«{cat.Label}» може бути лише одна.");
            if (Categories.ExclusiveWith(r.Line, cat.Key) is { } other && cat.Key < other
                && categories.Contains(cat.Key) && categories.Contains(other))
                e.Add(nameof(r.Items), cat.Key == CategoryKey.Fragrance && other == CategoryKey.EssentialOil
                    ? "Запашки й ефірні олії не поєднуються."
                    : $"«{cat.Label}» і «{Categories.Get(r.Line, other).Label}» не поєднуються.");
        }
        return e;
    }
}

public static class BatchValidator
{
    public static ValidationErrors Validate(BatchRequest b)
    {
        var e = new ValidationErrors();
        if (b.Pieces is < BatchRequest.MinPieces or > BatchRequest.MaxPieces)
            e.Add(nameof(b.Pieces), $"Кількість — від {BatchRequest.MinPieces} до {BatchRequest.MaxPieces} шт.");
        if (b.Minutes is < BatchRequest.MinMinutes or > BatchRequest.MaxMinutes)
            e.Add(nameof(b.Minutes), $"Час — від {BatchRequest.MinMinutes} до {BatchRequest.MaxMinutes} хв.");
        if (b.PieceWeight is <= 0 or > BatchRequest.MaxPieceWeight)
            e.Add(nameof(b.PieceWeight), "Вага має бути більше нуля.");
        return e;
    }
}

public static class SettingsValidator
{
    public static ValidationErrors Validate(SettingsDto s)
    {
        var e = new ValidationErrors();
        if (s.HourlyRate is < 0 or > SettingsDto.MaxHourlyRate)
            e.Add(nameof(s.HourlyRate), $"Ставка — від 0 до {SettingsDto.MaxHourlyRate:0} грн.");
        return e;
    }
}
