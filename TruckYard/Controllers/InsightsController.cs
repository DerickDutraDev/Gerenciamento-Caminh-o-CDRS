using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TruckYard.Data;
using TruckYard.Api;
using TruckYard.Services;
using TruckYard.Models;

namespace TruckYard.Controllers;

[ApiController]
[Authorize]
[Route("api/insights")]
public class InsightsController(InsightsQuery query) : ControllerBase
{
    [HttpGet]
    public Task<OperationalInsights> Report(CancellationToken token) => query.Report(token);

    [HttpPost("plan")]
    [Authorize(Policy = "Operate")]
    [RequestSizeLimit(32768)]
    public Task<IActionResult> Plan(DispatchRequest input, [FromServices] DispatchPlanner planner, CancellationToken token) =>
        planner.Simulate(input, token).Respond(Ok);

    [HttpGet("suggestions")]
    public async Task<IActionResult> Suggestions(decimal weightKg, int? tripId, CancellationToken token)
    {
        if (!LoadLimit.Valid(weightKg))
            return BadRequest("Informe um peso entre 0,01 e 1.000.000 kg, com até duas casas decimais.");
        var result = await query.Suggestions(weightKg, tripId, token);
        return result == null ? NotFound("A rota saiu do histórico. Atualize a consulta.") : Ok(result);
    }
}
