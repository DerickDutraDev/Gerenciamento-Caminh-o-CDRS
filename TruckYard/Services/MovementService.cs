using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class MovementService(AppDbContext db)
{
    public Task<Operation<Movement>> Register(RegisterMovementDto dto, MovementType type) => db.ExecuteAsync<Movement>(async () =>
    {
        if (dto.OperationId is not Guid id || id == Guid.Empty) return OperationRequest.InvalidContext();
        var hash = OperationRequest.Hash(new { type, dto });
        var previous = await db.Movements.SingleOrDefaultAsync(item => item.OperationId == id);
        if (previous != null)
        {
            if (previous.RequestHash != hash) return OperationRequest.Reused();
            return previous;
        }

        if (dto.Notes?.Length > 500) return Invalid("Informe observações em até 500 caracteres.");
        var state = await TruckState.Load(db, dto.TruckId, dto);
        if (state.Failure != null) return state.Failure;
        var (truck, trip) = state.Value!;
        var now = DateTime.UtcNow;
        if (CheckMovement(truck, trip, type, now, dto.DelayReason) is Failure failure) return failure;

        var movement = truck.RegisterMovement(type, now, dto.Notes, trip);
        if (movement == null)
            return Conflict(type == MovementType.Entry
                ? "O caminhão já está no pátio."
                : "O caminhão já está fora do pátio.");

        movement.OperationId = dto.OperationId;
        movement.RequestHash = hash;
        if (await RecordMovementAsync(movement, trip) is Failure loadError) return loadError;
        return movement;
    });

    internal async Task<Failure?> ChangeStatus(Truck truck, Trip? trip, TruckStatus status, bool inside, string? delayReason)
    {
        if (truck.IsInYard && !inside) status = TruckStatus.InTransit;
        var now = DateTime.UtcNow;
        var departing = status == TruckStatus.InTransit && truck.Status != TruckStatus.InTransit;
        var entering = inside && !truck.IsInYard;
        if (departing || entering)
        {
            var type = inside ? MovementType.Entry : MovementType.Exit;
            if (CheckMovement(truck, trip, type, now, delayReason) is Failure failure) return failure;
        }

        var movement = truck.ChangeStatus(status, inside, now, trip);
        return movement == null ? null : await RecordMovementAsync(movement, trip);
    }

    private static Failure? CheckMovement(Truck truck, Trip? trip, MovementType type, DateTime now, string? reason)
    {
        if (truck.Status == TruckStatus.Maintenance)
            return Conflict("Conclua a manutenção antes de movimentar o caminhão.");
        if (type == MovementType.Exit && truck.DepartureConflict(Driver.Today) is string blocked)
            return Conflict(blocked);
        if (type == MovementType.Entry && trip?.ExplainDelay(now, reason) is string error)
            return Invalid(error, "delay_reason");
        return null;
    }

    private async Task<Failure?> RecordMovementAsync(Movement movement, Trip? trip)
    {
        db.Movements.Add(movement);
        if (movement.Type == MovementType.Entry)
        {
            foreach (var cargo in await db.CurrentLoads(movement.TruckId, trip?.Id).ToListAsync())
                cargo.ReleasedAt = movement.Timestamp;
            return null;
        }
        var weights = await db.LoadWeights(movement.TruckId, trip?.Id);
        if (!LoadLimit.Fits(movement.CapacityKg, weights))
            return Conflict("Confira a capacidade do caminhão e o peso carregado antes da saída.");
        movement.LoadedKg = weights.Sum();
        if (trip == null || trip.ExpectedReturnAt.HasValue) return null;

        await EstimateReturn(trip);
        return null;
    }

    private async Task EstimateReturn(Trip trip)
    {
        var previous = await db.Trips
            .Where(t => t.Origin == trip.Origin && t.Destination == trip.Destination &&
                t.CompletedAt > t.DepartedAt && db.Movements.Any(m => m.TruckId == t.TruckId &&
                    m.Type == MovementType.Exit && m.Timestamp == t.DepartedAt))
            .OrderByDescending(t => t.CompletedAt).Take(10)
            .Select(t => new { t.DepartedAt, t.CompletedAt })
            .ToListAsync();
        trip.EstimateReturn(previous.Select(t => t.CompletedAt!.Value - t.DepartedAt!.Value));
    }
}
