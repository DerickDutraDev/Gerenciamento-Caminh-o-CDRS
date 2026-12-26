using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class CargoService(AppDbContext db)
{
    public Task<Operation<Cargo>> AddCargo(CargoCreateDto dto) => db.ExecuteAsync<Cargo>(async () =>
    {
        if (string.IsNullOrWhiteSpace(dto.Description) || dto.WeightKg <= 0)
            return Invalid("Informe a descrição da carga e um peso positivo.");

        var truck = await db.Trucks.FindAsync(dto.TruckId);
        if (truck == null) return Missing();

        var tripId = await db.OpenTripIdAsync(dto.TruckId);
        if (!Trip.MatchesExpected(dto.ExpectedTripId, tripId))
            return Conflict("A viagem mudou. Confira o destino antes de adicionar a carga.");

        var cargo = new Cargo
        {
            Description = dto.Description.Trim(),
            WeightKg = dto.WeightKg,
            TripId = tripId,
            TruckId = dto.TruckId
        };

        db.Cargos.Add(cargo);
        return cargo;
    });
}
