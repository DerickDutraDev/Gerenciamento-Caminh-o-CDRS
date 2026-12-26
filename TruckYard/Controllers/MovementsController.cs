using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Api;
using TruckYard.Data;
using TruckYard.Services;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class MovementsController(AppDbContext db, MovementService service) : ControllerBase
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
        => service.Register(dto, MovementType.Entry).Respond(movement => Ok(MovementDto.From(movement)));

    [Authorize(Policy = "Operate")]
    [HttpPost("exit")]
    public Task<IActionResult> RegisterExit([FromBody] RegisterMovementDto dto)
        => service.Register(dto, MovementType.Exit).Respond(movement => Ok(MovementDto.From(movement)));
}
