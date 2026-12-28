using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Security;

namespace TruckYard.Tests;

public class InsightRulesTests
{
    private static HistoricalTrip Trip(int day) =>
        new(day, 1, "ABC1234", 1, "Ana", "Campinas", "Santos",
            new DateTime(2026, 1, day, 8, 0, 0), new DateTime(2026, 1, day, 18, 0, 0),
            null, 200, 50, 100, 90);

    [Fact]
    public void MedianRequiresThreeReadingsAndUsesAtMostTenRecentValues()
    {
        Assert.Null(Sample.Recent([100, 200]).Median);
        Assert.Equal(100, Sample.Recent([50, 100, 100000]).Median);
        Assert.Equal(new Sample(10, 5.5m), Sample.Recent([1, 10, 2, 9, 3, 8, 4, 7, 5, 6, 500]));
    }

    [Fact]
    public void OnlyStrictIncreasesOverThresholdTriggerAlerts()
    {
        var sample = new Sample(3, 100);
        Assert.Null(Deviation.Check(130, sample, TravelAlert.ExpenseThreshold));
        Assert.Null(Deviation.Check(120, sample, TravelAlert.ConsumptionThreshold));
        Assert.Equal(30.01m, Deviation.Check(130.01m, sample, TravelAlert.ExpenseThreshold)!.ChangePercent);
        Assert.Null(Deviation.Check(9000, new Sample(2, null), 30));
    }

    [Fact]
    public void AlertsUseEarlierReturnsAndSeparateFuelByTruckAndRoute()
    {
        var trips = new[] { Trip(1), Trip(2), Trip(3), Trip(4) with { Return = Trip(6).Return, Costs = 120 },
            Trip(5) with { Costs = 132, Liters = 61 }, Trip(7) with { TruckId = 2, Liters = 200 },
            Trip(8) with { Origin = "Santos", Destination = "Campinas", Costs = 900, Liters = 900 },
            Trip(9) with { DistanceKm = null, Liters = 1000 } };
        var alert = Assert.Single(TravelAlert.Compare(trips.Reverse()));
        Assert.Equal(5, alert.TripId);
        Assert.Equal(new Deviation(132, 100, 3, 32), alert.Expense);
        Assert.Equal(new Deviation(30.5m, 25, 3, 22), alert.Consumption);
    }

    [Fact]
    public void RecurringLossAndRankingIgnoreUnpricedTripsAndMissingCosts()
    {
        var report = OperationalInsights.Calculate([Trip(1), Trip(2), Trip(3) with { Freight = 110, Destination = " santos " },
            Trip(4) with { Freight = null, Costs = 1000 }, Trip(5) with { Costs = 0, Freight = 10000 },
            Trip(6) with { TruckId = 2, Destination = "Curitiba", Freight = 150 }]);
        var route = report.Routes.First();
        Assert.True(route.RecurringLoss);
        Assert.Equal(2, route.Losses);
        Assert.Equal(new Sample(4, 100), route.Estimate);
        Assert.Equal(2, report.Vehicles.First().TruckId);
        Assert.Equal(-10, report.Vehicles.Last().Profit);
        Assert.Equal(-3.45m, report.Vehicles.Last().Margin);
        Assert.False(OperationalInsights.Calculate([Trip(1), Trip(2)]).Routes.Single().RecurringLoss);
        Assert.False(OperationalInsights.Calculate([Trip(1), Trip(2), Trip(3) with { Freight = 101 },
            Trip(4) with { Freight = 100 }]).Routes.Single().RecurringLoss);
    }

