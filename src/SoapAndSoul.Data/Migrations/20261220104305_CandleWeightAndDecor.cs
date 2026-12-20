using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoapAndSoul.Data.Migrations
{
    /// <inheritdoc />
    public partial class CandleWeightAndDecor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #80 removed the candle «Декор»; the owner moved its rows to «Витратні матеріали» (Tools), deleted ones
            // included, so nothing is left in a category no line defines. Tools counts pieces (or pairs), so a row in grams
            // becomes pieces with the same numbers (its recipe amounts and packs are not converted: a gram of dried flowers
            // has no piece count to convert to). Tools has no colour on the picture and is not typed by hand, so the colour
            // goes and a portion of 0 becomes 1. The recipes that hold them get a new version first (the step selects on
            // the category), then every candle recipe drops its weight, deleted ones too; a device with an older copy gets
            // a 409 and the new one. Running it again changes nothing.
            // SQLite keeps decimals as TEXT: CAST to REAL, or the comparison is a text one.
            const string decor = "SELECT Id FROM Ingredients WHERE Category = 'Decor'";
            const string now = "strftime('%Y-%m-%d %H:%M:%S', 'now') || '+00:00'"; // as EF writes a DateTimeOffset; the client orders copies by UpdatedAt
            const string version = "'CA7E0080-0000-4000-8000-000000000080'"; // upper case, as EF writes a Guid
            migrationBuilder.Sql($"UPDATE Recipes SET Version = {version}, UpdatedAt = {now} WHERE Id IN (SELECT RecipeId FROM RecipeItems WHERE IngredientId IN ({decor}))");
            migrationBuilder.Sql($"UPDATE Recipes SET Weight = NULL, Version = {version}, UpdatedAt = {now} WHERE Line = 'Candle' AND Weight IS NOT NULL");
            migrationBuilder.Sql("UPDATE Ingredients SET Category = 'Tools', Unit = 'Piece', Color = NULL, " +
                $"TypicalAmount = CASE WHEN CAST(TypicalAmount AS REAL) > 0 THEN TypicalAmount ELSE 1 END, Version = {version}, UpdatedAt = {now} " +
                "WHERE Category = 'Decor'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Not reversed: the moved «Декор» rows stay consumables (the older code allows Tools in pieces), and the
            // candle weights that were dropped are not kept.
        }
    }
}
