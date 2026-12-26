using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class IndexFleetPages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Trucks_IsInYard_LastUpdate_Id",
                table: "Trucks",
                columns: new[] { "IsInYard", "LastUpdate", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Trucks_LastUpdate_Id",
                table: "Trucks",
                columns: new[] { "LastUpdate", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Trucks_Status_LastUpdate_Id",
                table: "Trucks",
                columns: new[] { "Status", "LastUpdate", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Trucks_IsInYard_LastUpdate_Id",
                table: "Trucks");

            migrationBuilder.DropIndex(
                name: "IX_Trucks_LastUpdate_Id",
                table: "Trucks");

            migrationBuilder.DropIndex(
                name: "IX_Trucks_Status_LastUpdate_Id",
                table: "Trucks");
        }
    }
}