    [Fact]
    public void DriverPerformanceSeparatesNamesakesAndTripsWithoutDeadline()
    {
        var report = OperationalInsights.Calculate([Trip(1) with { Deadline = Trip(1).Return },
            Trip(2) with { Deadline = Trip(2).Return.AddMinutes(-1) }, Trip(3) with { DistanceKm = null },
            Trip(4) with { DriverId = 2 }, Trip(5) with { DriverId = null }]);
        Assert.Equal(1, report.WithoutDriver);
        Assert.Equal(2, report.Drivers.Count);
        Assert.Equal(new DriverResult(1, "Ana", 3, 400, 2, 1, 2), report.Drivers.First());
        Assert.Equal(0, report.Drivers.Last().Scheduled);
    }

    [Fact]
    public void RecommendationsRequireCapacityDriverAndMaintenanceHeadroom()
    {
        var today = new DateOnly(2026, 1, 1);
        Truck Vehicle(int id, int next = 2000, decimal capacity = 1000, TruckStatus status = TruckStatus.InYard) =>
            new() { Id = id, IsInYard = true, Status = status, CapacityKg = capacity, OdometerKm = 1000,
                NextServiceKm = next, Driver = new Driver { LicenseExpiresOn = today } };
        var expired = Vehicle(6);
        expired.Driver!.LicenseExpiresOn = today.AddDays(-1);
        var unknown = Vehicle(7);
        unknown.NextServiceKm = null;
        var noDriver = Vehicle(8);
        noDriver.Driver = null;
        var matches = TruckSuggestion.Rank([Vehicle(1), Vehicle(2, 1200), Vehicle(3, 1000), Vehicle(4, capacity: 999.99m),
            Vehicle(5, status: TruckStatus.Loading), expired, unknown, noDriver, Vehicle(9, status: TruckStatus.Maintenance)],
            [], 1000, 200, today);
        Assert.Equal(1, Assert.Single(matches).TruckId);
    }

    [Fact]
    public void RecommendationsPreferCurrentServiceThenLowerTypicalCost()
    {
        Truck Vehicle(int id, int next = 2000) => new()
        {
            Id = id, IsInYard = true, Status = TruckStatus.InYard, CapacityKg = 1100, OdometerKm = 1000,
            NextServiceKm = next, Driver = new Driver { LicenseExpiresOn = Driver.Today }
        };
        var trips = Enumerable.Range(1, 3).SelectMany(i => new[] { Trip(i),
            Trip(i) with { TruckId = 2, Costs = 80 }, Trip(i) with { TruckId = 3, Costs = 20 } }).ToList();
        var result = TruckSuggestion.Rank([Vehicle(1), Vehicle(2), Vehicle(3, 1450), Vehicle(4)], trips, 1000, 200, Driver.Today);
        Assert.Equal(new[] { 2, 1, 4 }, result.Select(t => t.TruckId));
        Assert.Null(result.Last().Costs.Median);
    }
}

public class InsightsTests : ApiTest
{
    [Fact]
    public async Task SuggestionsRespectOpenTripsAndRecheckAvailableVehicles()
    {
        const string path = "/api/insights/suggestions?weightKg=";
        using var anonymous = NewClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/insights")).StatusCode);
        foreach (var weight in new[] { "0", "-1", "0.001", "1000000.01" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path + weight)).StatusCode);

