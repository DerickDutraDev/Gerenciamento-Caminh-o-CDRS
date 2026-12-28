using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TruckYard.Api;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Services;

namespace TruckYard.Controllers;

[ApiController]
[Authorize]
[Route("api/finance")]
public class FinanceController(FinanceQuery query, FreightService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Report(int? year, CancellationToken token)
    {
        if (year is < 1 or > 9998) return BadRequest("Informe um ano válido.");
        return Ok(await query.Report(year ?? YardCalendar.Today.Year, token));
    }

    [HttpGet("receivables")]
    public async Task<IActionResult> Receivables(CancellationToken token) => Ok(await query.Receivables(token));

    [Authorize(Policy = "Operate")]
    [HttpPut("{tripId:int}/freight")]
    public Task<IActionResult> Register(int tripId, FreightRequest request) =>
        service.Register(tripId, request).Respond(_ => NoContent());

    [Authorize(Policy = "Operate")]
    [HttpPost("{tripId:int}/payments")]
    public Task<IActionResult> Receive(int tripId, PaymentRequest request) =>
        service.Receive(tripId, request).Respond(p => Ok(new { p.Id }));
}
