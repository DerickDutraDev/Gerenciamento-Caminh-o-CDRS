using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;

namespace TruckYard.Controllers;

[ApiController]
[Authorize(Policy = "Admin")]
[Route("api/admin/audit")]
public class AuditController(AppDbContext db) : ControllerBase
{
    private static string ContainsPattern(string text) =>
        "%" + text.Trim().Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";

    [HttpGet]
    public async Task<IActionResult> List(string? plate = null, string? actor = null, int? tripId = null,
        int? truckId = null, DateTimeOffset? from = null, DateTimeOffset? until = null, long? before = null)
    {
        if (from >= until) return BadRequest("Informe um período válido.");
        var query = db.AuditEvents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(plate))
        {
            var key = plate.Replace("-", "").Replace(" ", "");
            var term = ContainsPattern(key.Length == 0 ? plate : key);
            var matches = db.AuditEvents.Where(e => e.TruckId != null &&
                (EF.Functions.Like(e.Plate!.Replace("-", "").Replace(" ", ""), term, "!") ||
                 EF.Functions.Like(e.PreviousPlate!.Replace("-", "").Replace(" ", ""), term, "!")))
                .Select(e => e.TruckId);
            query = query.Where(e => e.TruckId != null && matches.Contains(e.TruckId));
        }
        if (!string.IsNullOrWhiteSpace(actor))
        {
            var username = ContainsPattern(actor);
            query = query.Where(e => EF.Functions.Like(e.Actor, username, "!"));
        }
        if (tripId != null) query = query.Where(e => e.TripId == tripId);
        if (truckId != null) query = query.Where(e => e.TruckId == truckId);
        if (from.HasValue) query = query.Where(e => e.OccurredAt >= from.Value.UtcDateTime);
        if (until.HasValue) query = query.Where(e => e.OccurredAt < until.Value.UtcDateTime);
        if (before.HasValue) query = query.Where(e => e.Id < before.Value);

        const int size = 30;
        var records = await query.OrderByDescending(e => e.Id).Take(size + 1).ToListAsync();
        return Ok(new
        {
            Items = records.Take(size).Select(e => new
            {
                e.Id, e.OccurredAt, e.Actor, e.Action, e.TruckId, e.Plate,
                e.TripId, e.Account, e.Reason, Changes = JsonSerializer.Deserialize<JsonElement>(e.Changes)
            }),
            Next = records.Count > size ? records[size - 1].Id : (long?)null
        });
    }
}
