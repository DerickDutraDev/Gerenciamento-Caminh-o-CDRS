using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TruckYard.Api;
using TruckYard.Data;
using TruckYard.Services;

namespace TruckYard.Controllers;

public sealed record ReverseExpense(string Reason);

[ApiController]
[Authorize]
[Route("api/costs")]
public class CostsController(CostQuery query, CostService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Report(DateTimeOffset? from, DateTimeOffset? until, CancellationToken token)
    {
        if (from == null || until == null || from >= until || until - from > TimeSpan.FromDays(366))
            return BadRequest("Informe um período de até 366 dias.");
        return Ok(await query.Report(from.Value.UtcDateTime, until.Value.UtcDateTime, token));
    }

    [HttpGet("{tripId:int}")]
    public async Task<IActionResult> Detail(int tripId, CancellationToken token)
    {
        var result = await query.Detail(tripId, token);
        return result == null ? NotFound("Não há saída registrada para esta viagem.") : Ok(result);
    }

    [Authorize(Policy = "Operate")]
    [HttpPost("{tripId:int}/expenses")]
    public Task<IActionResult> Add(int tripId, ExpenseRequest request) =>
        service.Add(tripId, request).Respond(e => Ok(new { e.Id }));

    [Authorize(Policy = "Admin")]
    [HttpPut("{tripId:int}/expenses/{expenseId:int}/reversal")]
    public Task<IActionResult> Reverse(int tripId, int expenseId, ReverseExpense request) =>
        service.Reverse(tripId, expenseId, request.Reason).Respond(_ => NoContent());

    [Authorize(Policy = "Operate")]
    [HttpPut("{tripId:int}/distance")]
    public Task<IActionResult> Distance(int tripId, DistanceRequest request) =>
        service.RecordDistance(tripId, request).Respond(_ => NoContent());
}
