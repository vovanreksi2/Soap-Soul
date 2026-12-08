using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data.Catalog;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Catalog;
using static SoapAndSoul.Domain.Catalog.CategoryKey;
using static SoapAndSoul.Domain.Catalog.MeasureUnit;

namespace SoapAndSoul.Data;

/// <summary>
/// Sample recipes for a fresh development database. Soap recipes use the supplier catalog
/// (<see cref="CatalogSeed"/>); the categories it lacks, the perfume line and the candle line get sample ingredients.
/// Each line has made recipes with batches, one draft, and the soap line one ingredient that ran out.
/// </summary>
public static class SeedData
{
    private static Ingredient NewIngredient(CosmeticLine line, CategoryKey cat, string name, MeasureUnit unit, decimal typical,
        decimal qty, decimal price, decimal? capacity, int uses, bool inStock, string? color, DateTimeOffset now)
    {
        var id = Guid.CreateVersion7();
        return new Ingredient
        {
            Id = id, Line = line, Category = cat, Name = name, Unit = unit, TypicalAmount = typical,
            Packs = [new IngredientPack { Id = Guid.CreateVersion7(), IngredientId = id, Quantity = qty, Price = price, IsChosen = true }],
            Capacity = capacity, UsesPerItem = uses, InStock = inStock, Color = color,
            CreatedAt = now, UpdatedAt = now, Version = Guid.NewGuid(),
        };
    }

