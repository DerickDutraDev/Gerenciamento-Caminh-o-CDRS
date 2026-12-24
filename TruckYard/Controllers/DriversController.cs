using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/drivers")]
public class DriversController(AppDbContext db) : ControllerBase
{
    public record Registration(string Name, DateOnly LicenseExpiresOn);

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var today = Driver.Today;
        return Ok(await db.Drivers.AsNoTracking().OrderBy(d => d.Name).ThenBy(d => d.Id)
            .Select(d => new { d.Id, d.Name, d.LicenseExpiresOn,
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

    private async Task<IActionResult> Save(int? id, Registration data)
    {
        var name = data.Name.Trim();
        if (name.Length is < 1 or > 100 || data.LicenseExpiresOn == default)
            return BadRequest("Informe o nome e a validade da CNH.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var driver = id == null ? new Driver() : await db.Drivers.Include(d => d.Truck)
            .SingleOrDefaultAsync(d => d.Id == id);
        if (driver == null) return NotFound("Motorista não encontrado.");
        if (driver.Truck?.Status == TruckStatus.InTransit && name != driver.Name)
            return Conflict("Aguarde o retorno para alterar o nome do motorista.");

        driver.Name = name;
        driver.LicenseExpiresOn = data.LicenseExpiresOn;
        if (driver.Truck != null) driver.Truck.DriverName = name;
        if (id == null) db.Drivers.Add(driver);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(new { driver.Id });
    }
}
