using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class TruckService(AppDbContext db, MovementService movements)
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
        var state = await TruckState.Load(db, id, dto);
        if (state.Failure != null) return state.Failure;
        var (truck, trip) = state.Value!;

        var status = truck.Status;
        if (dto.Status != null && !Truck.TryParseStatus(dto.Status, out status))
            return InvalidStatus();
        if (dto.Status == null && dto.IsInYard.HasValue && dto.IsInYard != truck.IsInYard)
            status = dto.IsInYard.Value ? TruckStatus.InYard : TruckStatus.InTransit;

        if (await ValidateCapacity(truck, trip, dto.CapacityKg) is Failure capacityError) return capacityError;
        var plate = await UpdatedPlate(truck, trip, dto.Plate);
        if (plate.Failure != null) return plate.Failure;

        var inside = Truck.PresenceFor(status, dto.IsInYard ?? truck.IsInYard);
        if (truck.StatusConflict(status, inside) is string conflict) return Conflict(conflict);
        if (await AssignDriver(truck, dto.DriverId, dto.DriverName) is string assignmentError)
            return Conflict(assignmentError);

        truck.CapacityKg = dto.CapacityKg ?? truck.CapacityKg;
        var failure = await movements.ChangeStatus(truck, trip, status, inside, dto.DelayReason);
        if (failure != null) return failure;
        truck.Plate = plate.Value!;
        truck.Model = dto.Model ?? truck.Model;
        return truck;
    });

    public Task<Operation<Truck>> Delete(int id) => db.ExecuteAsync<Truck>(async () =>
    {
        var state = await db.Trucks.Where(t => t.Id == id).Select(t => new
        {
            Truck = t,
            Movements = t.Movements.Any(),
            Trips = db.Trips.Any(v => v.TruckId == t.Id),
            DocumentsOrLoads = t.Cargos.Any() || t.NFes.Any(),
            Maintenance = db.Maintenance.Any(m => m.TruckId == t.Id)
        }).SingleOrDefaultAsync();

        if (state == null) return Missing();
        if (state.Movements) return Conflict("O caminhão possui histórico de movimentações.");
        if (state.Trips) return Conflict("O caminhão possui histórico de viagens.");
        if (state.DocumentsOrLoads) return Conflict("O caminhão possui cargas ou notas fiscais vinculadas.");
        var truck = state.Truck;
        if (truck.Status == TruckStatus.InTransit || state.Maintenance)
            return Conflict("Não é possível remover um caminhão em trânsito ou com histórico de manutenção.");

        db.Trucks.Remove(truck);
        return truck;
    });

    private async Task<Failure?> ValidateCapacity(Truck truck, Trip? trip, decimal? requested)
    {
        if (requested is not decimal capacity || capacity == truck.CapacityKg) return null;
        if (!LoadLimit.Valid(capacity)) return InvalidCapacity();
        if (truck.Status == TruckStatus.InTransit) return Conflict("Aguarde o retorno para alterar a capacidade.");
        return LoadLimit.Fits(capacity, await db.LoadWeights(truck.Id, trip?.Id))
            ? null : Conflict("A capacidade é menor que a carga cadastrada.");
    }

    private async Task<Operation<string>> UpdatedPlate(Truck truck, Trip? trip, string? requested)
    {
        if (requested == null || requested == truck.Plate) return truck.Plate;
        var plate = LicensePlate.Parse(requested);
        if (plate == null) return InvalidPlate();
        if (plate.Key == LicensePlate.Parse(truck.Plate)?.Key) return plate.Display;
        if (trip != null || truck.Status == TruckStatus.InTransit)
            return Conflict("Conclua ou cancele a viagem antes de trocar a placa.");
        if (await PlateInUse(plate)) return Conflict("Placa já cadastrada.");
        return plate.Display;
    }

    private Task<bool> PlateInUse(LicensePlate plate) =>
        db.Trucks.AnyAsync(t => EF.Property<string>(t, "PlateKey") == plate.Key);

    private static Failure InvalidPlate() =>
        Invalid("Informe uma placa com até 20 caracteres, usando letras, números ou hífen.");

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
}
