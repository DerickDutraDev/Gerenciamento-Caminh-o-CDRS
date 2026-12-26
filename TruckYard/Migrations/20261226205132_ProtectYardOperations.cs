using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class ProtectYardOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "Version",
                table: "Trucks",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "OperationId",
                table: "Trips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestHash",
                table: "Trips",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "Version",
                table: "Trips",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "OperationId",
                table: "Movements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestHash",
                table: "Movements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Trips_OperationId",
                table: "Trips",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Movements_OperationId",
                table: "Movements",
                column: "OperationId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Trips_OperationId",
                table: "Trips");

            migrationBuilder.DropIndex(
                name: "IX_Movements_OperationId",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "OperationId",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "RequestHash",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "OperationId",
                table: "Movements");

            migrationBuilder.DropColumn(
                name: "RequestHash",
                table: "Movements");
        }
    }
}
