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
        var fleet = await db.Trucks.AsNoTracking()
            .OrderByDescending(t => t.LastUpdate).ThenBy(t => t.Plate)
            .Select(t => new
            {
                t.Id, t.Plate, t.Model, t.DriverName, t.IsInYard, t.LastUpdate,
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

        if (await db.Trucks.AnyAsync(t => t.Plate == dto.Plate)) return Conflict("Placa já cadastrada.");

        var truck = new Truck
        {
            Plate = dto.Plate,
            Model = dto.Model,
            DriverName = dto.DriverName,
            Status = status,
            IsInYard = Truck.PresenceFor(status, dto.IsInYard),
            LastUpdate = DateTime.UtcNow
        };

        truck.StartTracking(truck.LastUpdate.Value);
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();

        return Ok(new { truck.Id });
    }

    [Authorize(Policy = "Operate")]
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] TruckUpdateDto dto)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.TruckForOperationAsync(id);
        if (truck == null) return NotFound("Caminhão não encontrado.");
        if (dto.ExpectedStatus != null && dto.ExpectedStatus != truck.Status.ToString())
            return Conflict("A situação mudou. Atualize a lista antes de continuar.");

        var status = truck.Status;
        if (dto.Status != null && !Truck.TryParseStatus(dto.Status, out status))
            return InvalidStatus();
        if (dto.Status == null && dto.IsInYard.HasValue && dto.IsInYard != truck.IsInYard)
            status = dto.IsInYard.Value ? TruckStatus.InYard : TruckStatus.InTransit;

        if (dto.Plate != null && await db.Trucks.AnyAsync(t => t.Id != id && t.Plate == dto.Plate))
            return Conflict("Placa já cadastrada.");

        var trip = await db.OpenTripsFor(id).SingleOrDefaultAsync();
        var now = DateTime.UtcNow;
        if (!truck.IsInYard && Truck.PresenceFor(status, dto.IsInYard ?? truck.IsInYard)
            && trip?.ExplainDelay(now, dto.DelayReason) is string error)
            return BadRequest(error);
        var movement = truck.ChangeStatus(status, dto.IsInYard, now, trip);
        if (movement != null) await db.RecordMovementAsync(movement, trip);
        truck.Plate = dto.Plate ?? truck.Plate;
        truck.Model = dto.Model ?? truck.Model;
        truck.DriverName = dto.DriverName ?? truck.DriverName;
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

        db.Trucks.Remove(t);
        await db.SaveChangesAsync();
        return Ok("Truck removed");
    }

    private BadRequestObjectResult InvalidStatus() =>
        BadRequest($"Status inválido. Valores permitidos: {string.Join(", ", Enum.GetNames<TruckStatus>())}");
}
