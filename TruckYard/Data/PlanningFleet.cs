using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

internal sealed record PlanningVehicle(Truck Truck, Trip? Trip, List<PlannedLoad> Loads)
{
    public decimal AvailableKg => Truck.CapacityKg!.Value - Loads.Sum(c => c.WeightKg);

    public string? DepartureWarning(decimal? roadKm)
    {
        if (Truck.DepartureConflict(Driver.Today) is string reason) return reason;
        if (Truck.Status == TruckStatus.Unloading) return "Conclua a descarga antes de planejar o embarque.";
        if (Truck.NextServiceKm - Truck.OdometerKm <= roadKm)
            return "O percurso atinge a quilometragem da próxima revisão.";
        return null;
    }
}

internal static class PlanningFleetQuery
{
    public static async Task<List<PlanningVehicle>> PlanningFleet(this AppDbContext db, int? truckId, CancellationToken token)
    {
        var plans = await db.OpenTrips.AsNoTracking().Where(t => truckId == null || t.TruckId == truckId)
            .ToDictionaryAsync(t => t.TruckId, token);
        var loads = await db.Cargos.Where(c => c.ReleasedAt == null && (truckId == null || c.TruckId == truckId))
            .Select(c => new { c.TruckId, c.TripId, c.WeightKg, c.Destination }).ToListAsync(token);
        var byTruck = loads.ToLookup(c => c.TruckId);
        var trucks = await db.Trucks.AsNoTracking().Include(t => t.Driver)
            .Where(t => t.IsInYard && t.CapacityKg > 0 && (truckId == null || t.Id == truckId) &&
                !db.Maintenance.Any(m => m.TruckId == t.Id && m.FinishedAt == null))
            .OrderBy(t => t.Plate).ToListAsync(token);

        var fleet = new List<PlanningVehicle>();
        foreach (var truck in trucks)
        {
            var trip = plans.GetValueOrDefault(truck.Id);
            if (trip?.DepartedAt != null || truck.TripPlanningConflict(false) != null) continue;
            var current = byTruck[truck.Id].Where(c => c.TripId == null || c.TripId == trip?.Id)
                .Select(c => new PlannedLoad(c.Destination ?? "", c.WeightKg)).ToList();
            fleet.Add(new(truck, trip, current));
        }
        return fleet;
    }
}
