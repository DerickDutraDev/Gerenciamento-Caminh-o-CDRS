using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DashboardController(AppDbContext db) : ControllerBase
{
    [HttpGet("report")]
    public async Task<IActionResult> Report(DateTimeOffset? from, DateTimeOffset? until)
    {
        if (!from.HasValue || !until.HasValue || from >= until)
            return BadRequest("Informe um período válido.");
        return Ok(await OperationsReport.ReadAsync(db, from.Value.UtcDateTime, until.Value.UtcDateTime));
    }

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var counts = await db.Trucks.GroupBy(t => 1)
            .Select(group => new
            {
                TotalTrucks = group.Count(),
                InYard = group.Count(t => t.IsInYard),
                Loading = group.Count(t => t.Status == TruckStatus.Loading),
                InTransit = group.Count(t => t.Status == TruckStatus.InTransit),
                Maintenance = group.Count(t => t.Status == TruckStatus.Maintenance)
            }).SingleOrDefaultAsync();

        return Ok(counts ?? new { TotalTrucks = 0, InYard = 0, Loading = 0, InTransit = 0, Maintenance = 0 });
    }
}
