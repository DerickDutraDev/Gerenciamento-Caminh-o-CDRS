using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class ProtectLoads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CapacityKg",
                table: "Trucks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContentHash",
                table: "Nfes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OperationId",
                table: "Nfes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lot",
                table: "Cargos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OperationId",
                table: "Cargos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Nfes_ContentHash",
                table: "Nfes",
                column: "ContentHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Nfes_OperationId",
                table: "Nfes",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Cargos_OperationId",
                table: "Cargos",
                column: "OperationId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Nfes_ContentHash",
                table: "Nfes");

            migrationBuilder.DropIndex(
                name: "IX_Nfes_OperationId",
                table: "Nfes");

            migrationBuilder.DropIndex(
                name: "IX_Cargos_OperationId",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "CapacityKg",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "ContentHash",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "OperationId",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "Lot",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "OperationId",
                table: "Cargos");
        }
    }
}
