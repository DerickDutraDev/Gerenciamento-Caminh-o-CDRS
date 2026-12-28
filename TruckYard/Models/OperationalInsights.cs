namespace TruckYard.Models;

public sealed record HistoricalTrip(int Id, int TruckId, string Plate, int? DriverId, string? Driver,
    string Origin, string Destination, DateTime Departure, DateTime Return, DateTime? Deadline,
    int? DistanceKm, decimal Liters, decimal Costs, decimal? Freight)
{
    public (string Origin, string Destination) Route =>
        (Origin.Trim().ToUpperInvariant(), Destination.Trim().ToUpperInvariant());

    public decimal? LitersPer100Km => DistanceKm > 0 && Liters > 0 ? Liters * 100 / DistanceKm : null;
    public bool HasResult => Costs > 0 && Freight > 0;
}

public sealed record Sample(int Count, decimal? Median)
{
    public const int Minimum = 3;
    public const int Maximum = 10;

    public static Sample Recent(IEnumerable<decimal> latestFirst)
    {
        var values = latestFirst.Take(Maximum).Order().ToArray();
        var count = values.Length;
        if (count < Minimum) return new(count, null);
        return new(count, (values[(count - 1) / 2] + values[count / 2]) / 2);
    }
}

public sealed record RouteReview(int TripId, string Origin, string Destination, int Trips,
    Sample Estimate, int RecentResults, int Losses)
{
    public bool RecurringLoss => RecentResults == 3 && Losses >= 2;
}

public sealed record TruckResult(int TruckId, string Plate, int Trips, int Included, decimal Profit, decimal? Margin);
public sealed record DriverResult(int DriverId, string Name, int Trips, long DistanceKm, int Measured,
    int OnTime, int Scheduled);
public sealed record OperationalInsights(int Trips, int WithoutDriver, List<RouteReview> Routes,
    List<TruckResult> Vehicles, List<DriverResult> Drivers, List<TravelAlert> Alerts)
{
    public static OperationalInsights Calculate(IReadOnlyList<HistoricalTrip> history)
    {
        var trips = history.OrderByDescending(t => t.Return).ThenByDescending(t => t.Id).ToList();
        var routes = trips.GroupBy(t => t.Route).Select(group =>
        {
            var first = group.First();
            var costs = Sample.Recent(group.Where(t => t.Costs > 0).Select(t => t.Costs));
            var last = group.Where(t => t.HasResult).Take(3).ToList();
            return new RouteReview(first.Id, first.Origin, first.Destination, group.Count(), costs,
                last.Count, last.Count(t => t.Freight < t.Costs));
        }).OrderByDescending(r => r.RecurringLoss).ThenByDescending(r => r.Trips).ToList();

        var vehicles = trips.GroupBy(t => t.TruckId).Select(group =>
        {
            var priced = group.Where(t => t.HasResult).ToList();
            var revenue = priced.Sum(t => t.Freight!.Value);
            var profit = revenue - priced.Sum(t => t.Costs);
            return new TruckResult(group.Key, group.First().Plate, group.Count(), priced.Count, profit,
                TripBalance.Percentage(profit, revenue));
        }).Where(t => t.Included > 0).OrderByDescending(t => t.Profit)
            .ThenByDescending(t => t.Margin).ThenBy(t => t.TruckId).ToList();

        var drivers = trips.Where(t => t.DriverId.HasValue).GroupBy(t => t.DriverId!.Value).Select(group =>
            new DriverResult(group.Key, group.First().Driver ?? "Sem nome", group.Count(),
                group.Sum(t => (long)(t.DistanceKm ?? 0)), group.Count(t => t.DistanceKm > 0),
                group.Count(t => t.Return <= t.Deadline), group.Count(t => t.Deadline.HasValue)))
            .OrderByDescending(d => d.Trips).ThenBy(d => d.DriverId).ToList();

        return new(trips.Count, trips.Count(t => t.DriverId == null), routes, vehicles, drivers,
            TravelAlert.Compare(trips));
    }
}
