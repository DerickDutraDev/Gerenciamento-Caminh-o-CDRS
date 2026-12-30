using System.Net;
using System.Net.Http.Json;
using TruckYard.Models;
using TruckYard.Security;
using TruckYard.Services;

namespace TruckYard.Tests;

public class DispatchPlannerTests
{
    [Fact]
    public void NearbyCitiesShareAGroupAndThePlannedEndStaysLast()
    {
        var route = DeliveryRoute.Suggest("Itu/SP", "Santos/SP",
        [
            new("Santos", 50), new("São Paulo/SP", 10), new("Salto/SP", 70),
            new("sao paulo / sp", 20), new("Itu", 10)
        ]);
        Assert.True(route.Located);
        Assert.Equal(["Itu", "Salto/SP", "São Paulo/SP", "Santos"], route.Stops.Select(s => s.City));
        Assert.Equal([1, 1, 2, 3], route.Stops.Select(s => s.Group!.Value));
        Assert.Equal(30, route.Stops[2].WeightKg);
        Assert.Equal(2, route.Stops[2].Loads);
        Assert.InRange(route.Stops[1].FromPreviousKm!.Value, 1m, 15m);
    }

    [Theory]
    [InlineData("Santa Maria")]
    [InlineData("Loja Norte")]
    [InlineData("Santos/RJ")]
    public void UnknownOrAmbiguousAddressHasNoFictitiousDistance(string name)
    {
        var route = DeliveryRoute.Suggest("Campinas/SP", "Itu/SP", [new("Itu", 3), new(name, 5)]);
        Assert.False(route.Located);
        Assert.Equal(name, route.Stops[0].City);
        Assert.All(route.Stops, s => Assert.Null(s.FromPreviousKm));
    }

    [Fact]
    public void AnEmptyTripDoesNotInventADelivery()
    {
        var route = DeliveryRoute.Suggest("Itu", "Campinas", []);
        Assert.Empty(route.Stops);
    }
}

public class DispatchApiTests : ApiTest
{
    private const string PathName = "/api/insights/plan";
    private static DispatchRequest Batch => new("Campinas", "Santos",
        [new("Itu/SP", 25), new("Santos/SP", 35)]);

    private async Task<DispatchPlan> Plan(DispatchRequest request)
    {
        using var result = await client.PostAsJsonAsync(PathName, request);
        return (await result.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<DispatchPlan>())!;
    }

    [Fact]
    public async Task ReadyPlannedTripTakesPriorityAndIncludesExistingLoads()
    {
        var ready = await RegisterVehicle("ABC1234", await AddDriver(), 60);
        var id = await RegisterVehicle("ABC2345", await AddDriver(), 100);
        var trip = await PlanTrip(id, "Santos");
        var command = new { truckId = id, operationId = Guid.NewGuid(), expectedTripId = trip.Id,
            description = "Caixas", weightKg = 20, destination = "Itu" };
        (await client.PostAsJsonAsync("/api/cargo", command)).EnsureSuccessStatusCode();
        var plan = await Plan(Batch with { RoadKm = 200, CostPerKm = 2.75m, Revenue = 500 });
        Assert.Equal(id, plan.Vehicle!.Id);
        Assert.Equal(trip.Id, plan.Vehicle.TripId);
        Assert.Equal(80, plan.Vehicle.Occupancy);
        Assert.Equal(20, plan.Vehicle.RemainingKg);
        Assert.Equal(2, plan.AvoidedTrips);
        Assert.Equal(45, plan.Route.Stops[0].WeightKg);
        Assert.Equal(0, Assert.Single(plan.Route.Stops[0].InvoiceIndexes));
        Assert.Equal(new DispatchEstimate(550, -50, -10, 0), plan.Estimate);

        var same = await Plan(Batch with { TruckId = id, TripId = trip.Id, Loads = [] });
        Assert.Equal(20, same.WeightKg);
        Assert.Null(same.AvoidedTrips);
        var restricted = await Plan(Batch with { Plate = "abc-1234" });
        Assert.Equal(ready, restricted.Vehicle!.Id);
        Assert.Equal(100, restricted.Vehicle.Occupancy);
        Assert.Equal(1, restricted.AvoidedTrips);
        Assert.Null(restricted.Estimate.Profit);
        Assert.Empty((await client.GetFromJsonAsync<Trip[]>($"/api/trucks/{ready}/trips"))!);
    }

    [Fact]
    public async Task NeverOffersIncompatibleVehiclesOrStalePlans()
    {
        await RegisterVehicle("AAA1111", await AddDriver(), 59.99m);
        var id = await RegisterVehicle("BBB2222");
        var other = await RegisterVehicle("EEE3333", await AddDriver());
        await PlanTrip(other, "Outro destino");
        var none = await Plan(Batch);
        Assert.Null(none.Vehicle);
        Assert.Null(none.AvoidedTrips);
        Assert.NotNull((await Plan(Batch with { TruckId = id })).Vehicle!.Warning);
        foreach (var request in new[] { Batch with { TruckId = id, TripId = 123 },
            Batch with { TruckId = id, Plate = "CCC1111" }, Batch with { TruckId = 999 } })
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(PathName, request)).StatusCode);
    }

    [Fact]
    public async Task ValidatesInputAndOperatorPermission()
    {
        using var viewer = await Login(Roles.Manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync(PathName, Batch)).StatusCode);
        foreach (var request in new[] { Batch with { Origin = " " }, Batch with { Loads = [] },
            Batch with { Loads = [new("Itu", -1)] }, Batch with { Loads = [new("Itu", 1.001m)] },
            Batch with { Loads = Enumerable.Repeat(new PlannedLoad("Itu", 1), 11).ToArray() },
            Batch with { TripId = 1 }, Batch with { Plate = "??" }, Batch with { RoadKm = 120 },
            Batch with { RoadKm = 0.01m, CostPerKm = 0.01m }, Batch with { CostPerKm = 2 }, Batch with { Revenue = 0 }, Batch with { Revenue = 123.456m } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(PathName, request)).StatusCode);
    }
}
