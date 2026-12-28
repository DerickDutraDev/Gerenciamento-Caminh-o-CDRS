using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public sealed class FinanceQuery(AppDbContext db)
{
    private sealed record Line(int Id, int TruckId, string Plate, string Origin, string Destination,
        DateTime DepartedAt, string? Customer, TripBalance Balance);

    private async Task<List<Line>> Rows(IQueryable<Trip> trips, CancellationToken token)
    {
        var today = YardCalendar.Today;
        return await (from t in trips.AsNoTracking()
            join truck in db.Trucks on t.TruckId equals truck.Id
            join f in db.Freights on t.Id equals f.TripId into freights
            from f in freights.DefaultIfEmpty()
            where t.DepartedAt != null && t.CancelledAt == null
            orderby t.DepartedAt descending, t.Id descending
            select new Line(t.Id, truck.Id,
                db.Movements.Where(m => m.TripId == t.Id && m.Type == MovementType.Exit)
                    .Select(m => m.Plate).FirstOrDefault() ?? truck.Plate,
                t.Origin, t.Destination, t.DepartedAt!.Value, f == null ? null : f.Customer,
                new TripBalance(f == null ? null : f.Amount,
                    db.FreightPayments.Where(p => p.TripId == t.Id).Sum(p => p.Amount),
                    db.TripExpenses.Where(e => e.TripId == t.Id && e.ReversedAt == null).Sum(e => e.Amount),
                    t.CompletedAt != null, f == null ? null : f.DueDate, today)))
            .ToListAsync(token);
    }

    public async Task<object> Report(int year, CancellationToken token)
    {
        var from = YardCalendar.StartOfYear(year);
        var until = YardCalendar.StartOfYear(year + 1);
        var trips = await Rows(db.Trips.Where(t => t.DepartedAt >= from && t.DepartedAt < until), token);
        var months = trips.ToLookup(t => YardCalendar.Date(t.DepartedAt).Month);
        var monthly = Enumerable.Range(1, 12).Select(month => new
        {
            Month = month, Totals = Summarize(months[month])
        });
        var vehicles = trips.GroupBy(t => t.TruckId).Select(g => new
        {
            TruckId = g.Key, g.First().Plate, Totals = Summarize(g)
        }).OrderBy(g => g.Totals.Profit == null).ThenBy(g => g.Totals.Profit);
        var routes = trips.GroupBy(t => (t.Origin.Trim().ToUpperInvariant(), t.Destination.Trim().ToUpperInvariant()))
            .Select(g => new { g.First().Origin, g.First().Destination, Totals = Summarize(g) })
            .OrderBy(g => g.Totals.Profit == null).ThenBy(g => g.Totals.Profit);
        return new { Year = year, Totals = Summarize(trips), Trips = trips, Monthly = monthly,
            Vehicles = vehicles, Routes = routes };
    }

    public async Task<object> Receivables(CancellationToken token)
    {
        var outstanding = db.Freights.Where(f => f.Amount >
            db.FreightPayments.Where(p => p.TripId == f.TripId).Sum(p => p.Amount));
        var trips = await Rows(db.Trips.Where(t => outstanding.Any(f => f.TripId == t.Id)), token);
        var open = trips.OrderBy(t => t.Balance.DueDate)
            .ThenBy(t => t.Id).ToList();
        return new { Trips = open, Outstanding = open.Sum(t => t.Balance.Outstanding),
            Overdue = open.Where(t => t.Balance.Overdue).Sum(t => t.Balance.Outstanding) };
    }

    private static FinanceTotals Summarize(IEnumerable<Line> rows) =>
        FinanceTotals.Calculate(rows.Select(t => t.Balance));
}
