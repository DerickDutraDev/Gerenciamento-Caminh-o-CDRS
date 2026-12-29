using TruckYard.Dtos;
using TruckYard.Models;

namespace TruckYard.Tests;

internal static class MovementRequest
{
    public static RegisterMovementDto For(Truck truck, int tripId) => new()
    {
        TruckId = truck.Id, OperationId = Guid.NewGuid(), ExpectedVersion = truck.Version,
        ExpectedTripId = tripId, ExpectedDriverId = truck.DriverId ?? 0, ExpectedStatus = truck.Status.ToString()
    };
}
