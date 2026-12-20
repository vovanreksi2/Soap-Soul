using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoapAndSoul.Data.Migrations
{
    /// <inheritdoc />
    public partial class CategoryUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #77 narrowed the units of two categories: the extract lost drops (ml or grams now) and the candle dye kept only
            // grams. Rows still in drops would be refused by the validator on their next save, so they are converted here,
            // deleted ones included: first the recipe amounts (1 ml = 20 drops, and a liquid dye 1 ml ≈ 1 g), then the
            // versions of the recipes that hold them (a client with an older copy gets a 409 and the converted one), and
            // last the ingredients, whose unit the first two steps select on. Packs are left as they are: a drop is bought
            // in ml, so the quantity already is in ml (or in grams for the dye, 1 ml ≈ 1 g) and the cost stays the same;
            // a pack's site, url and date stay too. Running it again changes nothing (nothing is left in drops).
            // SQLite keeps decimals as TEXT: CAST to REAL, or the division is an integer one.
            const string inDrops = "SELECT Id FROM Ingredients WHERE Category IN ('Extract', 'Dye') AND Unit = 'Drop'";
            const string now = "strftime('%Y-%m-%d %H:%M:%S', 'now') || '+00:00'"; // as EF writes a DateTimeOffset; the client orders copies by UpdatedAt
            const string version = "'CA7E0077-0000-4000-8000-000000000077'"; // upper case, as EF writes a Guid
            migrationBuilder.Sql($"UPDATE RecipeItems SET Amount = ROUND(CAST(Amount AS REAL) / 20.0, 4) WHERE IngredientId IN ({inDrops})");
            migrationBuilder.Sql($"UPDATE Recipes SET Version = {version}, UpdatedAt = {now} WHERE Id IN (SELECT RecipeId FROM RecipeItems WHERE IngredientId IN ({inDrops}))");
            migrationBuilder.Sql("UPDATE Ingredients SET Unit = CASE Category WHEN 'Extract' THEN 'Milliliter' ELSE 'Gram' END, " +
                $"TypicalAmount = ROUND(CAST(TypicalAmount AS REAL) / 20.0, 4), Version = {version}, UpdatedAt = {now} " +
                "WHERE Category IN ('Extract', 'Dye') AND Unit = 'Drop'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Not reversed: which rows were in drops is not kept, and the amounts were rounded. The units the older code
            // allows (ml for the extract, grams for the dye) are still valid there, so nothing has to be undone.
        }
    }
}
