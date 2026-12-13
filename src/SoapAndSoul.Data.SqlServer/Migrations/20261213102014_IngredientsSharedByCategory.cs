using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoapAndSoul.Data.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class IngredientsSharedByCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // First the data: the candle fragrance becomes its own category (deleted rows included, the Line column is
            // still there), then the line stops being stored: the category says where an ingredient is used.
            migrationBuilder.Sql("UPDATE Ingredients SET Category = 'CandleFragrance' WHERE Line = 'Candle' AND Category = 'Fragrance'");

            migrationBuilder.DropIndex(
                name: "IX_Ingredients_Line_Category",
                table: "Ingredients");

            migrationBuilder.DropColumn(
                name: "Line",
                table: "Ingredients");

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_Category",
                table: "Ingredients",
                column: "Category");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Ingredients_Category",
                table: "Ingredients");

            migrationBuilder.AddColumn<string>(
                name: "Line",
                table: "Ingredients",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_Line_Category",
                table: "Ingredients",
                columns: new[] { "Line", "Category" });

            // Best effort: the line of an ingredient is the first line that uses its category.
            migrationBuilder.Sql("UPDATE Ingredients SET Line = CASE " +
                "WHEN Category IN ('Container', 'Wick', 'Wax', 'Dye', 'CandleFragrance', 'Decor') THEN 'Candle' " +
                "WHEN Category IN ('Bottle', 'PerfumeBase') THEN 'Perfume' ELSE 'Soap' END");
            migrationBuilder.Sql("UPDATE Ingredients SET Category = 'Fragrance' WHERE Category = 'CandleFragrance'");
        }
    }
}
