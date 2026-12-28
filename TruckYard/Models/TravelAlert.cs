namespace TruckYard.Models;

public sealed record Deviation(decimal Actual, decimal Median, int Count, decimal ChangePercent)
{
    public static Deviation? Check(decimal actual, Sample sample, int threshold)
    {
        if (sample.Median is not > 0) return null;
        var baseline = sample.Median.Value;
        if (100 * actual <= (100 + threshold) * baseline) return null;
        return new(actual, baseline, sample.Count,
            Math.Round((actual - baseline) * 100 / baseline, 2, MidpointRounding.AwayFromZero));
    }
}

public sealed record TravelAlert(int TripId, string Plate, string Origin, string Destination,
    DateTime Departure, Deviation? Expense, Deviation? Consumption)
{
    public const int ExpenseThreshold = 30;
    public const int ConsumptionThreshold = 20;

    public static List<TravelAlert> Compare(IEnumerable<HistoricalTrip> history)
    {
        var alerts = new List<TravelAlert>();
        foreach (var route in history.GroupBy(t => t.Route))
        {
            var completed = route.OrderBy(t => t.Return).ThenBy(t => t.Id).ToArray();
            var costs = new Queue<decimal>();
            var fuel = new Dictionary<int, Queue<decimal>>();
            var index = 0;
            foreach (var trip in route.OrderBy(t => t.Departure))
            {
                while (index < completed.Length && completed[index].Return < trip.Departure)
                {
                    var prior = completed[index++];
                    if (prior.Costs > 0) Remember(costs, prior.Costs);
                    if (prior.LitersPer100Km is not decimal consumption) continue;
                    if (!fuel.TryGetValue(prior.TruckId, out var readings))
                        fuel[prior.TruckId] = readings = new();
                    Remember(readings, consumption);
                }
                var expense = Deviation.Check(trip.Costs, Sample.Recent(costs.Reverse()), ExpenseThreshold);
                var usage = trip.LitersPer100Km is decimal value && fuel.TryGetValue(trip.TruckId, out var previous)
                    ? Deviation.Check(value, Sample.Recent(previous.Reverse()), ConsumptionThreshold) : null;
                if (expense != null || usage != null)
                    alerts.Add(new(trip.Id, trip.Plate, trip.Origin, trip.Destination, trip.Departure, expense, usage));
            }
        }
        return alerts.OrderByDescending(a => a.Departure).ThenByDescending(a => a.TripId).ToList();
    }

    private static void Remember(Queue<decimal> readings, decimal value)
    {
        if (readings.Count == Sample.Maximum) readings.Dequeue();
        readings.Enqueue(value);
    }
}
