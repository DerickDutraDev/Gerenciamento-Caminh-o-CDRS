using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class EnforcePlateIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Trucks_Plate",
                table: "Trucks");

            migrationBuilder.AddColumn<string>(
                name: "PlateKey",
                table: "Trucks",
                type: "TEXT",
                nullable: true,
                computedColumnSql: "upper(replace(replace(Plate, '-', ''), ' ', ''))",
                stored: false);

            migrationBuilder.CreateIndex(
                name: "IX_Trucks_PlateKey",
                table: "Trucks",
                column: "PlateKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Trucks_PlateKey",
                table: "Trucks");

            migrationBuilder.DropColumn(
                name: "PlateKey",
                table: "Trucks");

            migrationBuilder.CreateIndex(
                name: "IX_Trucks_Plate",
                table: "Trucks",
                column: "Plate",
                unique: true);
        }
    }
}
