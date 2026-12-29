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

        var (_, trip) = await OpenTrip(truckId, tripId);
        if (trip == null) return Conflict("A viagem já não está aberta para este caminhão.");
        if (OperationRequest.CheckVersion(forecast.ExpectedVersion, trip.Version) is Failure failure) return failure;
        if (trip.ExplainDelay(DateTime.UtcNow, forecast.DelayReason) is string error)
            return Invalid(error, "delay_reason");

        trip.ExpectedReturnAt = expected;
        trip.EstimatedFromHistory = false;
        return trip;
    });

    public Task<Operation<Trip>> Cancel(int truckId, int tripId, Cancellation request) => db.ExecuteAsync<Trip>(async () =>
    {
        var (truck, trip) = await OpenTrip(truckId, tripId);
        if (truck == null || trip == null || trip.DepartedAt != null)
            return Conflict("Somente viagens planejadas podem ser canceladas.");
        if (OperationRequest.CheckVersion(request.ExpectedVersion, trip.Version) is Failure failure) return failure;
        if (trip.Cancel(DateTime.UtcNow, request.Reason) is string error) return Invalid(error);
        truck.LastUpdate = trip.CancelledAt;
        return trip;
    });

    private async Task<(Truck? Truck, Trip? Trip)> OpenTrip(int truckId, int tripId)
    {
        var truck = await db.Trucks.FindAsync(truckId);
        var trip = await db.OpenTripsFor(truckId).SingleOrDefaultAsync(t => t.Id == tripId);
        return (truck, trip);
    }

    public Task<Operation<Trip>> Create(int truckId, Plan plan) => db.ExecuteAsync<Trip>(() => PlanTrip(truckId, plan));

    internal async Task<Operation<Trip>> PlanTrip(int truckId, Plan plan)
    {
        if (plan.OperationId is not Guid id || id == Guid.Empty) return OperationRequest.InvalidContext();
        var hash = OperationRequest.Hash(new { truckId, plan });
        var previous = await db.Trips.SingleOrDefaultAsync(item => item.OperationId == id);
        if (previous != null)
        {
            if (previous.RequestHash != hash) return OperationRequest.Reused();
            return previous;
        }

        if (plan.Origin.Trim().Length is < 1 or > 120 || plan.Destination.Trim().Length is < 1 or > 120)
            return Invalid("Informe origem e destino em até 120 caracteres cada.");

        if (plan.ExpectedReturnAt <= DateTimeOffset.UtcNow)
            return Invalid("Informe uma previsão de retorno futura.");

        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return Missing();
        if (OperationRequest.CheckVersion(plan.ExpectedVersion, truck.Version) is Failure failure) return failure;
        var conflict = truck.TripPlanningConflict(await db.OpenTripsFor(truckId).AnyAsync());
        if (conflict != null) return Conflict(conflict);

        var trip = new Trip
        {
            OperationId = plan.OperationId, RequestHash = hash,
            TruckId = truckId, Origin = plan.Origin.Trim(), Destination = plan.Destination.Trim(),
            ExpectedReturnAt = plan.ExpectedReturnAt?.UtcDateTime
        };
        truck.LastUpdate = DateTime.UtcNow;
        db.Trips.Add(trip);
        return trip;
    }
}
