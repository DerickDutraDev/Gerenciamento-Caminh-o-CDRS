using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class TrackDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccessKey",
                table: "Nfes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CargoId",
                table: "Nfes",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recipient",
                table: "Nfes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DeliveredKg",
                table: "Cargos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryReason",
                table: "Cargos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Destination",
                table: "Cargos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Outcome",
                table: "Cargos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReleasedAt",
                table: "Cargos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecordedAt",
                table: "Cargos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Nfes_AccessKey",
                table: "Nfes",
                column: "AccessKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Nfes_CargoId",
                table: "Nfes",
                column: "CargoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Nfes_Cargos_CargoId",
                table: "Nfes",
                column: "CargoId",
                principalTable: "Cargos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Nfes_Cargos_CargoId",
                table: "Nfes");

            migrationBuilder.DropIndex(
                name: "IX_Nfes_AccessKey",
                table: "Nfes");

            migrationBuilder.DropIndex(
                name: "IX_Nfes_CargoId",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "AccessKey",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "CargoId",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "Recipient",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "DeliveredKg",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "DeliveryReason",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "Destination",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "Outcome",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "ReleasedAt",
                table: "Cargos");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                table: "Cargos");
        }
    }
}
