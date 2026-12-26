using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class CaptureDispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CapacityKg",
                table: "Movements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DriverId",
                table: "Movements",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DriverName",
                table: "Movements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LoadedKg",
                table: "Movements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Plate",
                table: "Movements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TripId",
                table: "Movements",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Movements_Timestamp",
                table: "Movements",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_Movements_TripId",
                table: "Movements",
                column: "TripId",
                unique: true,
                filter: "Type = 1 AND TripId IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Movements_Trips_TripId",
                table: "Movements",
                column: "TripId",
                principalTable: "Trips",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                WITH Matched AS (
                    SELECT m.Id AS MovementId, t.Id AS TripId, t.DriverAtDeparture
                    FROM Movements m
                    JOIN Trips t ON t.TruckId = m.TruckId AND t.DepartedAt = m.Timestamp
                    WHERE m.Type = 1 AND t.CancelledAt IS NULL
                    GROUP BY m.TruckId, m.Timestamp HAVING COUNT(*) = 1
                )
                UPDATE Movements SET TripId = Matched.TripId, DriverName = Matched.DriverAtDeparture
                FROM Matched WHERE Movements.Id = Matched.MovementId;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Movements_Trips_TripId",
                table: "Movements");

            migrationBuilder.DropIndex(
                name: "IX_Movements_Timestamp",
                table: "Movements");

            migrationBuilder.DropIndex(
                name: "IX_Movements_TripId",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "CapacityKg",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "DriverId",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "DriverName",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "LoadedKg",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "Plate",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "TripId",
                table: "Movements");
        }
    }
}
