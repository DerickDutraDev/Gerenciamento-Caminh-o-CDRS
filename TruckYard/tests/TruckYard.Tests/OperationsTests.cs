using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Dtos;
using TruckYard.Services;

namespace TruckYard.Tests;

public class OperationsTests
{
    private static readonly DateTime Start = new(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void LoadingIntervalsSurviveEditsAndStopAtDeparture()
    {
        var truck = new Truck();
        truck.RegisterMovement(MovementType.Entry, Start, null, null);
        truck.ChangeStatus(TruckStatus.Loading, null, Start.AddMinutes(5), null);
        truck.ChangeStatus(TruckStatus.Loading, null, Start.AddMinutes(10), null);
        truck.ChangeStatus(TruckStatus.InYard, null, Start.AddMinutes(25), null);
        truck.ChangeStatus(TruckStatus.Loading, null, Start.AddMinutes(35), null);
        truck.ChangeStatus(TruckStatus.InTransit, null, Start.AddHours(1), null);
        Assert.Equal(new double?[] { 60, 20, 25 },
            truck.Intervals.Select(i => (i.EndedAt - i.StartedAt)?.TotalMinutes));
        truck.RegisterMovement(MovementType.Entry, Start.AddHours(3), null, null);
        Assert.Equal(ActivityKind.Yard, Assert.Single(truck.Intervals, i => i.EndedAt == null).Kind);
    }

    [Theory]
    [InlineData(30, 20, 600, 30)]
    [InlineData(10, 20, 0, 15)]
    public void ForecastUsesMedianOfPositiveDurations(int a, int b, int c, int expected)
    {
        var trip = new Trip { DepartedAt = Start };
        trip.EstimateReturn([TimeSpan.FromMinutes(a), TimeSpan.FromMinutes(b), TimeSpan.FromMinutes(c)]);
        Assert.Equal(Start.AddMinutes(expected), trip.ExpectedReturnAt);
        Assert.True(trip.EstimatedFromHistory);
    }

    [Fact]
    public void ForecastPreservesManualTimeAndDoesNotInventHistory()
    {
        var trip = new Trip { DepartedAt = Start };
        trip.EstimateReturn([]);
        Assert.Null(trip.ExpectedReturnAt);
        trip.ExpectedReturnAt = Start.AddHours(5);
        trip.EstimateReturn([TimeSpan.FromHours(2)]);
        Assert.Equal(Start.AddHours(5), trip.ExpectedReturnAt);
        Assert.False(trip.EstimatedFromHistory);
    }

    private static AppDbContext Database() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:").Options);

    [Fact]
    public async Task DepartureUsesOnlyMatchingRoutesWithRecordedExits()
    {
        await using var db = Database();
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var truck = new Truck { Plate = "ABC", IsInYard = true, Driver = new Driver { Name = "Ana", LicenseExpiresOn = Driver.Today } };
        db.Add(truck);
        await db.SaveChangesAsync();
        var first = new Trip { TruckId = truck.Id, Origin = "A", Destination = "B",
            DepartedAt = Start, CompletedAt = Start.AddHours(3) };
        var other = new Trip { TruckId = truck.Id, Origin = "B", Destination = "A",
            DepartedAt = Start.AddHours(5), CompletedAt = Start.AddHours(6) };
        var unverified = new Trip { TruckId = truck.Id, Origin = "A", Destination = "B",
            DepartedAt = Start.AddHours(8), CompletedAt = Start.AddHours(9) };
        var current = new Trip { TruckId = truck.Id, Origin = "A", Destination = "B" };
        db.Trips.AddRange(first, other, unverified, current);
        db.Movements.AddRange(new Movement { TruckId = truck.Id, Type = MovementType.Exit, Timestamp = Start },
            new Movement { TruckId = truck.Id, Type = MovementType.Exit, Timestamp = Start.AddHours(5) });
        await db.SaveChangesAsync();
        var exit = await new MovementService(db).Register(MovementRequest.For(truck, current.Id), MovementType.Exit);
        Assert.Null(exit.Failure);
        db.ChangeTracker.Clear();
        var trip = await db.OpenTripsFor(truck.Id).SingleAsync();
        Assert.True(trip.EstimatedFromHistory);
        Assert.Equal(exit.Value!.Timestamp.AddHours(3), trip.ExpectedReturnAt);
    }

    [Fact]
    public async Task MigrationUsesRecordedEntriesAndExitsOnly()
    {
        await using var db = Database();
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261223235900_ReconcileYardPresence");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Trucks (Id, Plate, Model, DriverName, IsInYard, Status)
            VALUES (1, 'TEST', '', '', 1, 2);
            INSERT INTO Movements (TruckId, Type, Timestamp) VALUES
                (1, 0, {Start}), (1, 1, {Start.AddHours(1)}), (1, 0, {Start.AddHours(2)});
            """);
        await db.Database.MigrateAsync();
        var intervals = await db.Intervals.OrderBy(i => i.StartedAt).ToListAsync();
        Assert.Equal(2, intervals.Count);
        Assert.Equal(Start.AddHours(1), intervals[0].EndedAt);
        Assert.Equal(Start.AddHours(2), intervals[1].StartedAt);
        Assert.Null(intervals[1].EndedAt);
        Assert.All(intervals, i => Assert.Equal(ActivityKind.Yard, i.Kind));
    }

    [Fact]
    public async Task ReportCountsCompletionsInHalfOpenRangeAndWeightsEachIntervalEqually()
    {
        await using var db = Database();
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var first = new Truck { Plate = "A" };
        var second = new Truck { Plate = "B" };
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        db.Movements.Add(first.RegisterMovement(MovementType.Entry, Start.AddHours(-1), null, null)!);
        first.ChangeStatus(TruckStatus.Loading, null, Start.AddMinutes(-5), null);
        first.ChangeStatus(TruckStatus.InYard, null, Start, null);
        first.ChangeStatus(TruckStatus.Loading, null, Start.AddMinutes(5), null);
        db.Movements.Add(first.RegisterMovement(MovementType.Exit, Start.AddMinutes(15), null, null)!);
        db.Movements.Add(second.RegisterMovement(MovementType.Entry, Start, null, null)!);
        second.ChangeStatus(TruckStatus.Loading, null, Start, null);
        second.ChangeStatus(TruckStatus.InYard, null, Start.AddMinutes(30), null);
        db.Movements.Add(second.RegisterMovement(MovementType.Exit, Start.AddHours(1), null, null)!);
        db.Trips.AddRange(new Trip { TruckId = first.Id, ExpectedReturnAt = Start, CompletedAt = Start.AddSeconds(1) },
            new Trip { TruckId = first.Id, CompletedAt = Start }, new Trip { TruckId = second.Id, CompletedAt = Start.AddHours(1) });
        await db.SaveChangesAsync();
        var report = await OperationsReport.ReadAsync(db, Start, Start.AddHours(1));
        Assert.Equal(new OperationTotals("Total", 1, 1, 1, 4500, 3, 900, 2, 1, 1), report.Total);
        Assert.Equal(2, report.Vehicles.Count());
        Assert.Null(report.Vehicles.Last().AverageYardSeconds);
    }
}

public class OperationsApiTests : ApiTest
{
    [Fact]
    public async Task OpenTripCanBeRescheduledUntilReturn()
    {
        var res = await client.PostAsJsonAsync("/api/trucks", new { plate = "ABC", model = "Volvo", status = "Loading", driverId = await AddDriver() });
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var path = $"/api/trucks/{id}/trips";
        var past = new { origin = "A", destination = "B", expectedReturnAt = DateTime.UtcNow.AddDays(-1) };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path, await Versioned(id, past, planning: true))).StatusCode);
        var plan = await client.PostAsJsonAsync(path, await Versioned(id, new { origin = "A", destination = "B" }, planning: true));
        var trip = await plan.Content.ReadFromJsonAsync<Trip>();
        var url = $"{path}/{trip!.Id}/forecast";
        var forecast = new { expectedReturnAt = DateTime.UtcNow.AddHours(3), expectedVersion = trip.Version };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, past)).StatusCode);
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id))).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(url, forecast with { expectedVersion = await TripVersion(id, trip.Id) })).EnsureSuccessStatusCode();
        var fleet = await client.GetFromJsonAsync<JsonElement[]>("/api/trucks/overview");
        var row = Assert.Single(fleet!);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("loadingSince").ValueKind);
        Assert.Equal(forecast.expectedReturnAt, row.GetProperty("trip").GetProperty("expectedReturnAt").GetDateTime());
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, forecast)).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?from=2026-10-03&until=2026-10-02")]
    [InlineData("?from=2026-10-03&until=2026-10-03")]
    public async Task RequiresOrderedReportDates(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/dashboard/report" + query)).StatusCode);
}
