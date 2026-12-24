using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CargoController(AppDbContext db) : ControllerBase
{
    [HttpGet("truck/{truckId}")]
    public async Task<IActionResult> GetCargoByTruck(int truckId)
    {
        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return NotFound("Truck not found");

        var cargos = await db.Cargos
            .Where(c => c.TruckId == truckId)
            .AsNoTracking()
            .Select(c => CargoDto.From(c))
            .ToListAsync();

        return Ok(cargos);
    }

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public async Task<IActionResult> AddCargo([FromBody] CargoCreateDto dto)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.Trucks.FindAsync(dto.TruckId);
        if (truck == null) return NotFound("Truck not found");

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
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return Ok(CargoDto.From(cargo));
    }
}
