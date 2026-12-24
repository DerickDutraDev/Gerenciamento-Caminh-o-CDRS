using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class TrackYardOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EstimatedFromHistory",
                table: "Trips",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpectedReturnAt",
                table: "Trips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Intervals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TruckId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Intervals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Intervals_Trucks_TruckId",
                        column: x => x.TruckId,
                        principalTable: "Trucks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Só há evidência de permanência entre uma entrada e a saída seguinte.
            migrationBuilder.Sql("""
                WITH history AS (
                    SELECT TruckId, Type, Timestamp,
                        lead(Type) OVER sequence AS nextType,
                        lead(Timestamp) OVER sequence AS nextTime
                    FROM Movements
                    WINDOW sequence AS (PARTITION BY TruckId ORDER BY Timestamp, Id)
                )
                INSERT INTO Intervals (TruckId, Kind, StartedAt, EndedAt)
                SELECT TruckId, 0, Timestamp, nextTime
                FROM history JOIN Trucks ON Trucks.Id = history.TruckId
                WHERE Type = 0 AND (nextType = 1 OR (nextType IS NULL AND IsInYard = 1));
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Intervals_EndedAt",
                table: "Intervals",
                column: "EndedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Intervals_TruckId_Kind",
                table: "Intervals",
                columns: new[] { "TruckId", "Kind" },
                unique: true,
                filter: "EndedAt IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Intervals");

            migrationBuilder.DropColumn(
                name: "EstimatedFromHistory",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "ExpectedReturnAt",
                table: "Trips");
        }
    }
}
