using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TruckYard.Data;
using TruckYard.Models;

namespace TruckYard.Tests;

public class DispatchReportTests
{
    private static readonly DateTime From = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void PendingAndPartialDeliveriesAreDistinctFromRefusalsAndReturns()
    {
        var counts = DeliveryCounts.Count(["Delivered", "Delivered", "Partial", "Refused", "Returned", null]);
        Assert.Equal(new DeliveryCounts(2, 1, 1, 1, 1), counts);
        Assert.Equal(33.3m, counts.DeliveredPercent);
        Assert.Equal(16.7m, counts.RefusedPercent);
        Assert.Equal(16.7m, counts.ReturnedPercent);
        Assert.Null(DeliveryCounts.Count([]).DeliveredPercent);
    }

    private static AppDbContext Database() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:").Options);

    [Fact]
    public async Task WeightsOccupancyByMeasuredCapacityAndIncludesEmptyExits()
    {
        await using var db = Database();
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var truck = new Truck { Plate = "ABC" };
        db.Add(truck);
        await db.SaveChangesAsync();

        Movement Exit(int hour, decimal? kg, decimal? capacity) => new()
        {
            Type = MovementType.Exit, TruckId = truck.Id, Timestamp = From.AddHours(hour),
            LoadedKg = kg, CapacityKg = capacity
        };
        db.Movements.AddRange(Exit(-1, 1, 1), Exit(0, 100, 100), Exit(1, 0, 900),
            Exit(2, null, null), Exit(3, 0, null), Exit(4, 500, 500));
        await db.SaveChangesAsync();
        var report = await OperationsReport.ReadAsync(db, From, From.AddHours(4));
        Assert.Equal(4, report.Total.Exits);
        Assert.Equal(2, report.Dispatch.MeasuredExits);
        Assert.Equal(10m, report.Dispatch.OccupancyPercent);
        Assert.Equal(new decimal?[] { null, null, 0, 100 }, report.Dispatch.Departures.Select(d => d.OccupancyPercent));
        var empty = await OperationsReport.ReadAsync(db, From.AddHours(2), From.AddHours(3));
        Assert.Null(empty.Dispatch.OccupancyPercent);
        Assert.Null(empty.Dispatch.Deliveries.DeliveredPercent);
    }

    [Fact]
    public async Task CountsCurrentOutcomesByDepartureEvenWhenRecordedAfterTheReportPeriod()
    {
        await using var db = Database();
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var truck = new Truck { Plate = "ABC" };
        db.Add(truck);
        await db.SaveChangesAsync();
        async Task AddTrip(int hour, params string?[] outcomes)
        {
            var departure = From.AddHours(hour);
            var trip = new Trip { TruckId = truck.Id, DepartedAt = departure, CompletedAt = departure.AddMinutes(30) };
            db.Trips.Add(trip);
            await db.SaveChangesAsync();
            db.Movements.Add(new Movement { TruckId = truck.Id, TripId = trip.Id, Type = MovementType.Exit,
                Timestamp = departure, CapacityKg = 100, LoadedKg = outcomes.Length * 10 });
            foreach (var outcome in outcomes)
            {
                var cargo = new Cargo { TruckId = truck.Id, TripId = trip.Id, WeightKg = 10 };
                if (outcome != null)
                {
                    var kg = outcome switch { "Delivered" => 10, "Partial" => 4, _ => 0 };
                    Assert.Null(cargo.RecordDelivery(outcome, kg, "Conferência", From.AddDays(2)));
                }
                db.Cargos.Add(cargo);
            }
            await db.SaveChangesAsync();
        }

        await AddTrip(0, "Delivered", "Partial", "Refused");
        await AddTrip(1, "Returned", null);
        await AddTrip(2, "Delivered");
        var report = await OperationsReport.ReadAsync(db, From, From.AddHours(2));
        Assert.Equal(new DeliveryCounts(1, 1, 1, 1, 1), report.Dispatch.Deliveries);
        Assert.Equal(25m, report.Dispatch.OccupancyPercent);
        Assert.Equal(new[] { 2, 3 }, report.Dispatch.Departures.Select(d => d.Deliveries.Total));
    }

