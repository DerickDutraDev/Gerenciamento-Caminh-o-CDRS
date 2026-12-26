using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Api;
using TruckYard.Security;
using TruckYard.Data;
using TruckYard.Services;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TrucksController(AppDbContext db, TruckService service) : ControllerBase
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
    public async Task<IActionResult> Overview(CancellationToken token = default) =>
        Ok(await new FleetQuery(db).Overview(token));

    [HttpGet("page")]
    public async Task<IActionResult> Page(string scope = "all", TruckStatus? status = null,
        string? q = null, int page = 1, int size = 25, CancellationToken token = default)
    {
        if (scope is not ("all" or "yard" or "outside" or "transit"))
            return BadRequest("Lista de veículos inválida.");
        if (page < 1 || size is < 1 or > 100)
            return BadRequest("Informe uma página positiva e de 1 a 100 veículos por página.");
        if (q?.Length > 100) return BadRequest("Use até 100 caracteres na busca.");
        return Ok(await new FleetQuery(db).Page(scope, status, q, page, size, token));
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
        return truck == null ? NotFound("Caminhão não encontrado.") : Ok(TruckDto.From(truck));
    }

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public Task<IActionResult> AddTruck([FromBody] TruckCreateDto dto) =>
        dto.CapacityKg.HasValue && !User.IsInRole(Roles.Admin)
            ? Task.FromResult<IActionResult>(Forbid())
            : service.Create(dto).Respond(truck => Ok(new { truck.Id }));

    [Authorize(Policy = "Operate")]
    [HttpPut("{id}")]
    public Task<IActionResult> Update(int id, [FromBody] TruckUpdateDto dto) =>
        dto.CapacityKg.HasValue && !User.IsInRole(Roles.Admin)
            ? Task.FromResult<IActionResult>(Forbid())
            : service.Update(id, dto).Respond(_ => Ok(new { updated = true }));

    [Authorize(Policy = "Admin")]
    [HttpDelete("{id}")]
    public Task<IActionResult> Delete(int id) =>
        service.Delete(id).Respond(_ => Ok("Truck removed"));
}
