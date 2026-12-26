using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class TripService(AppDbContext db)
{
    public Task<Operation<Trip>> UpdateForecast(int truckId, int tripId, Forecast forecast) => db.ExecuteAsync<Trip>(async () =>
    {
        var expected = forecast.ExpectedReturnAt.UtcDateTime;
        if (expected <= DateTime.UtcNow) return Invalid("Informe uma previsão de retorno futura.");

        var trip = await OpenTrip(truckId, tripId);
        if (trip == null) return Conflict("A viagem já não está aberta para este caminhão.");
        if (forecast.ExpectedVersion.HasValue && trip.Version != forecast.ExpectedVersion) return OperationRequest.Changed();
        if (trip.ExplainDelay(DateTime.UtcNow, forecast.DelayReason) is string error)
            return Invalid(error, "delay_reason");

        trip.ExpectedReturnAt = expected;
        trip.EstimatedFromHistory = false;
        return trip;
    });

    public Task<Operation<Trip>> Cancel(int truckId, int tripId, Cancellation request) => db.ExecuteAsync<Trip>(async () =>
    {
        var trip = await OpenTrip(truckId, tripId);
        if (trip == null || trip.DepartedAt != null)
            return Conflict("Somente viagens planejadas podem ser canceladas.");
        if (request.ExpectedVersion.HasValue && trip.Version != request.ExpectedVersion) return OperationRequest.Changed();
        if (trip.Cancel(DateTime.UtcNow, request.Reason) is string error) return Invalid(error);
        return trip;
    });

    private async Task<Trip?> OpenTrip(int truckId, int tripId)
    {
        if (await db.Trucks.FindAsync(truckId) == null) return null;
        return await db.OpenTripsFor(truckId).SingleOrDefaultAsync(t => t.Id == tripId);
    }

    public Task<Operation<Trip>> Create(int truckId, Plan plan) => db.ExecuteAsync<Trip>(async () =>
    {
        string? hash = null;
        if (plan.OperationId is Guid id)
        {
            if (id == Guid.Empty) return Invalid("Identificador de operação inválido.");
            hash = OperationRequest.Hash(new { truckId, plan });
            var previous = await db.Trips.SingleOrDefaultAsync(t => t.OperationId == id);
            if (previous != null)
            {
                if (previous.RequestHash != hash) return OperationRequest.Reused();
                return previous;
            }
        }

        if (string.IsNullOrWhiteSpace(plan.Origin) || string.IsNullOrWhiteSpace(plan.Destination))
            return Invalid("Informe origem e destino.");

        if (plan.ExpectedReturnAt <= DateTimeOffset.UtcNow)
            return Invalid("Informe uma previsão de retorno futura.");

        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return Missing();
        if (plan.ExpectedVersion.HasValue && truck.Version != plan.ExpectedVersion) return OperationRequest.Changed();
        var conflict = truck.TripPlanningConflict(await db.OpenTripsFor(truckId).AnyAsync());
        if (conflict != null) return Conflict(conflict);

        var trip = new Trip
        {
            OperationId = plan.OperationId, RequestHash = hash,
            TruckId = truckId, Origin = plan.Origin.Trim(), Destination = plan.Destination.Trim(),
            ExpectedReturnAt = plan.ExpectedReturnAt?.UtcDateTime
        };
        db.Trips.Add(trip);
        return trip;
    });
}
