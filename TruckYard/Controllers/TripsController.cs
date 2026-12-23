using Microsoft.AspNetCore.Authorization;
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

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public async Task<IActionResult> Create(int truckId, Plan plan)
    {
        if (string.IsNullOrWhiteSpace(plan.Origin) || string.IsNullOrWhiteSpace(plan.Destination))
            return BadRequest("Informe origem e destino.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return NotFound();
        var conflict = truck.TripPlanningConflict(await db.OpenTripsFor(truckId).AnyAsync());
        if (conflict != null) return Conflict(conflict);

        var trip = new Trip { TruckId = truckId, Origin = plan.Origin.Trim(), Destination = plan.Destination.Trim() };
        db.Trips.Add(trip);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(trip);
    }
}
