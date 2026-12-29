using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class ImportInvoiceLoads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Carrier",
                table: "Nfes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossKg",
                table: "Nfes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImportHash",
                table: "Nfes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "NetKg",
                table: "Nfes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Volumes",
                table: "Nfes",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Carrier",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "GrossKg",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "ImportHash",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "NetKg",
                table: "Nfes");

            migrationBuilder.DropColumn(
                name: "Volumes",
                table: "Nfes");
        }
    }
}
