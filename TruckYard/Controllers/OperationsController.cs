using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TruckYard.Data;

namespace TruckYard.Controllers;

[ApiController]
[Authorize]
[Route("api/operations")]
public class OperationsController(OperationsQuery operations) : ControllerBase
{
    [HttpGet("pending")]
    public async Task<IActionResult> Pending(string? kind, int page = 1, CancellationToken token = default)
    {
        if (kind is not (null or "late" or "license" or "maintenance" or "delivery"))
            return BadRequest("Tipo de pendência inválido.");
        if (page < 1) return BadRequest("Informe uma página positiva.");
        return Ok(await operations.Pending(kind, page, token));
    }

    [HttpGet("search")]
    public async Task<IActionResult> Search(string? q, int page = 1, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Length > 100)
            return BadRequest("Informe uma busca de até 100 caracteres.");
        if (page < 1) return BadRequest("Informe uma página positiva.");
        return Ok(await operations.Search(q.Trim(), page, token));
    }

    [HttpGet("history/{truckId:int}")]
    public async Task<IActionResult> History(int truckId, int page = 1, CancellationToken token = default)
    {
        if (page < 1) return BadRequest("Informe uma página positiva.");
        var history = await operations.History(truckId, page, token);
        return history == null ? NotFound("Caminhão não encontrado.") : Ok(history);
    }
}
