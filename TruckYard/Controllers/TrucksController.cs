using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Api;
using TruckYard.Security;
using TruckYard.Data;
using TruckYard.Services;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TrucksController(AppDbContext db, TruckService service) : ControllerBase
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

    [HttpGet("overview")]
    public async Task<IActionResult> Overview()
    {
        var today = Driver.Today;
        var fleet = await db.Trucks.AsNoTracking()
            .OrderByDescending(t => t.LastUpdate).ThenBy(t => t.Plate)
            .Select(t => new
            {
                t.Id, t.Plate, t.Model, t.DriverName, t.IsInYard, t.LastUpdate,
                t.DriverId, t.CapacityKg, t.OdometerKm, t.NextServiceKm,
                ServiceState = FleetService.ServiceState(t.OdometerKm, t.NextServiceKm),
                LicenseState = Driver.LicenseState(t.Driver == null ? null : t.Driver.LicenseExpiresOn, today),
                LicenseExpiresOn = t.Driver == null ? null : t.Driver.LicenseExpiresOn,
                Status = t.Status.ToString(),
                YardSince = t.Intervals.Where(i => i.Kind == ActivityKind.Yard && i.EndedAt == null)
                    .Select(i => (DateTime?)i.StartedAt).FirstOrDefault(),
                LoadingSince = t.Intervals.Where(i => i.Kind == ActivityKind.Loading && i.EndedAt == null)
                    .Select(i => (DateTime?)i.StartedAt).FirstOrDefault(),
                Trip = db.Trips.Where(trip => trip.TruckId == t.Id && trip.CompletedAt == null && trip.CancelledAt == null)
                    .Select(trip => new { trip.Id, trip.Origin, trip.Destination, trip.DepartedAt,
                        trip.ExpectedReturnAt, trip.EstimatedFromHistory })
                    .FirstOrDefault()
            }).ToListAsync();
        return Ok(fleet);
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
        return truck == null ? NotFound("Caminhão não encontrado.") : Ok(TruckDto.From(truck));
    }

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public Task<IActionResult> AddTruck([FromBody] TruckCreateDto dto) =>
        dto.CapacityKg.HasValue && !User.IsInRole(Roles.Admin)
            ? Task.FromResult<IActionResult>(Forbid())
            : service.Create(dto).Respond(truck => Ok(new { truck.Id }));

    [Authorize(Policy = "Operate")]
    [HttpPut("{id}")]
    public Task<IActionResult> Update(int id, [FromBody] TruckUpdateDto dto) =>
        dto.CapacityKg.HasValue && !User.IsInRole(Roles.Admin)
            ? Task.FromResult<IActionResult>(Forbid())
            : service.Update(id, dto).Respond(_ => Ok(new { updated = true }));

    [Authorize(Policy = "Admin")]
    [HttpDelete("{id}")]
    public Task<IActionResult> Delete(int id) =>
        service.Delete(id).Respond(_ => Ok("Truck removed"));
}
