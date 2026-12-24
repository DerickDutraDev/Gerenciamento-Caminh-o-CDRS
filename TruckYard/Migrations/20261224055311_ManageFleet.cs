using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class ManageFleet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "NextServiceKm",
                table: "Trucks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OdometerKm",
                table: "Trucks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DriverAtDeparture",
                table: "Trips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Drivers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    LicenseExpiresOn = table.Column<DateOnly>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Drivers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Maintenance",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TruckId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    StartKm = table.Column<int>(type: "INTEGER", nullable: true),
                    EndKm = table.Column<int>(type: "INTEGER", nullable: true),
                    NextServiceKm = table.Column<int>(type: "INTEGER", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Maintenance", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Maintenance_Trucks_TruckId",
                        column: x => x.TruckId,
                        principalTable: "Trucks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Um registro por caminhão evita mesclar motoristas homônimos sem confirmação.
            migrationBuilder.Sql("""
                ALTER TABLE Trucks ADD COLUMN DriverId INTEGER NULL REFERENCES Drivers(Id) ON DELETE RESTRICT;
                INSERT INTO Drivers (Id, Name) SELECT Id, trim(DriverName) FROM Trucks WHERE trim(DriverName) <> '';
                UPDATE Trucks SET DriverId = Id WHERE trim(DriverName) <> '';
                INSERT INTO Maintenance (TruckId, Kind, Description)
                SELECT Id, 'Anterior', 'Manutenção já em andamento na atualização' FROM Trucks WHERE Status = 5;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Trucks_DriverId",
                table: "Trucks",
                column: "DriverId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Maintenance_TruckId",
                table: "Maintenance",
                column: "TruckId",
                unique: true,
                filter: "FinishedAt IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Trucks_Drivers_DriverId",
                table: "Trucks");

            migrationBuilder.DropTable(
                name: "Drivers");

            migrationBuilder.DropTable(
                name: "Maintenance");

            migrationBuilder.DropIndex(
                name: "IX_Trucks_DriverId",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "DriverId",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "NextServiceKm",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "OdometerKm",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "DriverAtDeparture",
                table: "Trips");
        }
    }
}
