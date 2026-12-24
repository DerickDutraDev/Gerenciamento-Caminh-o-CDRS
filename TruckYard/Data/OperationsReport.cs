using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public record OperationTotals(
    string Plate, int Entries, int Exits,
    int Stays, double? AverageYardSeconds,
    int Loads, double? AverageLoadingSeconds,
    int Returns, int Forecasts, int LateReturns);

public record OperationsReport(OperationTotals Total, IEnumerable<OperationTotals> Vehicles)
{
    public static async Task<OperationsReport> ReadAsync(AppDbContext db, DateTime from, DateTime until)
    {
        var movements = await db.Movements.Where(m => m.Timestamp >= from && m.Timestamp < until)
            .Select(m => new { m.TruckId, m.Type }).ToListAsync();
        var intervals = await db.Intervals.Where(i => i.EndedAt >= from && i.EndedAt < until)
            .Select(i => new { i.TruckId, i.Kind, i.StartedAt, i.EndedAt }).ToListAsync();
        var trips = await db.Trips.Where(t => t.CompletedAt >= from && t.CompletedAt < until)
            .Select(t => new { t.TruckId, t.CompletedAt, t.ExpectedReturnAt }).ToListAsync();

        var ids = movements.Select(m => m.TruckId).Union(intervals.Select(i => i.TruckId))
            .Union(trips.Select(t => t.TruckId)).ToArray();
        var trucks = await db.Trucks.Where(t => ids.Contains(t.Id)).OrderBy(t => t.Plate)
            .Select(t => new { t.Id, t.Plate }).ToListAsync();
        var byTruck = movements.ToLookup(m => m.TruckId);
        var times = intervals.ToLookup(i => i.TruckId);
        var returns = trips.ToLookup(t => t.TruckId);

        OperationTotals Summarize(string plate, IEnumerable<int> keys)
        {
            var events = keys.SelectMany(id => byTruck[id]).ToList();
            var periods = keys.SelectMany(id => times[id]).ToLookup(i => i.Kind,
                i => (double?)(i.EndedAt!.Value - i.StartedAt).TotalSeconds);
            var completed = keys.SelectMany(id => returns[id]).ToList();
            var yard = periods[ActivityKind.Yard];
            var loading = periods[ActivityKind.Loading];
            return new(plate, events.Count(m => m.Type == MovementType.Entry),
                events.Count(m => m.Type == MovementType.Exit),
                yard.Count(), yard.Average(), loading.Count(), loading.Average(),
                completed.Count, completed.Count(t => t.ExpectedReturnAt.HasValue),
                completed.Count(t => t.CompletedAt > t.ExpectedReturnAt));
        }

        return new(Summarize("Total", ids), trucks.Select(t => Summarize(t.Plate, [t.Id])).ToArray());
    }
}
