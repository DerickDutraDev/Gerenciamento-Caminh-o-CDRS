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

        var truck = new Truck
        {
            Plate = dto.Plate,
            Model = dto.Model,
            DriverName = dto.DriverName,
            Status = status,
            IsInYard = dto.IsInYard
        };

        db.Trucks.Add(truck);
        await db.SaveChangesAsync();

        return Ok(new { truck.Id });
    }

    [Authorize(Policy = "Operate")]
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] TruckUpdateDto dto)
    {
        var t = await db.Trucks.FindAsync(id);
        if (t == null) return NotFound("Truck not found");

        var status = t.Status;
        if (dto.Status != null && !Truck.TryParseStatus(dto.Status, out status))
            return InvalidStatus();

        t.Plate = dto.Plate ?? t.Plate;
        t.Model = dto.Model ?? t.Model;
        t.DriverName = dto.DriverName ?? t.DriverName;
        t.Status = status;
        t.IsInYard = dto.IsInYard ?? t.IsInYard;
        t.LastUpdate = DateTime.UtcNow;

        await db.SaveChangesAsync();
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

        db.Trucks.Remove(t);
        await db.SaveChangesAsync();
        return Ok("Truck removed");
    }

    private BadRequestObjectResult InvalidStatus() =>
        BadRequest($"Status inválido. Valores permitidos: {string.Join(", ", Enum.GetNames<TruckStatus>())}");
}
