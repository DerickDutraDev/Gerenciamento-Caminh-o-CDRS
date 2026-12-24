using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Api;
using TruckYard.Data;
using TruckYard.Services;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/trucks/{truckId:int}")]
public class MaintenanceController(AppDbContext db, MaintenanceService service) : ControllerBase
{
    [HttpGet("maintenance")]
    public async Task<IActionResult> History(int truckId) =>
        Ok(await db.Maintenance.AsNoTracking().Where(r => r.TruckId == truckId)
            .OrderByDescending(r => r.Id).ToListAsync());

    [Authorize(Policy = "Operate")]
    [HttpPut("mileage")]
    public Task<IActionResult> SetMileage(int truckId, Mileage data) =>
        service.SetMileage(truckId, data).Respond(_ => NoContent());

    [Authorize(Policy = "Operate")]
    [HttpPost("maintenance")]
    public Task<IActionResult> Start(int truckId, WorkOrder data) =>
        service.Start(truckId, data).Respond(Ok);

    [Authorize(Policy = "Operate")]
    [HttpPost("maintenance/{id:int}/finish")]
    public Task<IActionResult> Finish(int truckId, int id, Mileage data) =>
        service.Finish(truckId, id, data).Respond(Ok);
}
