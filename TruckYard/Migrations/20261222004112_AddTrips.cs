using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class AddTrips : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TripId",
                table: "Nfes",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TripId",
                table: "Cargos",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Trips",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TruckId = table.Column<int>(type: "INTEGER", nullable: false),
                    Origin = table.Column<string>(type: "TEXT", nullable: false),
                    Destination = table.Column<string>(type: "TEXT", nullable: false),
                    DepartedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Trips", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Trips_Trucks_TruckId",
                        column: x => x.TruckId,
                        principalTable: "Trucks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Nfes_TripId",
                table: "Nfes",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_Cargos_TripId",
                table: "Cargos",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_Trips_TruckId",
                table: "Trips",
                column: "TruckId",
                unique: true,
                filter: "CompletedAt IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Cargos_Trips_TripId",
                table: "Cargos",
                column: "TripId",
                principalTable: "Trips",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Nfes_Trips_TripId",
                table: "Nfes",
                column: "TripId",
                principalTable: "Trips",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Cargos_Trips_TripId",
                table: "Cargos");

            migrationBuilder.DropForeignKey(
                name: "FK_Nfes_Trips_TripId",
                table: "Nfes");

            migrationBuilder.DropTable(
                name: "Trips");

            migrationBuilder.DropIndex(
                name: "IX_Nfes_TripId",
                table: "Nfes");

            migrationBuilder.DropIndex(
                name: "IX_Cargos_TripId",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "TripId",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "TripId",
                table: "Cargos");
        }
    }
}
