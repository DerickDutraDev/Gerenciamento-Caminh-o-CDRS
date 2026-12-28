using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class FreightSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TripExpenses_Receipt",
                table: "TripExpenses");

            migrationBuilder.AddColumn<string>(
                name: "ReversalReason",
                table: "TripExpenses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReversedAt",
                table: "TripExpenses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Freights",
                columns: table => new
                {
                    TripId = table.Column<int>(type: "INTEGER", nullable: false),
                    Customer = table.Column<string>(type: "TEXT", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Freights", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_Freights_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FreightPayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TripId = table.Column<int>(type: "INTEGER", nullable: false),
                    OperationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Reference = table.Column<string>(type: "TEXT", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FreightPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FreightPayments_Freights_TripId",
                        column: x => x.TripId,
                        principalTable: "Freights",
                        principalColumn: "TripId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TripExpenses_Receipt",
                table: "TripExpenses",
                column: "Receipt",
                unique: true,
                filter: "ReversedAt IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FreightPayments_OperationId",
                table: "FreightPayments",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FreightPayments_Reference",
                table: "FreightPayments",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FreightPayments_TripId",
                table: "FreightPayments",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_Freights_DueDate",
                table: "Freights",
                column: "DueDate");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FreightPayments");

            migrationBuilder.DropTable(
                name: "Freights");

            migrationBuilder.DropIndex(
                name: "IX_TripExpenses_Receipt",
                table: "TripExpenses");

            migrationBuilder.DropColumn(
                name: "ReversalReason",
                table: "TripExpenses");

            migrationBuilder.DropColumn(
                name: "ReversedAt",
                table: "TripExpenses");

            migrationBuilder.CreateIndex(
                name: "IX_TripExpenses_Receipt",
                table: "TripExpenses",
                column: "Receipt",
                unique: true);
        }
    }
}
