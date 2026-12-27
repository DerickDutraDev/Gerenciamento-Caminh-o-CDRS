namespace TruckYard.Models;

public sealed record TripCosts(int? DistanceKm, decimal Fuel, decimal Toll, decimal Maintenance,
    decimal Liters, int Deliveries, int Pending, bool Completed)
{
    public decimal Total => Fuel + Toll + Maintenance;
}

public sealed record CostTotals(int Trips, long DistanceKm, decimal Fuel, decimal Toll, decimal Maintenance,
    decimal Liters, int Deliveries, int Pending, decimal? CostPerKm, decimal? KmPerLiter, decimal? CostPerDelivery,
    int MeasuredTrips, int FueledTrips, int SettledTrips)
{
    public decimal Total => Fuel + Toll + Maintenance;

    public static CostTotals Calculate(IReadOnlyCollection<TripCosts> trips)
    {
        var measured = trips.Where(t => t.Completed && t.DistanceKm > 0 && t.Total > 0).ToList();
        var fueled = measured.Where(t => t.Liters > 0).ToList();
        var settled = trips.Where(t => t.Completed && t.Pending == 0 && t.Total > 0).ToList();
        return new(trips.Count, trips.Sum(t => (long)(t.DistanceKm ?? 0)),
            trips.Sum(t => t.Fuel), trips.Sum(t => t.Toll), trips.Sum(t => t.Maintenance),
            trips.Sum(t => t.Liters), trips.Sum(t => t.Deliveries), trips.Sum(t => t.Pending),
            Ratio(measured.Sum(t => t.Total), measured.Sum(t => (long)t.DistanceKm!.Value)),
            Ratio(fueled.Sum(t => (long)t.DistanceKm!.Value), fueled.Sum(t => t.Liters)),
            Ratio(settled.Sum(t => t.Total), settled.Sum(t => t.Deliveries)),
            measured.Count, fueled.Count, settled.Count);
    }

    private static decimal? Ratio(decimal total, decimal units) =>
        units > 0 ? decimal.Round(total / units, 2, MidpointRounding.AwayFromZero) : null;
}
