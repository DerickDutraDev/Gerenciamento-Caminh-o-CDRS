using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TruckYard.Migrations
{
    /// <inheritdoc />
    public partial class VersionDriverRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "Version",
                table: "Drivers",
                type: "TEXT",
                nullable: false,
                defaultValue: Guid.Empty);

            foreach (var table in new[] { "Drivers", "Trucks", "Trips" })
            {
                migrationBuilder.Sql($"""
                    UPDATE "{table}" SET Version = hex(randomblob(4)) || '-' || hex(randomblob(2))
                        || '-' || hex(randomblob(2)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(6))
                    WHERE Version = '00000000-0000-0000-0000-000000000000';
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Version",
                table: "Drivers");
        }
    }
}