        var truck = await RegisterVehicle("ABC1234", await AddDriver());
        using var manager = await Login(Roles.Manager);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var t = (await db.Trucks.FindAsync(truck))!;
            t.OdometerKm = 100;
            t.NextServiceKm = 1500;
            await db.SaveChangesAsync();
        }
        var data = await manager.GetFromJsonAsync<JsonElement>(path + "1000");
        Assert.Equal(truck, data.GetProperty("matches")[0].GetProperty("truckId").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path + "1000&tripId=999")).StatusCode);
        await PlanTrip(truck, "Santos");
        data = await manager.GetFromJsonAsync<JsonElement>(path + "1000");
        Assert.Empty(data.GetProperty("matches").EnumerateArray());
    }

    [Fact]
    public async Task MissingExitDoesNotAttributeHistoryToTheCurrentDriverAndUnreleasedLoadBlocksSuggestions()
    {
        var truck = await RegisterVehicle("ABC1234", await AddDriver());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var t = (await db.Trucks.FindAsync(truck))!;
        t.OdometerKm = 100;
        t.NextServiceKm = 1500;
        db.Trips.Add(new Trip { TruckId = truck, Origin = "Campinas", Destination = "Santos",
            DepartedAt = DateTime.UtcNow.AddDays(-3), CompletedAt = DateTime.UtcNow.AddDays(-2) });
        db.Cargos.Add(new Cargo { TruckId = truck, Description = "Caixas", WeightKg = 100 });
        await db.SaveChangesAsync();
        var report = await client.GetFromJsonAsync<OperationalInsights>("/api/insights");
        Assert.Equal(1, report!.WithoutDriver);
        Assert.Empty(report.Drivers);
        Assert.Empty(report.Vehicles);
        var data = await client.GetFromJsonAsync<JsonElement>("/api/insights/suggestions?weightKg=1");
        Assert.Empty(data.GetProperty("matches").EnumerateArray());
    }

    [Fact]
    public async Task ReportUsesRecordedDriverAndActiveCostsAndSkipsIncompleteOrOldTrips()
    {
        var driver = await AddDriver();
        var truck = await RegisterVehicle("ABC1234", driver);
        var now = DateTime.UtcNow;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var t = (await db.Trucks.FindAsync(truck))!;
            t.OdometerKm = 100;
            t.NextServiceKm = 1500;
            for (int i = 1; i <= 5; i++)
            {
                var departure = now.AddDays(i == 5 ? -400 : i - 10);
                db.Trips.Add(new Trip { Id = i, TruckId = truck, Origin = "Campinas", Destination = "Santos",
                    DepartedAt = departure, CompletedAt = departure.AddHours(2), StartKm = 10, EndKm = 110,
                    ExpectedReturnAt = departure.AddHours(3), EstimatedFromHistory = i != 1 });
                db.Movements.Add(new Movement { TripId = i, TruckId = truck, Type = MovementType.Exit,
                    DriverId = driver, DriverName = "Ana na saída", Plate = "XYZ1234", Timestamp = departure });
                db.TripExpenses.Add(new TripExpense { TripId = i, OperationId = Guid.NewGuid(), Category = "Fuel",
                    Receipt = "POSTO " + i, Amount = i == 4 ? 200 : 100, Liters = i == 4 ? 50 : 20, RecordedAt = departure });
                db.Freights.Add(new Freight { TripId = i, Amount = 90, Customer = "Loja", DueDate = Driver.Today });
            }
            db.TripExpenses.Add(new TripExpense { TripId = 1, OperationId = Guid.NewGuid(), Category = "Toll",
                Receipt = "VIA", Amount = 900, RecordedAt = now, ReversedAt = now });
            await db.SaveChangesAsync();
        }
        var report = await client.GetFromJsonAsync<OperationalInsights>("/api/insights");
        Assert.Equal(4, report!.Trips);
        Assert.True(Assert.Single(report.Routes).RecurringLoss);
        Assert.Equal(-140, Assert.Single(report.Vehicles).Profit);
        Assert.Equal("XYZ1234", Assert.Single(report.Alerts).Plate);
        Assert.Equal("Ana na saída", Assert.Single(report.Drivers).Name);
        Assert.Equal(1, report.Drivers.Single().Scheduled);
        var result = await client.GetFromJsonAsync<JsonElement>("/api/insights/suggestions?weightKg=250&tripId=2");
        Assert.Equal(100, result.GetProperty("distance").GetProperty("median").GetDecimal());
        Assert.Equal(4, result.GetProperty("matches")[0].GetProperty("routeTrips").GetInt32());
        await PlanTrip(truck, "Curitiba");
        report = await client.GetFromJsonAsync<OperationalInsights>("/api/insights");
        Assert.Equal(4, report!.Trips);
    }
}
