using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

internal sealed record TruckState(Truck Vehicle, Trip? OpenTrip)
{
    public static async Task<Operation<TruckState>> Load(AppDbContext db, int id, ITruckExpectation expected)
    {
        var truck = await db.TruckForOperationAsync(id);
        if (truck == null) return Missing();
        if (OperationRequest.CheckVersion(expected.ExpectedVersion, truck.Version) is Failure failure) return failure;
        if (expected.ExpectedTripId is null or < 0 || expected.ExpectedDriverId is null or < 0 ||
            string.IsNullOrWhiteSpace(expected.ExpectedStatus)) return OperationRequest.InvalidContext();
        if (truck.StateConflict(expected.ExpectedDriverId, expected.ExpectedStatus) is string stale)
            return Conflict(stale);

        var trip = await db.OpenTripsFor(id).SingleOrDefaultAsync();
        if (!Trip.MatchesExpected(expected.ExpectedTripId, trip?.Id))
            return Conflict("A viagem mudou. Confira o destino antes de confirmar.");

        return new TruckState(truck, trip);
    }
}
