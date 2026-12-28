namespace TruckYard.Models;

public sealed record RouteSample(int TruckId, int? DistanceKm, decimal Costs);

public sealed record TruckSuggestion(int TruckId, string Plate, string Model, string Driver, decimal CapacityKg,
    int RemainingKm, bool ServiceSoon, int RouteTrips, Sample Costs)
{
    public static List<TruckSuggestion> Rank(IEnumerable<Truck> available, IReadOnlyList<RouteSample> newestFirst,
        decimal weightKg, decimal? distanceKm, DateOnly today)
    {
        var history = newestFirst.ToLookup(t => t.TruckId);
        var matches = new List<TruckSuggestion>();
        foreach (var truck in available)
        {
            var remaining = truck.NextServiceKm - truck.OdometerKm;
            if (!truck.IsInYard || truck.Status is not (TruckStatus.InYard or TruckStatus.Available) ||
                truck.DepartureConflict(today) != null || remaining == null || remaining <= distanceKm ||
                truck.CapacityKg is not decimal capacity || !LoadLimit.Fits(capacity, [], weightKg)) continue;

            var trips = history[truck.Id];
            var costs = Sample.Recent(trips.Where(t => t.Costs > 0).Select(t => t.Costs));
            var soon = FleetService.ServiceState(truck.OdometerKm, truck.NextServiceKm) == "Soon";
            matches.Add(new(truck.Id, truck.Plate, truck.Model, truck.Driver!.Name, capacity,
                remaining.Value, soon, trips.Count(), costs));
        }

        return matches.OrderBy(t => t.ServiceSoon).ThenBy(t => t.Costs.Median == null)
            .ThenBy(t => t.Costs.Median).ThenByDescending(t => t.RouteTrips)
            .ThenBy(t => t.CapacityKg).ThenBy(t => t.TruckId).Take(3).ToList();
    }
}
