using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public record OperationTotals(
    string Plate, int Entries, int Exits,
    int Stays, double? AverageYardSeconds,
    int Loads, double? AverageLoadingSeconds,
    int Returns, int Forecasts, int LateReturns);

public record OperationsReport(OperationTotals Total, IEnumerable<OperationTotals> Vehicles, DispatchReport Dispatch)
{
    public static async Task<OperationsReport> ReadAsync(AppDbContext db, DateTime from, DateTime until)
    {
        var period = db.Movements.Where(m => m.Timestamp >= from && m.Timestamp < until);
        var dispatch = await DispatchReport.ReadAsync(db, period);
        var entries = await period.Where(m => m.Type == MovementType.Entry).Select(m => m.TruckId).ToListAsync();
        var intervals = await db.Intervals.Where(i => i.EndedAt >= from && i.EndedAt < until)
            .Select(i => new { i.TruckId, i.Kind, i.StartedAt, i.EndedAt }).ToListAsync();
        var trips = await db.Trips.Where(t => t.CompletedAt >= from && t.CompletedAt < until)
            .Select(t => new { t.TruckId, t.CompletedAt, t.ExpectedReturnAt }).ToListAsync();

        var ids = entries.Union(dispatch.Departures.Select(d => d.TruckId)).Union(intervals.Select(i => i.TruckId))
            .Union(trips.Select(t => t.TruckId)).ToArray();
        var trucks = await db.Trucks.Where(t => ids.Contains(t.Id)).OrderBy(t => t.Plate)
            .Select(t => new { t.Id, t.Plate }).ToListAsync();
        var arrivals = entries.CountBy(id => id).ToDictionary();
        var exits = dispatch.Departures.CountBy(d => d.TruckId).ToDictionary();
        var times = intervals.ToLookup(i => i.TruckId);
        var returns = trips.ToLookup(t => t.TruckId);

        OperationTotals Summarize(string plate, IEnumerable<int> keys)
        {
            var periods = keys.SelectMany(id => times[id]).ToLookup(i => i.Kind,
                i => (double?)(i.EndedAt!.Value - i.StartedAt).TotalSeconds);
            var completed = keys.SelectMany(id => returns[id]).ToList();
            var yard = periods[ActivityKind.Yard];
            var loading = periods[ActivityKind.Loading];
            return new(plate, keys.Sum(id => arrivals.GetValueOrDefault(id)), keys.Sum(id => exits.GetValueOrDefault(id)),
                yard.Count(), yard.Average(), loading.Count(), loading.Average(),
                completed.Count, completed.Count(t => t.ExpectedReturnAt.HasValue),
                completed.Count(t => t.CompletedAt > t.ExpectedReturnAt));
        }

        return new(Summarize("Total", ids), trucks.Select(t => Summarize(t.Plate, [t.Id])).ToArray(), dispatch);
    }
}
