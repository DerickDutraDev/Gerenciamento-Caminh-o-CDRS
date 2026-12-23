using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DashboardController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var totalTrucks = await db.Trucks.CountAsync();
        var inYard = await db.Trucks.CountAsync(t => t.IsInYard);
        var loading = await db.Trucks.CountAsync(t => t.Status == Models.TruckStatus.Loading);
        var inTransit = await db.Trucks.CountAsync(t => t.Status == Models.TruckStatus.InTransit);
        var maintenance = await db.Trucks.CountAsync(t => t.Status == Models.TruckStatus.Maintenance);

        return Ok(new
        {
            totalTrucks,
            inYard,
            loading,
            inTransit,
            maintenance
        });
    }
}