    public static async Task SeedIfEmptyAsync(SoapAndSoulDbContext db, CancellationToken ct = default)
    {
        await CatalogSeed.SeedAsync(db, ct);
        if (await db.Recipes.IgnoreQueryFilters().AnyAsync(ct)) return;

        var now = DateTimeOffset.UtcNow;
        var ingredients = new Dictionary<string, Ingredient>();
        var ids = new Dictionary<string, Guid>();

        void I(string key, CosmeticLine line, CategoryKey cat, string name, MeasureUnit unit, decimal typical,
            decimal qty, decimal price, decimal? capacity = null, int uses = 1, bool inStock = true, string? color = null) =>
            ingredients[key] = NewIngredient(line, cat, name, unit, typical, qty, price, capacity, uses, inStock, color, now);

        void C(string key, CategoryKey cat, string name) => ids[key] = CatalogSeed.Get(cat, name).Id;

        const CosmeticLine S = CosmeticLine.Soap, P = CosmeticLine.Perfume, K = CosmeticLine.Candle;
        C("m1", Mold, "Лаванда 71г форма пластикова");
        C("m2", Mold, "Прямокутник 84 г форма пластикова");
        C("m3", Mold, "Прямокутник міні 54 г форма пластикова");
        C("b1", SoapBase, "Мильна основа Neri Ultra White біла, Україна");
        C("b2", SoapBase, "Мильна основа Neri Ultra прозора, Україна");
        C("b3", SoapBase, "Мильна основа Velona Goats Milk sls free біла 1 кг");
        C("f2", Fragrance, "Ароматна кава");
        C("p1", Pigment, "Рідкий барвник фіолетовий");
        C("p2", Pigment, "Пігмент перламутровий мідний");
        C("x1", Extract, "Рідкий екстракт квіток Ромашки гліколевий");
        I("e1", S, EssentialOil, "Лаванда французька", Drop, 12, 10, 210);
        I("e2", S, EssentialOil, "Апельсин солодкий", Drop, 14, 10, 120);
        I("e3", S, EssentialOil, "Евкаліпт", Drop, 10, 10, 140);
        I("t1", S, Tools, "Рукавички", Piece, 1, 100, 250);
        I("o1", S, Packaging, "Крафт-коробка", Piece, 1, 50, 400, inStock: false);
        I("o2", S, Packaging, "Етикетка", Piece, 1, 100, 250);
        I("v1", P, Bottle, "Флакон-спрей 30 мл", Piece, 1, 1, 45, 30);
        I("v2", P, Bottle, "Роллер 10 мл", Piece, 1, 1, 22, 10);
        I("pb1", P, PerfumeBase, "Парфумерний спирт", Milliliter, 30, 500, 380, color: "#F7F4F0");
        I("pb2", P, PerfumeBase, "Олія жожоба", Milliliter, 10, 100, 260, color: "#E7B765");
        I("pf1", P, Fragrance, "Жасмин самбак", Drop, 40, 10, 190);
        I("pf2", P, Fragrance, "Бергамот", Drop, 12, 10, 140);
        I("pf3", P, Fragrance, "Кедр атласький", Drop, 8, 10, 160);
        I("pf4", P, Fragrance, "Білий мускус", Drop, 15, 10, 200);

        I("cc1", K, Container, "Склянка «Скандинавія» 200 мл", Piece, 1, 1, 38, 170);
        I("cc2", K, Container, "Жерстянка з кришкою 100 мл", Piece, 1, 1, 29, 85);
        I("cw1", K, Wick, "Бавовняний ґніт ECO 6 з тримачем", Piece, 1, 100, 320);
        I("cw2", K, Wick, "Дерев’яний ґніт 13 мм", Piece, 1, 50, 450, inStock: false);
        I("cx1", K, Wax, "Соєвий віск Golden Wax 464", Gram, 170, 1000, 390, color: "#F3EAD9");
        I("cx2", K, Wax, "Кокосово-соєвий віск", Gram, 170, 1000, 520, inStock: false, color: "#F7F4F0");
        I("cd1", K, Dye, "Бузковий барвник для свічок", Gram, 0.5m, 10, 85, color: "#B49BE6");
        I("cd2", K, Dye, "Медовий барвник для свічок", Gram, 0.4m, 10, 85, color: "#E7B765");
        I("cf1", K, Fragrance, "Лаванда й ваніль для свічок", Gram, 14, 100, 240);
        I("cf2", K, Fragrance, "Сандал і кедр для свічок", Gram, 7, 100, 260, inStock: false);
        I("cdc1", K, Decor, "Сухоцвіти лаванди", Gram, 1, 50, 180, color: "#8E6AD8");
        I("co1", K, Packaging, "Етикетка кругла", Piece, 1, 100, 250);

        DateTimeOffset DaysAgo(double days) => now.AddDays(-days);

        // created: days ago. batches: (days ago, pieces); none makes a draft. Distinct times keep «Нещодавні» stable.
        Recipe R(CosmeticLine line, string name, string desc, decimal weight, int time, double created, (double Days, int Pieces)[] batches,
            params (string Key, decimal Amount)[] items)
        {
            var r = new Recipe
            {
                Id = Guid.CreateVersion7(), Line = line, Name = name, Description = desc, Weight = weight, TimeMinutes = time,
                BatchSize = 6, IsDraft = batches.Length == 0,
                CreatedAt = DaysAgo(created), UpdatedAt = DaysAgo(created), Version = Guid.NewGuid(),
            };
            r.Items = items.Select((x, i) => new RecipeItem
            {
                RecipeId = r.Id, IngredientId = ids.TryGetValue(x.Key, out var id) ? id : ingredients[x.Key].Id, Amount = x.Amount, Position = i,
            }).ToList();
            r.Batches = batches.Select(b => new RecipeBatch
            {
                Id = Guid.CreateVersion7(), RecipeId = r.Id, Pieces = b.Pieces,
                CreatedAt = DaysAgo(b.Days), UpdatedAt = DaysAgo(b.Days), Version = Guid.NewGuid(),
            }).ToList();
            return r;
        }

        // The catalog entries the samples use are ones the user owns.
        var used = ids.Values.ToList();
        await db.Ingredients.Where(i => used.Contains(i.Id)).ForEachAsync(i => i.InStock = true, ct);

        db.Ingredients.AddRange(ingredients.Values);
        db.Recipes.AddRange(
            R(S, "Лавандове мило", "Ніжне біле мило з французькою лавандою та фіолетовими розводами.", 71, 40,
                60, [(2, 12), (14, 8)], ("m1", 1), ("b1", 71), ("e1", 12), ("p1", 3), ("o1", 1)),
            R(S, "Кавовий брусок-скраб", "Скрабуюче мило з меленою кавою — для рук після кухні.", 84, 35,
                59, [(5, 6), (26, 6)], ("m2", 1), ("b2", 84), ("f2", 15), ("o2", 1)),
            R(S, "Цитрусовий ранок", "Прозоре мило з апельсином і мідними іскрами.", 54, 30,
                3, [], ("m3", 1), ("b2", 54), ("e2", 14), ("p2", 1)),
            R(S, "Ромашка для малюків", "Без запашки, на козячому молоці з екстрактом ромашки.", 84, 45,
                58, [(20, 6)], ("m2", 1), ("b3", 84), ("x1", 3), ("o1", 1)),
            R(P, "Нічний жасмин", "Густий квітковий шлейф з мускусом.", 30, 20,
                60, [(9, 4)], ("v1", 1), ("pb1", 30), ("pf1", 40), ("pf4", 15)),
            R(P, "Бергамот і кедр", "Свіжий деревний роллер на жожобі.", 10, 15,
                4, [], ("v2", 1), ("pb2", 10), ("pf2", 12), ("pf3", 8)),
            R(K, "Лавандова свічка у склянці", "Соєва бузкова свічка з лавандою й ваніллю, сухоцвіти зверху.", 170, 25,
                30, [(3, 4), (17, 4)], ("cc1", 1), ("cw1", 1), ("cx1", 170), ("cd1", 0.5m), ("cf1", 14), ("cdc1", 1), ("co1", 1)),
            R(K, "Медова жерстянка", "Тепла медова свічка в жерстянці з кришкою — у подарунок.", 85, 20,
                2, [], ("cc2", 1), ("cw1", 1), ("cx1", 85), ("cd2", 0.4m), ("cf2", 7), ("co1", 1)));
        await db.SaveChangesAsync(ct);
    }
}
