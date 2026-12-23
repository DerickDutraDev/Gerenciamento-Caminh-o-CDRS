using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

/// <summary>
/// Gerencia o registro de entradas e saídas (movimentações) dos caminhões.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class MovementsController : ControllerBase
{
    private readonly AppDbContext _db;

    public MovementsController(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Obtém o histórico de todas as movimentações.
    /// </summary>
    /// <returns>Lista de movimentações ordenadas por data.</returns>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var list = await _db.Movements
            .AsNoTracking()
            .Include(m => m.Truck)
            .OrderByDescending(m => m.Timestamp)
            .ToListAsync();

        return Ok(list.Select(MovementDto.From));
    }

    /// <summary>
    /// Registra a entrada de um caminhão no pátio.
    /// Atualiza o status do caminhão para 'InYard'.
    /// </summary>
    /// <param name="dto">Dados da entrada.</param>
    /// <returns>Dados da movimentação registrada.</returns>
    [Authorize(Policy = "Operate")]
    [HttpPost("entry")]
    public async Task<IActionResult> RegisterEntry([FromBody] MovementEntryDto dto)
    {
        return await Register(dto.TruckId, dto.Notes, MovementType.Entry);
    }

    [Authorize(Policy = "Operate")]
    [HttpPost("exit")]
    public Task<IActionResult> RegisterExit([FromBody] MovementExitDto dto)
        => Register(dto.TruckId, dto.Notes, MovementType.Exit);

    private async Task<IActionResult> Register(int truckId, string? notes, MovementType type)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();
        var truck = await _db.Trucks.FindAsync(truckId);
        if (truck == null) return NotFound("Caminhão não encontrado.");

        var trip = await _db.OpenTripsFor(truckId).SingleOrDefaultAsync();
        var movement = truck.RegisterMovement(type, DateTime.UtcNow, notes, trip);
        if (movement == null)
            return Conflict(type == MovementType.Entry
                ? "O caminhão já está no pátio."
                : "O caminhão já está fora do pátio.");

        _db.Movements.Add(movement);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(MovementDto.From(movement));
    }
}
