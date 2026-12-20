using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoapAndSoul.Data.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class RecipeWeightNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #80, decision 18: a candle has no weight, so the column takes null. The data step is the next migration: on
            // SQLite this change rebuilds the table at the end of the migration, after any SQL written here.
            migrationBuilder.AlterColumn<decimal>(
                name: "Weight",
                table: "Recipes",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Recipes SET Weight = 0 WHERE Weight IS NULL"); // the column takes a value again
            migrationBuilder.AlterColumn<decimal>(
                name: "Weight",
                table: "Recipes",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4,
                oldNullable: true);
        }
    }
}
