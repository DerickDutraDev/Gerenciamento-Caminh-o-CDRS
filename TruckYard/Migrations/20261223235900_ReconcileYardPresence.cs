using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TruckYard.Data;

namespace TruckYard.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261223235900_ReconcileYardPresence")]
public class ReconcileYardPresence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // O editor antigo gravava a situação e o horário, mas mantinha o veículo no pátio.
        migrationBuilder.Sql("""
            UPDATE Trips
            SET DepartedAt = (SELECT LastUpdate FROM Trucks WHERE Id = Trips.TruckId)
            WHERE CompletedAt IS NULL AND DepartedAt IS NULL
              AND TruckId IN (SELECT Id FROM Trucks WHERE Status = 4 AND LastUpdate IS NOT NULL);

            UPDATE Trucks SET IsInYard = 0 WHERE Status = 4 AND IsInYard = 1;
            UPDATE Trucks SET IsInYard = 1 WHERE Status IN (1, 2, 3) AND IsInYard = 0;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Os valores anteriores de presença não podem ser reconstruídos com segurança.
    }
}
