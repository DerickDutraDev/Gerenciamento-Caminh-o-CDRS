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
    public record Plan(string Origin, string Destination, DateTimeOffset? ExpectedReturnAt = null);
    public record Forecast(DateTimeOffset ExpectedReturnAt, string? DelayReason = null);
    public record Cancellation(string Reason);

    [Authorize(Policy = "Operate")]
    [HttpPut("{tripId:int}/forecast")]
    public async Task<IActionResult> UpdateForecast(int truckId, int tripId, Forecast forecast)
    {
        var expected = forecast.ExpectedReturnAt.UtcDateTime;
        if (expected <= DateTime.UtcNow) return BadRequest("Informe uma previsão de retorno futura.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var trip = await OpenTrip(truckId, tripId);
        if (trip == null) return Conflict("A viagem já não está aberta para este caminhão.");
        if (trip.ExplainDelay(DateTime.UtcNow, forecast.DelayReason) is string error) return BadRequest(error);

        trip.ExpectedReturnAt = expected;
        trip.EstimatedFromHistory = false;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize(Policy = "Operate")]
    [HttpPost("{tripId:int}/cancel")]
    public async Task<IActionResult> Cancel(int truckId, int tripId, Cancellation request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var trip = await OpenTrip(truckId, tripId);
        if (trip == null || trip.DepartedAt != null)
            return Conflict("Somente viagens planejadas podem ser canceladas.");
        if (trip.Cancel(DateTime.UtcNow, request.Reason) is string error) return BadRequest(error);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return NoContent();
    }

    private async Task<Trip?> OpenTrip(int truckId, int tripId)
    {
        if (await db.Trucks.FindAsync(truckId) == null) return null;
        return await db.OpenTripsFor(truckId).SingleOrDefaultAsync(t => t.Id == tripId);
    }

    [HttpGet]
    public async Task<IActionResult> List(int truckId) =>
        Ok(await db.Trips.Where(t => t.TruckId == truckId).OrderByDescending(t => t.Id).ToListAsync());

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public async Task<IActionResult> Create(int truckId, Plan plan)
    {
        if (string.IsNullOrWhiteSpace(plan.Origin) || string.IsNullOrWhiteSpace(plan.Destination))
            return BadRequest("Informe origem e destino.");

        if (plan.ExpectedReturnAt <= DateTimeOffset.UtcNow)
            return BadRequest("Informe uma previsão de retorno futura.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return NotFound();
        var conflict = truck.TripPlanningConflict(await db.OpenTripsFor(truckId).AnyAsync());
        if (conflict != null) return Conflict(conflict);

        var trip = new Trip
        {
            TruckId = truckId, Origin = plan.Origin.Trim(), Destination = plan.Destination.Trim(),
            ExpectedReturnAt = plan.ExpectedReturnAt?.UtcDateTime
        };
        db.Trips.Add(trip);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(trip);
    }
}
