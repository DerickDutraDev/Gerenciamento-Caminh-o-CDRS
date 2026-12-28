using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public sealed class InsightsQuery(AppDbContext db)
{
    private IQueryable<Trip> Completed(DateTime now) =>
        db.Trips.AsNoTracking().Where(t => t.CancelledAt == null && t.DepartedAt != null &&
            t.CompletedAt > t.DepartedAt && t.CompletedAt >= now.AddDays(-365) && t.CompletedAt <= now);

    private Task<List<HistoricalTrip>> History(DateTime now, CancellationToken token)
    {
        var exits = db.Movements.Where(m => m.Type == MovementType.Exit);
        var query =
            from t in Completed(now)
            join truck in db.Trucks on t.TruckId equals truck.Id
            join exit in exits on new { TripId = (int?)t.Id, t.TruckId } equals new { exit.TripId, exit.TruckId } into movements
            from m in movements.DefaultIfEmpty()
            join freight in db.Freights on t.Id equals freight.TripId into freights
            from f in freights.DefaultIfEmpty()
            select new HistoricalTrip(t.Id, t.TruckId, m.Plate ?? truck.Plate, m.DriverId, m.DriverName,
                t.Origin, t.Destination, t.DepartedAt!.Value, t.CompletedAt!.Value,
                t.EstimatedFromHistory ? null : t.ExpectedReturnAt, t.EndKm - t.StartKm,
                db.ActiveExpenses.Where(e => e.TripId == t.Id).Sum(e => e.Liters ?? 0),
                db.ActiveExpenses.Where(e => e.TripId == t.Id).Sum(e => e.Amount), f == null ? null : f.Amount);
        return query.ToListAsync(token);
    }

    public async Task<OperationalInsights> Report(CancellationToken token) =>
        OperationalInsights.Calculate(await History(DateTime.UtcNow, token));

    public Task<object?> Suggestions(decimal weightKg, int? tripId, CancellationToken token) =>
        db.ReadAsync<object?>(async () =>
        {
            var now = DateTime.UtcNow;
            var route = tripId is int id ? await RouteHistory(id, now, token) : [];
            if (route == null) return null;
            var distance = Sample.Recent(route.Where(t => t.DistanceKm > 0).Select(t => (decimal)t.DistanceKm!.Value));
            var fleet = await db.Trucks.AsNoTracking().Include(t => t.Driver)
                .Where(t => t.IsInYard && t.CapacityKg >= weightKg &&
                    !db.OpenTrips.Any(v => v.TruckId == t.Id) &&
                    !db.Cargos.Any(c => c.TruckId == t.Id && c.ReleasedAt == null) &&
                    !db.Maintenance.Any(m => m.TruckId == t.Id && m.FinishedAt == null))
                .ToListAsync(token);
            var matches = TruckSuggestion.Rank(fleet, route, weightKg, distance.Median, YardCalendar.Date(now));
            return new { Distance = distance, Matches = matches };
        }, token);

    private async Task<List<RouteSample>?> RouteHistory(int tripId, DateTime now, CancellationToken token)
    {
        var history = Completed(now);
        var reference = await history.Where(t => t.Id == tripId)
            .Select(t => new { t.Origin, t.Destination }).SingleOrDefaultAsync(token);
        if (reference == null) return null;

        // O NOCASE nativo do SQLite não normaliza letras acentuadas.
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        connection.CreateCollation("TY_STOP", (a, b) => string.CompareOrdinal(Trip.StopKey(a), Trip.StopKey(b)));
        return await history.Where(t => EF.Functions.Collate(t.Origin, "TY_STOP") == reference.Origin &&
                EF.Functions.Collate(t.Destination, "TY_STOP") == reference.Destination)
            .OrderByDescending(t => t.CompletedAt).ThenByDescending(t => t.Id)
            .Select(t => new RouteSample(t.TruckId, t.EndKm - t.StartKm,
                db.ActiveExpenses.Where(e => e.TripId == t.Id).Sum(e => e.Amount)))
            .ToListAsync(token);
    }
}
