using Microsoft.EntityFrameworkCore.Migrations;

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