    [Fact]
    public async Task MigrationOnlyLinksUnambiguousExitsWithoutGuessingCapacityOrDriverIdentity()
    {
        await using var db = Database();
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261226021001_TrackDeliveries");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Trucks (Id, Plate, Model, DriverName, IsInYard, Status, CapacityKg)
            VALUES (1, 'ABC', '', 'Atual', 1, 1, '500');
            INSERT INTO Trips (TruckId, Origin, Destination, DriverAtDeparture, DepartedAt, CompletedAt, EstimatedFromHistory)
            VALUES (1, 'A', 'B', 'Anterior', {From}, {From.AddHours(1)}, 0),
                   (1, 'B', 'A', 'Outro', {From.AddHours(2)}, {From.AddHours(3)}, 0);
            INSERT INTO Movements (TruckId, Type, Timestamp) VALUES
                (1, 1, {From}), (1, 1, {From.AddHours(2)}), (1, 1, {From.AddHours(2)});
            """);
        await db.Database.MigrateAsync();
        var report = await OperationsReport.ReadAsync(db, From, From.AddDays(1));
        var trip = Assert.Single(report.Dispatch.Departures, d => d.TripId.HasValue);
        Assert.Equal("Anterior", trip.DriverName);
        Assert.Null(trip.DriverId);
        Assert.Null(report.Dispatch.OccupancyPercent);
    }
}

public class DispatchReportApiTests : ApiTest
{
    [Fact]
    public async Task ExitsPreserveDriverPlateAndWeightsAndCountOnlyTripDeliveries()
    {
        var driver = await AddDriver();
        var truckId = await RegisterVehicle("ABC", driver, 100);
        async Task Load(int tripId, int weightKg)
        {
            var cargo = new { truckId, description = "Caixa", weightKg, expectedTripId = tripId, operationId = Guid.NewGuid() };
            (await client.PostAsJsonAsync("/api/cargo", cargo)).EnsureSuccessStatusCode();
        }
        await Load(0, 10);
        var trip = await PlanTrip(truckId, "Recife");
        await Load(trip.Id, 40);
        (await client.PutAsJsonAsync($"/api/trucks/{truckId}", await TruckCommand(truckId, new { status = "InTransit" }))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(truckId))).EnsureSuccessStatusCode();
        var other = await AddDriver();
        var edit = new { plate = "DEF", capacityKg = 200, driverId = other };
        (await client.PutAsJsonAsync($"/api/trucks/{truckId}", await TruckCommand(truckId, edit))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(truckId))).EnsureSuccessStatusCode();

        var today = DateTime.UtcNow.Date;
        var report = await client.GetFromJsonAsync<OperationsReport>(
            $"/api/dashboard/report?from={today.AddDays(-1):O}&until={today.AddDays(1):O}");
        var dispatch = report!.Dispatch;
        Assert.Equal(16.7m, dispatch.OccupancyPercent);
        Assert.Equal(1, dispatch.Deliveries.Total);
        Assert.Equal(1, dispatch.Deliveries.Pending);
        var earlier = Assert.Single(dispatch.Departures, d => d.TripId == trip.Id);
        Assert.Equal("ABC", earlier.Plate);
        Assert.Equal(driver, earlier.DriverId);
        Assert.Equal(50m, earlier.OccupancyPercent);
        Assert.NotNull(earlier.CompletedAt);
        var latest = Assert.Single(dispatch.Departures, d => d.TripId == null);
        Assert.Equal(other, latest.DriverId);
        Assert.Equal("DEF", latest.Plate);
        Assert.Equal(0m, latest.OccupancyPercent);
        Assert.Equal(0, latest.Deliveries.Total);
    }
}
