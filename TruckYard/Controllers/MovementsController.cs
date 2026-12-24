using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class MovementsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int? limit = null)
    {
        if (limit is <= 0) return BadRequest("Informe um limite positivo.");

        var query = db.Movements
            .AsNoTracking()
            .Include(m => m.Truck)
            .OrderByDescending(m => m.Timestamp)
            .ThenByDescending(m => m.Id);
        var list = await (limit.HasValue ? query.Take(limit.Value) : query).ToListAsync();

        return Ok(list.Select(MovementDto.From));
    }

    [Authorize(Policy = "Operate")]
    [HttpPost("entry")]
    public Task<IActionResult> RegisterEntry([FromBody] MovementEntryDto dto)
        => Register(dto.TruckId, dto.Notes, MovementType.Entry);

    [Authorize(Policy = "Operate")]
    [HttpPost("exit")]
    public Task<IActionResult> RegisterExit([FromBody] MovementExitDto dto)
        => Register(dto.TruckId, dto.Notes, MovementType.Exit, dto.ExpectedTripId);

    private async Task<IActionResult> Register(int truckId, string? notes, MovementType type, int? expectedTripId = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return NotFound("Caminhão não encontrado.");

        var trip = await db.OpenTripsFor(truckId).SingleOrDefaultAsync();
        if (expectedTripId.HasValue && expectedTripId != (trip?.Id ?? 0))
            return Conflict("A viagem mudou. Confira o destino antes de confirmar a saída.");

        var movement = truck.RegisterMovement(type, DateTime.UtcNow, notes, trip);
        if (movement == null)
            return Conflict(type == MovementType.Entry
                ? "O caminhão já está no pátio."
                : "O caminhão já está fora do pátio.");

        db.Movements.Add(movement);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(MovementDto.From(movement));
    }
}
