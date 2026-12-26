using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public record DeliveryCounts(int Delivered, int Partial, int Refused, int Returned, int Pending)
{
    public int Total => Delivered + Partial + Refused + Returned + Pending;
    public decimal? DeliveredPercent => DispatchReport.Percent(Delivered, Total);
    public decimal? PartialPercent => DispatchReport.Percent(Partial, Total);
    public decimal? RefusedPercent => DispatchReport.Percent(Refused, Total);
    public decimal? ReturnedPercent => DispatchReport.Percent(Returned, Total);
    public decimal? PendingPercent => DispatchReport.Percent(Pending, Total);

    public static DeliveryCounts Count(IEnumerable<string?> outcomes)
    {
        int delivered = 0, partial = 0, refused = 0, returned = 0, pending = 0;
        foreach (var outcome in outcomes)
        {
            switch (outcome)
            {
                case "Delivered": delivered++; break;
                case "Partial": partial++; break;
                case "Refused": refused++; break;
                case "Returned": returned++; break;
                default: pending++; break;
            }
        }
        return new(delivered, partial, refused, returned, pending);
    }
}

public record Departure(
    int TruckId, string Plate, int? DriverId, string? DriverName, DateTime DepartedAt,
    int? TripId, string? Origin, string? Destination, DateTime? ExpectedReturnAt, DateTime? CompletedAt,
    decimal? LoadedKg, decimal? CapacityKg, DeliveryCounts Deliveries)
{
    public decimal? OccupancyPercent => LoadedKg.HasValue && CapacityKg is > 0
        ? DispatchReport.Percent(LoadedKg.Value, CapacityKg.Value) : null;
}

public record DispatchReport(
    int MeasuredExits, decimal LoadedKg, decimal CapacityKg,
    DeliveryCounts Deliveries, IReadOnlyList<Departure> Departures)
{
    public decimal? OccupancyPercent => Percent(LoadedKg, CapacityKg);

    internal static decimal? Percent(decimal part, decimal total) =>
        total > 0 ? Math.Round(100 * part / total, 1, MidpointRounding.AwayFromZero) : null;

    public static async Task<DispatchReport> ReadAsync(AppDbContext db, IQueryable<Movement> movements)
    {
        var exits = await (
            from m in movements
            where m.Type == MovementType.Exit
            join t in db.Trips on m.TripId equals t.Id into trips
            from trip in trips.DefaultIfEmpty()
            orderby m.Timestamp descending, m.Id descending
            select new
            {
                m.TruckId, Plate = m.Plate ?? m.Truck.Plate, m.DriverId, m.DriverName, m.Timestamp,
                m.TripId, trip.Origin, trip.Destination, trip.ExpectedReturnAt, trip.CompletedAt,
                m.LoadedKg, m.CapacityKg,
                Outcomes = db.Cargos.Where(c => c.TripId != null && c.TripId == m.TripId && c.TruckId == m.TruckId)
                    .Select(c => c.Outcome).ToList()
            }).ToListAsync();

        var departures = exits.Select(m => new Departure(m.TruckId, m.Plate, m.DriverId, m.DriverName,
            m.Timestamp, m.TripId, m.Origin, m.Destination, m.ExpectedReturnAt, m.CompletedAt,
            m.LoadedKg, m.CapacityKg, DeliveryCounts.Count(m.Outcomes))).ToList();
        var measured = departures.Where(d => d.OccupancyPercent.HasValue).ToList();
        return new(measured.Count, measured.Sum(d => d.LoadedKg!.Value), measured.Sum(d => d.CapacityKg!.Value),
            DeliveryCounts.Count(exits.SelectMany(m => m.Outcomes)), departures);
    }
}
