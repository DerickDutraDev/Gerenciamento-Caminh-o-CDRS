using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

/// <summary>
/// Gerencia as cargas transportadas pelos caminhões.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class CargoController : ControllerBase
{
    private readonly AppDbContext _db;

    public CargoController(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Lista as cargas associadas a um caminhão específico.
    /// </summary>
    /// <param name="truckId">ID do caminhão.</param>
    /// <returns>Lista de cargas do caminhão.</returns>
    [HttpGet("truck/{truckId}")]
    public async Task<IActionResult> GetCargoByTruck(int truckId)
    {
        var truck = await _db.Trucks.FindAsync(truckId);
        if (truck == null) return NotFound("Truck not found");

        var cargos = await _db.Cargos
            .Where(c => c.TruckId == truckId)
            .AsNoTracking()
            .Select(c => CargoDto.From(c))
            .ToListAsync();

        return Ok(cargos);
    }

    /// <summary>
    /// Adiciona uma nova carga a um caminhão.
    /// </summary>
    /// <param name="dto">Dados da carga.</param>
    /// <returns>Dados da carga criada.</returns>
    [HttpPost]
    public async Task<IActionResult> AddCargo([FromBody] CargoCreateDto dto)
    {
        var truck = await _db.Trucks.FindAsync(dto.TruckId);
        if (truck == null) return NotFound("Truck not found");

        var tripId = await _db.Trips.Where(t => t.TruckId == dto.TruckId && t.CompletedAt == null)
            .Select(t => (int?)t.Id).SingleOrDefaultAsync();
        var cargo = new Cargo
        {
            Description = dto.Description,
            WeightKg = dto.WeightKg,
            TripId = tripId,
            TruckId = dto.TruckId
        };

        _db.Cargos.Add(cargo);
        await _db.SaveChangesAsync();

        return Ok(CargoDto.From(cargo));
    }
}
