using Microsoft.EntityFrameworkCore.Migrations;
using SoapAndSoul.Data.Migrations;

#nullable disable

namespace SoapAndSoul.Data.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class IngredientColor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Color",
                table: "Ingredients",
                type: "nvarchar(7)",
                maxLength: 7,
                nullable: true);

            // Gives the supplier-catalog rows that already exist their colour, once, with the column.
            IngredientColorBackfill.Apply(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Color",
                table: "Ingredients");
        }
    }
}
