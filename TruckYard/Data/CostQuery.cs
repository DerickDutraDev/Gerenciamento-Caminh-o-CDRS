using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public sealed class CostQuery(AppDbContext db)
{
    private sealed record Row(int Id, int TruckId, string Plate, string Origin, string Destination,
        DateTime DepartedAt, DateTime? CompletedAt, int? DepartureOdometerKm, int? StartKm, int? EndKm,
        TripCosts Costs);

    private IQueryable<Trip> Departures => db.Trips.AsNoTracking()
        .Where(t => t.DepartedAt != null && t.CancelledAt == null);

    private async Task<List<Row>> Rows(IQueryable<Trip> trips, CancellationToken token)
    {
        var data = await (from t in trips
            join truck in db.Trucks on t.TruckId equals truck.Id
            orderby t.DepartedAt descending, t.Id descending
            select new
            {
                t.Id, t.TruckId, t.Origin, t.Destination, t.DepartedAt, t.CompletedAt,
                t.DepartureOdometerKm, t.StartKm, t.EndKm,
                Plate = db.Movements.Where(m => m.TripId == t.Id && m.Type == MovementType.Exit)
                    .Select(m => m.Plate).FirstOrDefault() ?? truck.Plate,
                Deliveries = db.Cargos.Where(c => c.TripId == t.Id && c.TruckId == t.TruckId)
                    .Count(c => c.Outcome == "Delivered" || c.Outcome == "Partial"),
                Pending = db.Cargos.Where(c => c.TripId == t.Id && c.TruckId == t.TruckId)
                    .Count(c => c.Outcome == null),
                Expenses = db.TripExpenses.Where(e => e.TripId == t.Id && e.ReversedAt == null)
                    .Select(e => new { e.Category, e.Amount, e.Liters }).ToList()
            }).ToListAsync(token);

        return data.Select(t => new Row(t.Id, t.TruckId, t.Plate, t.Origin, t.Destination,
            t.DepartedAt!.Value, t.CompletedAt, t.DepartureOdometerKm, t.StartKm, t.EndKm,
            new TripCosts(t.EndKm - t.StartKm,
                t.Expenses.Where(e => e.Category == "Fuel").Sum(e => e.Amount),
                t.Expenses.Where(e => e.Category == "Toll").Sum(e => e.Amount),
                t.Expenses.Where(e => e.Category == "Maintenance").Sum(e => e.Amount),
                t.Expenses.Sum(e => e.Liters ?? 0), t.Deliveries, t.Pending, t.CompletedAt != null))).ToList();
    }

    public Task<object?> Detail(int tripId, CancellationToken token) => db.ReadAsync<object?>(async () =>
    {
        var trip = (await Rows(Departures.Where(t => t.Id == tripId), token)).SingleOrDefault();
        if (trip == null) return null;
        var expenses = await db.TripExpenses.Where(e => e.TripId == tripId)
            .OrderByDescending(e => e.Id)
            .Select(e => new { e.Id, e.Category, e.Receipt, e.Amount, e.Liters, e.RecordedAt, e.ReversedAt, e.ReversalReason })
            .ToListAsync(token);
        var freight = await db.Freights.AsNoTracking().SingleOrDefaultAsync(f => f.TripId == tripId, token);
        var payments = await db.FreightPayments.Where(p => p.TripId == tripId)
            .OrderByDescending(p => p.Id).Select(p => new { p.Id, p.Reference, p.Amount, p.ReceivedAt })
            .ToListAsync(token);
        var balance = new TripBalance(freight?.Amount, payments.Sum(p => p.Amount), trip.Costs.Total,
            trip.CompletedAt.HasValue, freight?.DueDate, YardCalendar.Today);
        return new { Trip = trip, Expenses = expenses, Totals = CostTotals.Calculate([trip.Costs]),
            Customer = freight?.Customer, Payments = payments, Balance = balance };
    }, token);

    public async Task<object> Report(DateTime from, DateTime until, CancellationToken token)
    {
        var trips = await Rows(Departures.Where(t => t.DepartedAt >= from && t.DepartedAt < until), token);
        var vehicles = trips.GroupBy(t => t.TruckId).Select(g => new
        {
            TruckId = g.Key, g.First().Plate, Totals = CostTotals.Calculate(g.Select(t => t.Costs).ToList())
        }).OrderByDescending(v => v.Totals.Total);
        var routes = trips.GroupBy(t => (t.Origin.Trim().ToUpperInvariant(), t.Destination.Trim().ToUpperInvariant()))
            .Select(g => new
            {
                g.First().Origin, g.First().Destination, Totals = CostTotals.Calculate(g.Select(t => t.Costs).ToList())
            }).OrderByDescending(r => r.Totals.Total);
        return new { Trips = trips, Vehicles = vehicles, Routes = routes,
            Totals = CostTotals.Calculate(trips.Select(t => t.Costs).ToList()) };
    }
}
