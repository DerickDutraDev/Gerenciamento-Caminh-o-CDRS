using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class TruckService(AppDbContext db)
{
    public Task<Operation<Truck>> Create(TruckCreateDto dto) => db.ExecuteAsync<Truck>(async () =>
    {
        if (!Truck.TryParseStatus(dto.Status, out var status))
            return InvalidStatus();

        if (status == TruckStatus.Maintenance) return Conflict("Cadastre o caminhão e abra uma manutenção.");
        if (dto.CapacityKg is decimal capacity && !LoadLimit.Valid(capacity)) return InvalidCapacity();
        var plate = LicensePlate.Parse(dto.Plate);
        if (plate == null) return InvalidPlate();
        if (await PlateInUse(plate)) return Conflict("Placa já cadastrada.");

        var truck = new Truck
        {
            Plate = plate.Display,
            Model = dto.Model,
            CapacityKg = dto.CapacityKg,
            Status = status,
            IsInYard = Truck.PresenceFor(status, dto.IsInYard),
            LastUpdate = DateTime.UtcNow
        };

        if (await AssignDriver(truck, dto.DriverId, dto.DriverName) is string error) return Conflict(error);
        if (status == TruckStatus.InTransit && truck.DepartureConflict(Driver.Today) is string blocked)
            return Conflict(blocked);
        truck.StartTracking(truck.LastUpdate.Value);
        db.Trucks.Add(truck);
        return truck;
    });

    public Task<Operation<Truck>> Update(int id, TruckUpdateDto dto) => db.ExecuteAsync<Truck>(async () =>
    {
        var truck = await db.TruckForOperationAsync(id);
        if (truck == null) return Missing();
        if (dto.ExpectedVersion.HasValue && truck.Version != dto.ExpectedVersion) return OperationRequest.Changed();
        if (truck.StateConflict(dto.ExpectedDriverId, dto.ExpectedStatus) is string stale)
            return Conflict(stale);

        var status = truck.Status;
        if (dto.Status != null && !Truck.TryParseStatus(dto.Status, out status))
            return InvalidStatus();
        if (dto.Status == null && dto.IsInYard.HasValue && dto.IsInYard != truck.IsInYard)
            status = dto.IsInYard.Value ? TruckStatus.InYard : TruckStatus.InTransit;

        var trip = await db.OpenTripsFor(id).SingleOrDefaultAsync();
        if (!Trip.MatchesExpected(dto.ExpectedTripId, trip?.Id)) return TripChanged();

        if (dto.CapacityKg is decimal capacity && capacity != truck.CapacityKg)
        {
            if (!LoadLimit.Valid(capacity)) return InvalidCapacity();
            if (truck.Status == TruckStatus.InTransit) return Conflict("Aguarde o retorno para alterar a capacidade.");
            if (!LoadLimit.Fits(capacity, await LoadWeights(id, trip?.Id)))
                return Conflict("A capacidade é menor que a carga cadastrada.");
        }

        var nextPlate = truck.Plate;
        if (dto.Plate != null && dto.Plate != truck.Plate)
        {
            var plate = LicensePlate.Parse(dto.Plate);
            if (plate == null) return InvalidPlate();
            if (plate.Key != LicensePlate.Parse(truck.Plate)?.Key)
            {
                if (trip != null || truck.Status == TruckStatus.InTransit)
                    return Conflict("Conclua ou cancele a viagem antes de trocar a placa.");
                if (await PlateInUse(plate)) return Conflict("Placa já cadastrada.");
            }
            nextPlate = plate.Display;
        }

        var inside = Truck.PresenceFor(status, dto.IsInYard ?? truck.IsInYard);
        if (truck.StatusConflict(status, inside) is string conflict) return Conflict(conflict);
        if (await AssignDriver(truck, dto.DriverId, dto.DriverName) is string assignmentError)
            return Conflict(assignmentError);
        if (truck.IsInYard && !inside) status = TruckStatus.InTransit;
        var now = DateTime.UtcNow;
        truck.CapacityKg = dto.CapacityKg ?? truck.CapacityKg;
        var departing = status == TruckStatus.InTransit && truck.Status != TruckStatus.InTransit;
        var entering = inside && !truck.IsInYard;
        if (departing || entering)
        {
            var type = inside ? MovementType.Entry : MovementType.Exit;
            if (CheckMovement(truck, trip, type, now, dto.DelayReason) is Failure failure) return failure;
        }

        var movement = truck.ChangeStatus(status, dto.IsInYard, now, trip);
        if (movement != null && await RecordMovementAsync(movement, trip) is Failure loadError) return loadError;
        truck.Plate = nextPlate;
        truck.Model = dto.Model ?? truck.Model;
        return truck;
    });

    public Task<Operation<Movement>> Register(RegisterMovementDto dto, MovementType type) => db.ExecuteAsync<Movement>(async () =>
    {
        string? hash = null;
        if (dto.OperationId is Guid id)
        {
            if (id == Guid.Empty) return Invalid("Identificador de operação inválido.");
            hash = OperationRequest.Hash(new { type, dto });
            var previous = await db.Movements.SingleOrDefaultAsync(m => m.OperationId == id);
            if (previous != null)
            {
                if (previous.RequestHash != hash) return OperationRequest.Reused();
                return previous;
            }
        }

        var truck = await db.TruckForOperationAsync(dto.TruckId);
        if (truck == null) return Missing();

        if (dto.ExpectedVersion.HasValue && truck.Version != dto.ExpectedVersion) return OperationRequest.Changed();
        if (truck.StateConflict(dto.ExpectedDriverId, dto.ExpectedStatus) is string stale)
            return Conflict(stale);

        var trip = await db.OpenTripsFor(dto.TruckId).SingleOrDefaultAsync();
        if (!Trip.MatchesExpected(dto.ExpectedTripId, trip?.Id)) return TripChanged();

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

    public Task<Operation<Truck>> Delete(int id) => db.ExecuteAsync<Truck>(async () =>
    {
        var truck = await db.Trucks.FindAsync(id);
        if (truck == null) return Missing();

        if (await db.Movements.AnyAsync(m => m.TruckId == id))
            return Conflict("O caminhão possui histórico de movimentações.");

        if (await db.Trips.AnyAsync(trip => trip.TruckId == id))
            return Conflict("O caminhão possui histórico de viagens.");

        if (await db.Cargos.AnyAsync(c => c.TruckId == id) || await db.Nfes.AnyAsync(n => n.TruckId == id))
            return Conflict("O caminhão possui cargas ou notas fiscais vinculadas.");

        if (truck.Status == TruckStatus.InTransit || await db.Maintenance.AnyAsync(m => m.TruckId == id))
            return Conflict("Não é possível remover um caminhão em trânsito ou com histórico de manutenção.");
        db.Trucks.Remove(truck);
        return truck;
    });

    private Task<bool> PlateInUse(LicensePlate plate) =>
        db.Trucks.AnyAsync(t => EF.Property<string>(t, "PlateKey") == plate.Key);

    private static Failure InvalidPlate() =>
        Invalid("Informe uma placa com até 20 caracteres, usando letras, números ou hífen.");

    private static Failure TripChanged() =>
        Conflict("A viagem mudou. Confira o destino antes de confirmar.");

    private async Task<string?> AssignDriver(Truck truck, int? id, string? legacyName)
    {
        if (id == null && (legacyName == null || legacyName.Trim() == truck.DriverName)) return null;
        if (id == truck.DriverId && id.HasValue) return null;
        if (truck.Id != 0 && truck.Status == TruckStatus.InTransit)
            return "Aguarde o retorno antes de trocar o motorista.";

        Driver? driver = null;
        if (id is not null and not 0)
        {
            driver = await db.Drivers.FindAsync(id);
            if (driver == null) return "Motorista não encontrado.";
            if (await db.Trucks.AnyAsync(t => t.Id != truck.Id && t.DriverId == id))
                return "O motorista já está vinculado a outro caminhão.";
        }
        else if (id == null && !string.IsNullOrWhiteSpace(legacyName))
        {
            if (truck.DriverId != null) return "Altere o motorista pelo cadastro de motoristas.";
            driver = new Driver { Name = legacyName.Trim() };
            db.Drivers.Add(driver);
            await db.SaveChangesAsync();
        }

        truck.Driver = driver;
        truck.DriverId = driver?.Id;
        truck.DriverName = driver?.Name ?? "";
        return null;
    }

    private static Failure InvalidStatus() =>
        Invalid($"Status inválido. Valores permitidos: {string.Join(", ", Enum.GetNames<TruckStatus>())}");

    private static Failure InvalidCapacity() =>
        Invalid("Informe uma capacidade de 0,01 a 1.000.000 kg com até duas casas decimais.");

    private Task<List<decimal>> LoadWeights(int truckId, int? tripId) =>
        db.CurrentLoads(truckId, tripId).Select(c => c.WeightKg).ToListAsync();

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
        var weights = await LoadWeights(movement.TruckId, trip?.Id);
        if (!LoadLimit.Fits(movement.CapacityKg, weights))
            return Conflict("Confira a capacidade do caminhão e o peso carregado antes da saída.");
        movement.LoadedKg = weights.Sum();
        if (trip == null || trip.ExpectedReturnAt.HasValue) return null;

        var previous = await db.Trips
            .Where(t => t.Origin == trip.Origin && t.Destination == trip.Destination &&
                t.CompletedAt > t.DepartedAt && db.Movements.Any(m => m.TruckId == t.TruckId &&
                    m.Type == MovementType.Exit && m.Timestamp == t.DepartedAt))
            .OrderByDescending(t => t.CompletedAt).Take(10)
            .Select(t => new { t.DepartedAt, t.CompletedAt })
            .ToListAsync();
        trip.EstimateReturn(previous.Select(t => t.CompletedAt!.Value - t.DepartedAt!.Value));
        return null;
    }
}
