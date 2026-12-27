using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Security;
using TruckYard.Services;

namespace TruckYard.Tests;

public class CostRuleTests
{
    [Theory]
    [InlineData("Fuel", 0, 1d, false)]
    [InlineData("Fuel", -10, 1d, false)]
    [InlineData("Fuel", 1.001, 1d, false)]
    [InlineData("Fuel", 1, 0d, false)]
    [InlineData("Fuel", 1, -1d, false)]
    [InlineData("Fuel", 1, 0.0001, false)]
    [InlineData("Fuel", 1, 10000.001, false)]
    [InlineData("Fuel", 1000000, 10000d, true)]
    [InlineData("Fuel", 0.01, 0.001, true)]
    [InlineData("Fuel", 1, null, false)]
    [InlineData("Toll", 1, 1d, false)]
    [InlineData("Toll", 1000000.01, null, false)]
    [InlineData("Maintenance", 30, null, true)]
    [InlineData("Other", 1, null, false)]
    public void ValidatesExpenseLimits(string category, double amount, double? liters, bool valid) =>
        Assert.Equal(valid, TripExpense.Validate(category, (decimal)amount, (decimal?)liters) == null);

    [Fact]
    public async Task MigrationPreservesEarlierTripsWithoutInventingMileageOrExpenses()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261226205132_ProtectYardOperations");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Trucks (Id, Plate, Model, DriverName, IsInYard, Status, OdometerKm)
              VALUES (1, 'ABC1234', 'FH', '', 1, 1, 12345);
            INSERT INTO Trips (Id, TruckId, Origin, Destination, DepartedAt, CompletedAt, EstimatedFromHistory)
              VALUES (1, 1, 'CD', 'Santos', '2026-01-01', '2026-01-02', 0);
            """);
        await db.Database.MigrateAsync();
        var trip = await db.Trips.SingleAsync();
        Assert.Equal("Santos", trip.Destination);
        Assert.Null(trip.StartKm);
        Assert.Null(trip.EndKm);
        Assert.Null(trip.DepartureOdometerKm);
        Assert.Equal(12345, (await db.Trucks.SingleAsync()).OdometerKm);
        Assert.False(await db.TripExpenses.AnyAsync());
    }

    [Fact]
    public void RatiosUseMatchingTotalsInsteadOfAveragingTripAverages()
    {
        var summary = CostTotals.Calculate([
            new(100, 50, 5, 0, 20, 2, 0, true),
            new(300, 180, 0, 5, 80, 1, 0, true),
            new(null, 900, 0, 0, 300, 1, 1, false),
            new(100, 0, 0, 0, 0, 1, 0, true)]);
        Assert.Equal(1140, summary.Total);
        Assert.Equal(0.6m, summary.CostPerKm);
        Assert.Equal(4, summary.KmPerLiter);
        Assert.Equal(80, summary.CostPerDelivery);
        Assert.Equal(2, summary.MeasuredTrips);
    }

    [Fact]
    public void MissingDataAndPendingDeliveriesDoNotProduceArtificialRatios()
    {
        var summary = CostTotals.Calculate([new(null, 0, 10, 0, 0, 1, 1, true)]);
        Assert.Null(summary.CostPerDelivery);
        Assert.Null(summary.CostPerKm);
        Assert.Null(summary.KmPerLiter);
    }
}

public class CostTests : ApiTest
{
    private async Task<HttpClient> Login(string role)
    {
        var account = new { username = "segundo", role, password };
        (await client.PostAsJsonAsync("/api/admin/users", account)).EnsureSuccessStatusCode();
        var http = NewClient();
        await Session(http);
        (await http.PostAsJsonAsync("/api/session/login", account)).EnsureSuccessStatusCode();
        await Session(http);
        return http;
    }

    private async Task Move(int id, string type) =>
        (await client.PostAsJsonAsync("/api/movements/" + type, new { truckId = id })).EnsureSuccessStatusCode();

    [Fact]
    public async Task RejectsMissingAndReversedPeriodsAndExcludesTheUpperBoundary()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/costs")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/costs?from=2026-01-02&until=2026-01-01")).StatusCode);
        var truck = await RegisterVehicle("ABC1234", await AddDriver());
        await PlanTrip(truck, "Santos");
        await Move(truck, "exit");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var departure = (await db.Trips.SingleAsync()).DepartedAt!.Value;
        var report = await client.GetFromJsonAsync<JsonElement>($"/api/costs?from={departure.AddDays(-1):O}Z&until={departure:O}Z");
        Assert.Empty(report.GetProperty("trips").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/costs/999")).StatusCode);
    }

    [Fact]
    public async Task ConcurrentRetriesAndAnotherAccountCannotDuplicateAReceipt()
    {
        using var other = await Login(Roles.Operator);
        var truck = await RegisterVehicle("ABC1234", await AddDriver());
        var trip = await PlanTrip(truck, "Santos");
        await Move(truck, "exit");
        var path = $"/api/costs/{trip.Id}/expenses";
        var fuel = new ExpenseRequest(truck, Guid.NewGuid(), "Fuel", " Posto   Sul 123 ", 175.10m, 31.567m);
        var replies = await Task.WhenAll(client.PostAsJsonAsync(path, fuel), other.PostAsJsonAsync(path, fuel));
        Assert.All(replies, r => r.EnsureSuccessStatusCode());
        Assert.Equal(await replies[0].Content.ReadAsStringAsync(), await replies[1].Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path, fuel with { Amount = 30 })).StatusCode);
        var copy = fuel with { Receipt = "posto sul 123", OperationId = Guid.NewGuid() };
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsJsonAsync(path, copy)).StatusCode);
        var toll = new ExpenseRequest(truck, Guid.NewGuid(), "Toll", "Via 10", 10.05m, null);
        replies = await Task.WhenAll(client.PostAsJsonAsync(path, toll),
            other.PostAsJsonAsync(path, toll with { OperationId = Guid.NewGuid() }));
        Assert.Single(replies, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(replies, r => r.IsSuccessStatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(2, await db.TripExpenses.CountAsync());
        Assert.Equal(2, await db.AuditEvents.CountAsync(a => a.TripId == trip.Id && a.Action == "Despesa registrada"));
    }

    [Fact]
    public async Task EnforcesTripStateVehicleAndReadOnlyAccess()
    {
        using var manager = await Login(Roles.Manager);
        var truck = await RegisterVehicle("ABC1234", await AddDriver());
        var trip = await PlanTrip(truck, "Santos");
        var path = $"/api/costs/{trip.Id}";
        var fuel = new ExpenseRequest(truck, Guid.NewGuid(), "Fuel", "Sul 123", 200, 40);
        var distance = new DistanceRequest(truck, 0, 100);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path + "/expenses", fuel)).StatusCode);
        await Move(truck, "exit");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(path + "/distance", distance)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path + "/expenses", fuel with { TruckId = truck + 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path + "/expenses", fuel with { OperationId = Guid.Empty })).StatusCode);
        await Move(truck, "entry");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync(path + "/expenses", fuel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync(path + "/distance", distance)).StatusCode);
        (await manager.GetAsync(path)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task BackfilledDistanceCannotOverlapAnotherTripOrRollBackTheOdometer()
    {
        var id = await RegisterVehicle("ABC1234", await AddDriver());
        var older = await PlanTrip(id, "Santos");
        await Move(id, "exit");
        await Move(id, "entry");
        var recent = await PlanTrip(id, "Jundiaí");
        await Move(id, "exit");
        await Move(id, "entry");
        var current = $"/api/costs/{recent.Id}/distance";
        var past = $"/api/costs/{older.Id}/distance";
        (await client.PutAsJsonAsync(current, new DistanceRequest(id, 300, 500))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(past, new DistanceRequest(id, 200, 301))).StatusCode);
        (await client.PutAsJsonAsync(past, new DistanceRequest(id, 200, 300))).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(500, (await db.Trucks.SingleAsync()).OdometerKm);
    }

    [Fact]
    public async Task DistancesStayOrderedAndReportsReconcileWithExpenses()
    {
        var truck = await RegisterVehicle("ABC1234", await AddDriver());
        var trip = await PlanTrip(truck, "Santos");
        await Move(truck, "exit");
        await Move(truck, "entry");
        var path = $"/api/costs/{trip.Id}";
        var fuel = new ExpenseRequest(truck, Guid.NewGuid(), "Fuel", "Sul 123", 200.01m, 40);
        (await client.PostAsJsonAsync(path + "/expenses", fuel)).EnsureSuccessStatusCode();
        var distance = new DistanceRequest(truck, 100, 300);
        foreach (var invalid in new[] { distance with { StartKm = -1 }, distance with { EndKm = 100 },
            distance with { StartKm = null }, distance with { EndKm = 50 } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path + "/distance", invalid)).StatusCode);
        for (var i = 0; i < 2; i++)
            (await client.PutAsJsonAsync(path + "/distance", distance)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(path + "/distance", distance with { EndKm = 305 })).StatusCode);
        var next = await PlanTrip(truck, "SANTOS");
        await Move(truck, "exit");
        await Move(truck, "entry");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/costs/{next.Id}/distance", distance)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/costs/{next.Id}/expenses", fuel with { OperationId = Guid.NewGuid() })).StatusCode);
        var detail = await client.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(5, detail.GetProperty("totals").GetProperty("kmPerLiter").GetDecimal());
        Assert.Single(detail.GetProperty("expenses").EnumerateArray());
        var report = await client.GetFromJsonAsync<JsonElement>($"/api/costs?from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}&until={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}");
        Assert.Equal(2, report.GetProperty("trips").GetArrayLength());
        Assert.Equal(200.01m, report.GetProperty("totals").GetProperty("total").GetDecimal());
        Assert.Equal(200, report.GetProperty("vehicles")[0].GetProperty("totals").GetProperty("distanceKm").GetInt32());
        Assert.Single(report.GetProperty("routes").EnumerateArray());
    }
}
