using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/trucks/{truckId:int}")]
public class MaintenanceController(AppDbContext db) : ControllerBase
{
    public record Mileage(int? OdometerKm, int? NextServiceKm);
    public record WorkOrder(string Kind, string Description, int? OdometerKm);

    [HttpGet("maintenance")]
    public async Task<IActionResult> History(int truckId) =>
        Ok(await db.Maintenance.AsNoTracking().Where(r => r.TruckId == truckId)
            .OrderByDescending(r => r.Id).ToListAsync());

    [Authorize(Policy = "Operate")]
    [HttpPut("mileage")]
    public async Task<IActionResult> SetMileage(int truckId, Mileage data)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return NotFound();
        if (data.OdometerKm == null) return BadRequest("Informe o hodômetro.");
        var error = FleetService.UpdateMileage(truck, data.OdometerKm.Value, data.NextServiceKm);
        if (error != null) return BadRequest(error);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize(Policy = "Operate")]
    [HttpPost("maintenance")]
    public async Task<IActionResult> Start(int truckId, WorkOrder data)
    {
        if (data.Kind is not ("Preventiva" or "Corretiva") || data.Description.Trim().Length is < 1 or > 500)
            return BadRequest("Informe o tipo e a descrição do serviço.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.TruckForOperationAsync(truckId);
        if (truck == null) return NotFound();
        if (truck.Status == TruckStatus.Maintenance) return Conflict("Já há uma manutenção aberta.");
        if (truck.Status == TruckStatus.InTransit || await db.OpenTripsFor(truckId).AnyAsync(t => t.DepartedAt != null))
            return Conflict("Registre o retorno antes de iniciar uma manutenção.");
        if (data.OdometerKm is not int km || km < 0 || km < truck.OdometerKm)
            return BadRequest("Informe a quilometragem atual, sem reduzir o hodômetro.");

        var record = FleetService.Start(truck, data.Kind, data.Description, km, DateTime.UtcNow);
        db.Maintenance.Add(record);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(record);
    }

    [Authorize(Policy = "Operate")]
    [HttpPost("maintenance/{id:int}/finish")]
    public async Task<IActionResult> Finish(int truckId, int id, Mileage data)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var truck = await db.TruckForOperationAsync(truckId);
        if (truck == null) return NotFound();
        var record = await db.Maintenance.SingleOrDefaultAsync(r => r.Id == id && r.TruckId == truckId);
        if (record == null) return NotFound();
        if (record.FinishedAt != null) return Conflict("Esta manutenção já foi concluída.");
        if (data.OdometerKm == null) return BadRequest("Informe o hodômetro.");
        var error = FleetService.Finish(truck, record, data.OdometerKm.Value, data.NextServiceKm, DateTime.UtcNow);
        if (error != null) return BadRequest(error);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(record);
    }
}
