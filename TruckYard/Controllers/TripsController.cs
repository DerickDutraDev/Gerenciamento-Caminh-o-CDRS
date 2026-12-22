using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/trucks/{truckId:int}/trips")]
public class TripsController(AppDbContext db) : ControllerBase
{
    public record Plan(string Origin, string Destination);

    [HttpGet]
    public async Task<IActionResult> List(int truckId) =>
        Ok(await db.Trips.Where(t => t.TruckId == truckId).OrderByDescending(t => t.Id).ToListAsync());

    [HttpPost]
    public async Task<IActionResult> Create(int truckId, Plan plan)
    {
        if (string.IsNullOrWhiteSpace(plan.Origin) || string.IsNullOrWhiteSpace(plan.Destination))
            return BadRequest("Informe origem e destino.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return NotFound();
        if (!truck.IsInYard || truck.Status == TruckStatus.Maintenance)
            return Conflict("O caminhão precisa estar no pátio e disponível.");
        if (await db.Trips.AnyAsync(t => t.TruckId == truckId && t.CompletedAt == null))
            return Conflict("Conclua a viagem aberta antes de planejar outra.");

        var trip = new Trip { TruckId = truckId, Origin = plan.Origin.Trim(), Destination = plan.Destination.Trim() };
        db.Trips.Add(trip);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(trip);
    }
}
