using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class CargoService(AppDbContext db)
{
    public Task<Operation<Cargo>> AddCargo(CargoCreateDto dto) => db.ExecuteAsync<Cargo>(async () =>
    {
        var truck = await db.Trucks.FindAsync(dto.TruckId);
        if (truck == null) return Missing();

        var tripId = await db.OpenTripIdAsync(dto.TruckId);
        if (dto.ExpectedTripId.HasValue && dto.ExpectedTripId != (tripId ?? 0))
            return Conflict("A viagem mudou. Confira o destino antes de adicionar a carga.");

        var cargo = new Cargo
        {
            Description = dto.Description,
            WeightKg = dto.WeightKg,
            TripId = tripId,
            TruckId = dto.TruckId
        };

        db.Cargos.Add(cargo);
        return cargo;
    });
}
