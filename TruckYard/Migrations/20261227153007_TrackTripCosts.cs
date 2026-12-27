using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class TrackTripCosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DepartureOdometerKm",
                table: "Trips",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EndKm",
                table: "Trips",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StartKm",
                table: "Trips",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TripExpenses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TripId = table.Column<int>(type: "INTEGER", nullable: false),
                    OperationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Category = table.Column<string>(type: "TEXT", nullable: false),
                    Receipt = table.Column<string>(type: "TEXT", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", nullable: false),
                    Liters = table.Column<decimal>(type: "TEXT", nullable: true),
                    RecordedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripExpenses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TripExpenses_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Trips_DepartedAt",
                table: "Trips",
                column: "DepartedAt");

            migrationBuilder.CreateIndex(
                name: "IX_TripExpenses_OperationId",
                table: "TripExpenses",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TripExpenses_Receipt",
                table: "TripExpenses",
                column: "Receipt",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TripExpenses_TripId",
                table: "TripExpenses",
                column: "TripId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TripExpenses");

            migrationBuilder.DropIndex(
                name: "IX_Trips_DepartedAt",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "DepartureOdometerKm",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "EndKm",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "StartKm",
                table: "Trips");
        }
    }
}
