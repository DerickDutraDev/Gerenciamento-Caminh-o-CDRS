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
    public Task<IActionResult> RegisterEntry([FromBody] RegisterMovementDto dto)
        => Register(dto, MovementType.Entry);

    [Authorize(Policy = "Operate")]
    [HttpPost("exit")]
    public Task<IActionResult> RegisterExit([FromBody] RegisterMovementDto dto)
        => Register(dto, MovementType.Exit);

    private async Task<IActionResult> Register(RegisterMovementDto dto, MovementType type)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.TruckForOperationAsync(dto.TruckId);
        if (truck == null) return NotFound("Caminhão não encontrado.");

        if (dto.ExpectedDriverId.HasValue && dto.ExpectedDriverId != (truck.DriverId ?? 0))
            return Conflict("O motorista mudou. Confira o caminhão novamente.");
        if (dto.ExpectedStatus != null && dto.ExpectedStatus != truck.Status.ToString())
            return Conflict("A situação mudou. Confira o caminhão novamente.");

        var trip = await db.OpenTripsFor(dto.TruckId).SingleOrDefaultAsync();
        if (dto.ExpectedTripId.HasValue && dto.ExpectedTripId != (trip?.Id ?? 0))
            return Conflict("A viagem mudou. Confira o destino antes de confirmar.");

        if (truck.Status == TruckStatus.Maintenance) return Conflict("Conclua a manutenção antes de movimentar o caminhão.");
        if (type == MovementType.Exit && truck.DepartureConflict(Driver.Today) is string blocked)
            return Conflict(blocked);

        var now = DateTime.UtcNow;
        if (type == MovementType.Entry && trip?.ExplainDelay(now, dto.DelayReason) is string error)
            return BadRequest(error);
        var movement = truck.RegisterMovement(type, now, dto.Notes, trip);
        if (movement == null)
            return Conflict(type == MovementType.Entry
                ? "O caminhão já está no pátio."
                : "O caminhão já está fora do pátio.");

        await db.RecordMovementAsync(movement, trip);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(MovementDto.From(movement));
    }
}
