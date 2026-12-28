using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public sealed class InsightsQuery(AppDbContext db)
{
    private Task<List<HistoricalTrip>> History(DateTime now, CancellationToken token)
    {
        var cutoff = now.AddDays(-365);
        var exits = db.Movements.Where(m => m.Type == MovementType.Exit);
        var active = db.TripExpenses.Where(e => e.ReversedAt == null);
        var query =
            from t in db.Trips.AsNoTracking()
            where t.CancelledAt == null && t.DepartedAt != null && t.CompletedAt > t.DepartedAt
                && t.CompletedAt >= cutoff && t.CompletedAt <= now
            join truck in db.Trucks on t.TruckId equals truck.Id
            join exit in exits on new { TripId = (int?)t.Id, t.TruckId } equals new { exit.TripId, exit.TruckId } into movements
            from m in movements.DefaultIfEmpty()
            join freight in db.Freights on t.Id equals freight.TripId into freights
            from f in freights.DefaultIfEmpty()
            select new HistoricalTrip(t.Id, t.TruckId, m.Plate ?? truck.Plate, m.DriverId, m.DriverName,
                t.Origin, t.Destination, t.DepartedAt!.Value, t.CompletedAt!.Value,
                t.EstimatedFromHistory ? null : t.ExpectedReturnAt, t.EndKm - t.StartKm,
                active.Where(e => e.TripId == t.Id).Sum(e => e.Liters ?? 0),
                active.Where(e => e.TripId == t.Id).Sum(e => e.Amount), f == null ? null : f.Amount);
        return query.ToListAsync(token);
    }

    public async Task<OperationalInsights> Report(CancellationToken token) =>
        OperationalInsights.Calculate(await History(DateTime.UtcNow, token));

    public Task<object?> Suggestions(decimal weightKg, int? tripId, CancellationToken token) =>
        db.ReadAsync<object?>(async () =>
        {
            var now = DateTime.UtcNow;
            List<HistoricalTrip> route = [];
            if (tripId.HasValue)
            {
                var history = await History(now, token);
                var selected = history.SingleOrDefault(t => t.Id == tripId);
                if (selected == null) return null;
                route = history.Where(t => t.Route == selected.Route).OrderByDescending(t => t.Return)
                    .ThenByDescending(t => t.Id).ToList();
            }
            var distance = Sample.Recent(route.Where(t => t.DistanceKm > 0).Select(t => (decimal)t.DistanceKm!.Value));
            var fleet = await db.Trucks.AsNoTracking().Include(t => t.Driver)
                .Where(t => t.IsInYard && t.CapacityKg >= weightKg &&
                    !db.Trips.Any(v => v.TruckId == t.Id && v.CompletedAt == null && v.CancelledAt == null) &&
                    !db.Cargos.Any(c => c.TruckId == t.Id && c.ReleasedAt == null) &&
                    !db.Maintenance.Any(m => m.TruckId == t.Id && m.FinishedAt == null))
                .ToListAsync(token);
            var matches = TruckSuggestion.Rank(fleet, route, weightKg, distance.Median, YardCalendar.Date(now));
            return new { Distance = distance, Matches = matches };
        }, token);
}
