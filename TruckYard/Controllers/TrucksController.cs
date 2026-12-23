using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

/// <summary>
/// Gerencia as operações relacionadas aos caminhões.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class TrucksController : ControllerBase
{
    private readonly AppDbContext _db;

    public TrucksController(AppDbContext db) => _db = db;

    private IQueryable<Truck> TrucksWithHistory() => _db.Trucks
        .AsNoTracking()
        .AsSplitQuery()
        .Include(t => t.Cargos)
        .Include(t => t.Movements);

    /// <summary>
    /// Obtém todos os caminhões cadastrados.
    /// </summary>
    /// <returns>Lista de caminhões e seus status.</returns>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var trucks = await TrucksWithHistory().ToListAsync();
        return Ok(trucks.Select(TruckDto.From));
    }

    /// <summary>
    /// Obtém apenas os caminhões que estão fisicamente no pátio.
    /// </summary>
    /// <returns>Lista de caminhões no pátio.</returns>
    [HttpGet("patio")]
    public async Task<IActionResult> GetYard()
    {
        var trucks = await TrucksWithHistory().Where(t => t.IsInYard).ToListAsync();
        return Ok(trucks.Select(TruckDto.From));
    }

    /// <summary>
    /// Busca um caminhão específico pelo ID.
    /// </summary>
    /// <param name="id">ID do caminhão.</param>
    /// <returns>Dados detalhados do caminhão.</returns>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var truck = await TrucksWithHistory().FirstOrDefaultAsync(t => t.Id == id);
        return truck == null ? NotFound("Truck not found") : Ok(TruckDto.From(truck));
    }

    /// <summary>
    /// Cadastra um novo caminhão.
    /// </summary>
    /// <param name="dto">Dados para criação do caminhão.</param>
    /// <returns>ID do caminhão criado.</returns>
    [HttpPost]
    public async Task<IActionResult> AddTruck([FromBody] TruckCreateDto dto)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        if (!Enum.TryParse<TruckStatus>(dto.Status, true, out var status))
        {
            return BadRequest($"Status inválido. Valores permitidos: {string.Join(", ", Enum.GetNames<TruckStatus>())}");
        }

        var truck = new Truck
        {
            Plate = dto.Plate,
            Model = dto.Model,
            DriverName = dto.DriverName,
            Status = status,
            IsInYard = dto.IsInYard
        };  

        _db.Trucks.Add(truck);
        await _db.SaveChangesAsync();

        return Ok(new { truck.Id });
    }

    /// <summary>
    /// Atualiza os dados de um caminhão existente.
    /// </summary>
    /// <param name="id">ID do caminhão.</param>
    /// <param name="dto">Dados a serem atualizados.</param>
    /// <returns>Status da operação.</returns>
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] TruckUpdateDto dto)
    {
        var t = await _db.Trucks.FindAsync(id);
        if (t == null) return NotFound("Truck not found");

        if (dto.Plate != null) t.Plate = dto.Plate;
        if (dto.Model != null) t.Model = dto.Model;
        if (dto.DriverName != null) t.DriverName = dto.DriverName;

        if (dto.Status != null)
        {
            if (!Enum.TryParse<TruckStatus>(dto.Status, true, out var status))
            {
                return BadRequest($"Status inválido. Valores permitidos: {string.Join(", ", Enum.GetNames<TruckStatus>())}");
            }
            t.Status = status;
        }

        if (dto.IsInYard.HasValue) 
            t.IsInYard = dto.IsInYard.Value;

        t.LastUpdate = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return Ok(new { updated = true });
    }

    /// <summary>
    /// Remove um caminhão do sistema.
    /// </summary>
    /// <param name="id">ID do caminhão a ser removido.</param>
    /// <returns>Mensagem de confirmação.</returns>
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var t = await _db.Trucks.FindAsync(id);
        if (t == null) return NotFound();

        if (await _db.Movements.AnyAsync(m => m.TruckId == id))
            return Conflict("O caminhão possui histórico de movimentações.");

        _db.Trucks.Remove(t);
        await _db.SaveChangesAsync();
        return Ok("Truck removed");
    }
}
