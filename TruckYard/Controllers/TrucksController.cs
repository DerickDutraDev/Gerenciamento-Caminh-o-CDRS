using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TruckYard.Api;
using TruckYard.Security;
using TruckYard.Data;
using TruckYard.Services;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TrucksController(FleetQuery fleet, TruckService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken token = default) =>
        Ok(await fleet.List(yardOnly: false, token));

    [HttpGet("overview")]
    public async Task<IActionResult> Overview(CancellationToken token = default) =>
        Ok(await fleet.Overview(token));

    [HttpGet("page")]
    public async Task<IActionResult> Page(string scope = "all", TruckStatus? status = null,
        string? q = null, int page = 1, int size = 25, CancellationToken token = default)
    {
        if (scope is not ("all" or "yard" or "outside" or "transit"))
            return BadRequest("Lista de veículos inválida.");
        if (page < 1 || size is < 1 or > 100)
            return BadRequest("Informe uma página positiva e de 1 a 100 veículos por página.");
        if (q?.Length > 100) return BadRequest("Use até 100 caracteres na busca.");
        return Ok(await fleet.Page(scope, status, q, page, size, token));
    }

    [HttpGet("patio")]
    public async Task<IActionResult> GetYard(CancellationToken token = default) =>
        Ok(await fleet.List(yardOnly: true, token));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id, CancellationToken token = default)
    {
        var truck = await fleet.Find(id, token);
        return truck == null ? NotFound("Caminhão não encontrado.") : Ok(truck);
    }

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public Task<IActionResult> AddTruck([FromBody] TruckCreateDto dto) =>
        CannotSetCapacity(dto.CapacityKg)
            ? Task.FromResult<IActionResult>(Forbid())
            : service.Create(dto).Respond(truck => Ok(new { truck.Id }));

    [Authorize(Policy = "Operate")]
    [HttpPut("{id}")]
    public Task<IActionResult> Update(int id, [FromBody] TruckUpdateDto dto) =>
        CannotSetCapacity(dto.CapacityKg)
            ? Task.FromResult<IActionResult>(Forbid())
            : service.Update(id, dto).Respond(_ => Ok(new { updated = true }));

    private bool CannotSetCapacity(decimal? capacityKg) => capacityKg.HasValue && !User.IsInRole(Roles.Admin);

    [Authorize(Policy = "Admin")]
    [HttpDelete("{id}")]
    public Task<IActionResult> Delete(int id, [FromQuery] Guid? expectedVersion) =>
        service.Delete(id, expectedVersion).Respond(_ => Ok("Truck removed"));
}
