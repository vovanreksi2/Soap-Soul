using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoapAndSoul.Data.Migrations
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
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    IngredientId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    Price = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    IsChosen = table.Column<bool>(type: "INTEGER", nullable: false),
                    Site = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    SourceUrl = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    RefreshedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    IsGone = table.Column<bool>(type: "INTEGER", nullable: false)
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
                type: "TEXT",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PurchaseQuantity",
                table: "Ingredients",
                type: "TEXT",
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
