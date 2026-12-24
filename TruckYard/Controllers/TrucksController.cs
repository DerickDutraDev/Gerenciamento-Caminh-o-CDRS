using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TrucksController(AppDbContext db) : ControllerBase
{
    private IQueryable<Truck> TrucksWithHistory() => db.Trucks
        .AsNoTracking()
        .AsSplitQuery()
        .Include(t => t.Cargos)
        .Include(t => t.Movements);

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var trucks = await TrucksWithHistory().ToListAsync();
        return Ok(trucks.Select(TruckDto.From));
    }

    [HttpGet("overview")]
    public async Task<IActionResult> Overview()
    {
        var today = Driver.Today;
        var fleet = await db.Trucks.AsNoTracking()
            .OrderByDescending(t => t.LastUpdate).ThenBy(t => t.Plate)
            .Select(t => new
            {
                t.Id, t.Plate, t.Model, t.DriverName, t.IsInYard, t.LastUpdate,
                t.DriverId, t.OdometerKm, t.NextServiceKm,
                ServiceState = FleetService.ServiceState(t.OdometerKm, t.NextServiceKm),
                LicenseState = Driver.LicenseState(t.Driver == null ? null : t.Driver.LicenseExpiresOn, today),
                LicenseExpiresOn = t.Driver == null ? null : t.Driver.LicenseExpiresOn,
                Status = t.Status.ToString(),
                YardSince = t.Intervals.Where(i => i.Kind == ActivityKind.Yard && i.EndedAt == null)
                    .Select(i => (DateTime?)i.StartedAt).FirstOrDefault(),
                LoadingSince = t.Intervals.Where(i => i.Kind == ActivityKind.Loading && i.EndedAt == null)
                    .Select(i => (DateTime?)i.StartedAt).FirstOrDefault(),
                Trip = db.Trips.Where(trip => trip.TruckId == t.Id && trip.CompletedAt == null && trip.CancelledAt == null)
                    .Select(trip => new { trip.Id, trip.Origin, trip.Destination, trip.DepartedAt,
                        trip.ExpectedReturnAt, trip.EstimatedFromHistory })
                    .FirstOrDefault()
            }).ToListAsync();
        return Ok(fleet);
    }

    [HttpGet("patio")]
    public async Task<IActionResult> GetYard()
    {
        var trucks = await TrucksWithHistory().Where(t => t.IsInYard).ToListAsync();
        return Ok(trucks.Select(TruckDto.From));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var truck = await TrucksWithHistory().FirstOrDefaultAsync(t => t.Id == id);
        return truck == null ? NotFound("Truck not found") : Ok(TruckDto.From(truck));
    }

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public async Task<IActionResult> AddTruck([FromBody] TruckCreateDto dto)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        if (!Truck.TryParseStatus(dto.Status, out var status))
            return InvalidStatus();

        if (status == TruckStatus.Maintenance) return Conflict("Cadastre o caminhão e abra uma manutenção.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Trucks.AnyAsync(t => t.Plate == dto.Plate)) return Conflict("Placa já cadastrada.");

        var truck = new Truck
        {
            Plate = dto.Plate,
            Model = dto.Model,
            Status = status,
            IsInYard = Truck.PresenceFor(status, dto.IsInYard),
            LastUpdate = DateTime.UtcNow
        };

        if (await AssignDriver(truck, dto.DriverId, dto.DriverName) is string error) return Conflict(error);
        if (status == TruckStatus.InTransit && truck.DepartureConflict(Driver.Today) is string blocked)
            return Conflict(blocked);
        truck.StartTracking(truck.LastUpdate.Value);
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();

        await transaction.CommitAsync();
        return Ok(new { truck.Id });
    }

    [Authorize(Policy = "Operate")]
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] TruckUpdateDto dto)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.TruckForOperationAsync(id);
        if (truck == null) return NotFound("Caminhão não encontrado.");
        if (dto.ExpectedDriverId.HasValue && dto.ExpectedDriverId != (truck.DriverId ?? 0))
            return Conflict("O motorista mudou. Atualize a lista antes de continuar.");
        if (dto.ExpectedStatus != null && dto.ExpectedStatus != truck.Status.ToString())
            return Conflict("A situação mudou. Atualize a lista antes de continuar.");

        var status = truck.Status;
        if (dto.Status != null && !Truck.TryParseStatus(dto.Status, out status))
            return InvalidStatus();
        if (dto.Status == null && dto.IsInYard.HasValue && dto.IsInYard != truck.IsInYard)
            status = dto.IsInYard.Value ? TruckStatus.InYard : TruckStatus.InTransit;

        if (dto.Plate != null && await db.Trucks.AnyAsync(t => t.Id != id && t.Plate == dto.Plate))
            return Conflict("Placa já cadastrada.");

        var inside = Truck.PresenceFor(status, dto.IsInYard ?? truck.IsInYard);
        if (truck.StatusConflict(status, inside) is string conflict) return Conflict(conflict);
        if (await AssignDriver(truck, dto.DriverId, dto.DriverName) is string assignmentError)
            return Conflict(assignmentError);
        if (truck.IsInYard && !inside) status = TruckStatus.InTransit;
        if (status == TruckStatus.InTransit && status != truck.Status
            && truck.DepartureConflict(Driver.Today) is string blocked) return Conflict(blocked);

        var trip = await db.OpenTripsFor(id).SingleOrDefaultAsync();
        var now = DateTime.UtcNow;
        if (!truck.IsInYard && inside
            && trip?.ExplainDelay(now, dto.DelayReason) is string error)
            return BadRequest(error);
        var movement = truck.ChangeStatus(status, dto.IsInYard, now, trip);
        if (movement != null) await db.RecordMovementAsync(movement, trip);
        truck.Plate = dto.Plate ?? truck.Plate;
        truck.Model = dto.Model ?? truck.Model;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(new { updated = true });
    }

    [Authorize(Policy = "Admin")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var t = await db.Trucks.FindAsync(id);
        if (t == null) return NotFound();

        if (await db.Movements.AnyAsync(m => m.TruckId == id))
            return Conflict("O caminhão possui histórico de movimentações.");

        if (await db.Trips.AnyAsync(trip => trip.TruckId == id))
            return Conflict("O caminhão possui histórico de viagens.");

        if (t.Status == TruckStatus.InTransit || await db.Maintenance.AnyAsync(m => m.TruckId == id))
            return Conflict("Não é possível remover um caminhão em trânsito ou com histórico de manutenção.");
        db.Trucks.Remove(t);
        await db.SaveChangesAsync();
        return Ok("Truck removed");
    }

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

    private BadRequestObjectResult InvalidStatus() =>
        BadRequest($"Status inválido. Valores permitidos: {string.Join(", ", Enum.GetNames<TruckStatus>())}");
}
