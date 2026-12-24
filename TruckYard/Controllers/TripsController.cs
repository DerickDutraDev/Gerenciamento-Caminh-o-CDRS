using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Api;
using TruckYard.Data;
using TruckYard.Services;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/trucks/{truckId:int}/trips")]
public class TripsController(AppDbContext db, TripService service) : ControllerBase
{
    [Authorize(Policy = "Operate")]
    [HttpPut("{tripId:int}/forecast")]
    public Task<IActionResult> UpdateForecast(int truckId, int tripId, Forecast forecast) =>
        service.UpdateForecast(truckId, tripId, forecast).Respond(_ => NoContent());

    [Authorize(Policy = "Operate")]
    [HttpPost("{tripId:int}/cancel")]
    public Task<IActionResult> Cancel(int truckId, int tripId, Cancellation request) =>
        service.Cancel(truckId, tripId, request).Respond(_ => NoContent());

    [HttpGet]
    public async Task<IActionResult> List(int truckId) =>
        Ok(await db.Trips.Where(t => t.TruckId == truckId).OrderByDescending(t => t.Id).ToListAsync());

    [Authorize(Policy = "Operate")]
    [HttpPost]
    public Task<IActionResult> Create(int truckId, Plan plan) =>
        service.Create(truckId, plan).Respond(Ok);
}
