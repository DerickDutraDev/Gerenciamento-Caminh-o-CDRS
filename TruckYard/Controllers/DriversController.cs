using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Api;
using TruckYard.Data;
using TruckYard.Services;
using TruckYard.Dtos;
using TruckYard.Models;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/drivers")]
public class DriversController(AppDbContext db, DriverService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List()
    {
        var today = Driver.Today;
        return Ok(await db.Drivers.AsNoTracking().OrderBy(d => d.Name).ThenBy(d => d.Id)
            .Select(d => new { d.Id, d.Version, d.Name, d.LicenseExpiresOn,
                LicenseState = Driver.LicenseState(d.LicenseExpiresOn, today),
                TruckId = d.Truck == null ? (int?)null : d.Truck.Id,
                Plate = d.Truck == null ? null : d.Truck.Plate })
            .ToListAsync());
    }

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public Task<IActionResult> Create(Registration data) => Save(null, data);

    [Authorize(Policy = "Operate")]
    [HttpPut("{id:int}")]
    public Task<IActionResult> Update(int id, Registration data) => Save(id, data);

    private Task<IActionResult> Save(int? id, Registration data) =>
        service.Save(id, data).Respond(driver => Ok(new { driver.Id, driver.Version }));
}
