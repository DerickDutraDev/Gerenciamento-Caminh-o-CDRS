using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Api;
using TruckYard.Data;
using TruckYard.Services;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CargoController(AppDbContext db, CargoService service) : ControllerBase
{
    [HttpGet("truck/{truckId}")]
    public async Task<IActionResult> GetCargoByTruck(int truckId)
    {
        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return NotFound("Caminhão não encontrado.");

        var cargos = await db.Cargos
            .Where(c => c.TruckId == truckId)
            .AsNoTracking()
            .Select(c => CargoDto.From(c))
            .ToListAsync();

        return Ok(cargos);
    }

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public Task<IActionResult> AddCargo([FromBody] CargoCreateDto dto) =>
        service.AddCargo(dto).Respond(cargo => Ok(CargoDto.From(cargo)));

    [Authorize(Policy = "Operate")]
    [HttpPut("{id:int}/delivery")]
    public Task<IActionResult> RecordDelivery(int id, DeliveryRequest request) =>
        service.RecordDelivery(id, request).Respond(cargo => Ok(CargoDto.From(cargo)));
}
