using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SoapAndSoul.Data.Migrations;

#nullable disable

namespace SoapAndSoul.Data.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class IngredientPacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IngredientPacks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    IsChosen = table.Column<bool>(type: "bit", nullable: false),
                    Site = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SourceUrl = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RefreshedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsGone = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientPacks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IngredientPacks_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IngredientPacks_IngredientId",
                table: "IngredientPacks",
                column: "IngredientId");

            // Every ingredient (deleted ones too) gets one chosen pack from its purchase; the pack takes the ingredient's id.
            migrationBuilder.Sql(
                "INSERT INTO IngredientPacks (Id, IngredientId, Quantity, Price, IsChosen, IsGone) " +
                "SELECT Id, Id, PurchaseQuantity, PurchasePrice, 1, 0 FROM Ingredients");

            // Catalog rows the owner has not edited get their source, once, with the table.
            IngredientPackSourceBackfill.Apply(migrationBuilder);

            migrationBuilder.DropColumn(
                name: "PurchasePrice",
                table: "Ingredients");

            migrationBuilder.DropColumn(
                name: "PurchaseQuantity",
                table: "Ingredients");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PurchasePrice",
                table: "Ingredients",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PurchaseQuantity",
                table: "Ingredients",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql(
                "UPDATE Ingredients SET " +
                "PurchaseQuantity = (SELECT p.Quantity FROM IngredientPacks p WHERE p.IngredientId = Ingredients.Id AND p.IsChosen = 1), " +
                "PurchasePrice = (SELECT p.Price FROM IngredientPacks p WHERE p.IngredientId = Ingredients.Id AND p.IsChosen = 1)");

            migrationBuilder.DropTable(
                name: "IngredientPacks");
        }
    }
}
