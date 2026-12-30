using TruckYard.Data;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed record DispatchRequest(string Origin, string Destination, PlannedLoad[] Loads, string? Plate = null,
    int? TruckId = null, int? TripId = null, decimal? RoadKm = null, decimal? CostPerKm = null, decimal? Revenue = null)
{
    public Failure? Validate()
    {
        if (string.IsNullOrWhiteSpace(Origin) || Origin.Length > 120 ||
            string.IsNullOrWhiteSpace(Destination) || Destination.Length > 120)
            return Invalid("Informe a origem e o destino final da viagem.");
        if (Loads == null || Loads.Length > 10 || (Loads.Length == 0 && TripId == null) ||
            Loads.Any(l => l == null || !LoadLimit.Valid(l.WeightKg) ||
                string.IsNullOrWhiteSpace(l.Destination) || l.Destination.Length > 120))
            return Invalid("Confira os destinos e pesos das cargas.");
        if (TruckId is <= 0 || TripId is <= 0 || (TripId != null && TruckId == null) ||
            (Plate != null && LicensePlate.Parse(Plate) == null)) return OperationRequest.InvalidContext();
        if (RoadKm.HasValue != CostPerKm.HasValue ||
            new[] { RoadKm, CostPerKm, Revenue }.Any(v => v.HasValue && !FinancialInput.ValidAmount(v.Value)))
            return Invalid("Informe km e custo por km juntos. Use valores positivos até 1.000.000 com até duas casas decimais.");
        if (RoadKm * CostPerKm < 0.01m) return Invalid("O custo estimado precisa atingir pelo menos um centavo.");
        return null;
    }
}

public sealed record DispatchVehicle(int Id, string Plate, int? TripId, decimal CapacityKg, decimal Occupancy,
    decimal RemainingKg, string? Warning, bool MissingMileage);
public sealed record DispatchEstimate(decimal? Cost, decimal? Profit, decimal? Margin, int HistoricalTrips);
public sealed record DispatchPlan(DeliveryRoute Route, DispatchVehicle? Vehicle, decimal WeightKg,
    int? AvoidedTrips, DispatchEstimate Estimate);

public sealed class DispatchPlanner(AppDbContext db, InsightsQuery insights)
{
    public Task<Operation<DispatchPlan>> Simulate(DispatchRequest input, CancellationToken token)
    {
        if (input.Validate() is Failure failure) return Task.FromResult<Operation<DispatchPlan>>(failure);
        return db.ReadAsync(() => Build(input, token), token);
    }

    private async Task<Operation<DispatchPlan>> Build(DispatchRequest input, CancellationToken token)
    {
        var fleet = await db.PlanningFleet(input.TruckId, token);
        var weight = input.Loads.Sum(c => c.WeightKg);
        var plate = LicensePlate.Parse(input.Plate)?.Key;
        var candidates = fleet.Where(v => (plate == null || LicensePlate.Parse(v.Truck.Plate)?.Key == plate)
            && LoadLimit.Fits(v.Truck.CapacityKg, v.Loads.Select(c => c.WeightKg), weight)
            && (v.Trip == null || (Municipality.Key(v.Trip.Origin) == Municipality.Key(input.Origin)
                && Municipality.Key(v.Trip.Destination) == Municipality.Key(input.Destination))));

        PlanningVehicle? selected;
        if (input.TruckId.HasValue)
        {
            selected = candidates.SingleOrDefault();
            if (selected == null || selected.Trip?.Id != input.TripId)
                return Conflict("Confira a viagem, a placa e a capacidade atual do caminhão.");
        }
        else
        {
            selected = candidates.Where(v => v.DepartureWarning(input.RoadKm) == null)
                .OrderByDescending(v => v.Trip != null)
                .ThenBy(v => v.Truck.NextServiceKm == null || v.Truck.OdometerKm == null)
                .ThenBy(v => FleetService.ServiceState(v.Truck.OdometerKm, v.Truck.NextServiceKm) == "Soon")
                .ThenBy(v => v.AvailableKg - weight).ThenBy(v => v.Truck.Id).FirstOrDefault();
        }

        var existing = selected?.Loads.Select(l => string.IsNullOrWhiteSpace(l.Destination)
            ? l with { Destination = input.Destination } : l) ?? [];
        var route = DeliveryRoute.Suggest(input.Origin, input.Destination, existing, input.Loads);
        var total = route.Stops.Sum(s => s.WeightKg);
        DispatchVehicle? vehicle = null;
        int? avoided = null;
        if (selected != null)
        {
            var truck = selected.Truck;
            var capacity = truck.CapacityKg!.Value;
            var warning = selected.DepartureWarning(input.RoadKm);
            vehicle = new(truck.Id, truck.Plate, selected.Trip?.Id, capacity,
                decimal.Round(total * 100 / capacity, 2), capacity - total, warning,
                truck.NextServiceKm == null || truck.OdometerKm == null);
            if (warning == null && input.Loads.Length > 0)
                avoided = input.Loads.Length - (selected.Trip == null ? 1 : 0);
        }

        var estimate = await Estimate(input, route, token);
        return new DispatchPlan(route, vehicle, total, avoided, estimate);
    }

    private async Task<DispatchEstimate> Estimate(DispatchRequest input, DeliveryRoute route, CancellationToken token)
    {
        var history = input.RoadKm.HasValue ? new Sample(0, null)
            : await insights.ComparableCosts(input.Origin, input.Destination, route.Stops, token);
        decimal? raw = input.RoadKm * input.CostPerKm ?? history.Median;
        decimal? cost = raw.HasValue ? decimal.Round(raw.Value, 2, MidpointRounding.AwayFromZero) : null;
        var profit = input.Revenue - cost;
        return new(cost, profit, TripBalance.Percentage(profit, input.Revenue), history.Count);
    }
}
