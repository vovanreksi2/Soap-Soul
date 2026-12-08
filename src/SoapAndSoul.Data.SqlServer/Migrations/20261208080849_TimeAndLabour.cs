using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoapAndSoul.Data.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class TimeAndLabour : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Minutes",
                table: "RecipeBatches",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PieceWeight",
                table: "RecipeBatches",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreviousMinutes",
                table: "RecipeBatches",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PreviousWeight",
                table: "RecipeBatches",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    HourlyRate = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Settings", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "Settings",
                columns: new[] { "Id", "HourlyRate", "UpdatedAt", "Version" },
                values: new object[] { 1, 0m, new DateTimeOffset(new DateTime(2026, 12, 8, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new Guid("5e771d65-0000-4000-8000-000000000001") });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Settings");

            migrationBuilder.DropColumn(
                name: "Minutes",
                table: "RecipeBatches");

            migrationBuilder.DropColumn(
                name: "PieceWeight",
                table: "RecipeBatches");

            migrationBuilder.DropColumn(
                name: "PreviousMinutes",
                table: "RecipeBatches");

            migrationBuilder.DropColumn(
                name: "PreviousWeight",
                table: "RecipeBatches");
        }
    }
}
