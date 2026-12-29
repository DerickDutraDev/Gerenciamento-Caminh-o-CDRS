using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class CargoService(AppDbContext db)
{
    public Task<Operation<Cargo>> AddCargo(CargoCreateDto dto) => db.ExecuteAsync<Cargo>(() => Register(dto));

    internal async Task<Operation<Cargo>> Register(CargoCreateDto dto)
    {
        if (dto.ExpectedTripId is null or < 0 || dto.OperationId == Guid.Empty)
            return Invalid("Informe a operação e a viagem esperada. Use zero para carga avulsa.");
        var description = dto.Description.Trim();
        var destination = string.IsNullOrWhiteSpace(dto.Destination) ? null : dto.Destination.Trim();
        if (destination?.Length > 120 || destination != null && dto.ExpectedTripId == 0)
            return Invalid("Informe um destino de até 120 caracteres para uma viagem aberta.");
        var lot = string.IsNullOrWhiteSpace(dto.Lot) ? null : dto.Lot.Trim().ToUpperInvariant();
        if (description.Length is < 1 or > 200 || lot?.Length > 60 || !LoadLimit.Valid(dto.WeightKg))
            return Invalid("Confira a descrição, o lote e o peso em kg com até duas casas decimais.");

        var previous = await db.Cargos.SingleOrDefaultAsync(c => c.OperationId == dto.OperationId);
        if (previous != null)
        {
            if (previous.TruckId != dto.TruckId || (previous.TripId ?? 0) != dto.ExpectedTripId ||
                previous.Description != description || previous.WeightKg != dto.WeightKg || previous.Lot != lot ||
                previous.Destination != destination)
                return Conflict("Esta operação já foi registrada com outros dados.");
            return previous;
        }

        var truck = await db.Trucks.FindAsync(dto.TruckId);
        if (truck == null) return Missing();
        var tripId = await db.OpenTripIdAsync(dto.TruckId);
        if (!Trip.MatchesExpected(dto.ExpectedTripId, tripId))
            return Conflict("A viagem mudou. Confira o destino antes de adicionar a carga.");
        if (!truck.IsInYard || truck.Status == TruckStatus.Maintenance)
            return Conflict("O caminhão deve estar no pátio e fora de manutenção.");
        if (truck.CapacityKg == null)
            return Conflict("Peça ao administrador que informe a capacidade do caminhão.");

        var items = await db.CurrentLoads(truck.Id, tripId).AsNoTracking().ToListAsync();
        if (lot != null && items.Any(c => c.Lot == lot))
            return Conflict("Este lote já está registrado.");
        if (lot == null && items.Any(c => c.WeightKg == dto.WeightKg &&
            string.Equals(c.Description.Trim(), description, StringComparison.OrdinalIgnoreCase)))
            return Conflict("Carga já registrada. Para outro volume igual, informe um lote distinto.");
        if (!LoadLimit.Fits(truck.CapacityKg, items.Select(c => c.WeightKg), dto.WeightKg))
            return Conflict("A carga ultrapassa a capacidade disponível do caminhão.");

        var cargo = new Cargo
        {
            Destination = destination, OperationId = dto.OperationId, Lot = lot, Description = description,
            WeightKg = dto.WeightKg, TripId = tripId, TruckId = truck.Id
        };
        db.Cargos.Add(cargo);
        return cargo;
    }

    public Task<Operation<Cargo>> RecordDelivery(int id, DeliveryRequest request) => db.ExecuteAsync<Cargo>(async () =>
    {
        var cargo = await db.Cargos.Include(c => c.Trip).Include(c => c.Truck)
            .SingleOrDefaultAsync(c => c.Id == id);
        if (cargo == null) return Missing("Carga não encontrada.");
        if (cargo.TruckId != request.TruckId || cargo.TripId != request.TripId ||
            cargo.Trip?.DepartedAt == null || cargo.Trip.CancelledAt.HasValue)
            return Conflict("Confira a carga e a viagem. A entrega exige uma saída registrada.");

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (cargo.Outcome != null)
        {
            if (cargo.Outcome == request.Outcome && cargo.DeliveredKg == request.DeliveredKg &&
                cargo.DeliveryReason == reason) return cargo;
            return Conflict("Esta carga já possui um resultado de entrega.");
        }
        if (cargo.RecordDelivery(request.Outcome, request.DeliveredKg, reason, DateTime.UtcNow) is string error)
            return Invalid(error);
        return cargo;
    });
}
