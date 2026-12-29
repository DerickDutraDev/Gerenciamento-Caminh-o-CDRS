using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;

namespace TruckYard.Tests;

public class DispatchTests : ApiTest
{
    [Fact]
    public async Task EquivalentPlatesCannotCreateOrOverwriteAnotherTruck()
    {
        var first = await RegisterVehicle(" abc-1234 ");
        var second = await RegisterVehicle("DEF5678");
        var duplicate = new { plate = "aBc 1234", model = "Volvo", status = "InYard" };
        var create = await client.PostAsJsonAsync("/api/trucks", duplicate);
        var edit = await client.PutAsJsonAsync($"/api/trucks/{second}", await TruckCommand(second, duplicate));
        Assert.Equal(HttpStatusCode.Conflict, create.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);

        var fleet = await client.GetFromJsonAsync<TruckDto[]>("/api/trucks");
        Assert.Equal(2, fleet!.Length);
        Assert.Equal("ABC-1234", fleet.Single(t => t.Id == first).Plate);
        Assert.Equal("DEF5678", fleet.Single(t => t.Id == second).Plate);
    }

    [Fact]
    public async Task InvalidPlateIsRejectedOnCreateAndEdit()
    {
        var id = await RegisterVehicle("ABC1234");
        var invalid = new { plate = "- -", model = "Volvo", status = "InYard" };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/trucks", invalid)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/trucks/{id}", await TruckCommand(id, invalid))).StatusCode);
        Assert.Equal("ABC1234", Assert.Single((await client.GetFromJsonAsync<TruckDto[]>("/api/trucks"))!).Plate);
    }

    [Fact]
    public async Task CompetingDestinationsProduceOneOpenTripAndOneConflict()
    {
        var id = await RegisterVehicle("ABC1234", await AddDriver());
        var url = $"/api/trucks/{id}/trips";
        var santos = await Versioned(id, new { origin = "CD", destination = "Santos" }, planning: true);
        var itu = await Versioned(id, new { origin = "CD", destination = "Itu" }, planning: true);
        var results = await Task.WhenAll(client.PostAsJsonAsync(url, santos), client.PostAsJsonAsync(url, itu));

        var accepted = Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        var winner = (await accepted.Content.ReadFromJsonAsync<Trip>())!;
        var dispatch = new { truckId = id, expectedTripId = winner.Id };
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id, dispatch))).EnsureSuccessStatusCode();

        var another = await client.PostAsJsonAsync(url, await Versioned(id, new { origin = "CD", destination = "Osasco" }, planning: true));
        Assert.Equal(HttpStatusCode.Conflict, another.StatusCode);
        var saved = Assert.Single((await client.GetFromJsonAsync<Trip[]>(url))!);
        Assert.Equal(winner.Id, saved.Id);
        Assert.Equal(winner.Destination, saved.Destination);
        Assert.NotNull(saved.DepartedAt);
        Assert.Null(saved.CompletedAt);
    }

    [Fact]
    public async Task AStaleStatusUpdateCannotDispatchTheReplacementTrip()
    {
        var id = await RegisterVehicle("ABC1234", await AddDriver());
        var url = $"/api/trucks/{id}";
        var original = await PlanTrip(id, "Santos");
        var plate = new { plate = "XYZ9876" };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, await TruckCommand(id, plate))).StatusCode);
        var cancel = await client.PostAsJsonAsync($"{url}/trips/{original.Id}/cancel", new { reason = "Mudança de rota", expectedVersion = original.Version });
        cancel.EnsureSuccessStatusCode();
        var replacement = await PlanTrip(id, "Itu");
        var stale = new { status = "InTransit", expectedTripId = original.Id };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, await TruckCommand(id, stale))).StatusCode);

        var truck = (await client.GetFromJsonAsync<TruckDto>(url))!;
        Assert.True(truck.IsInYard);
        Assert.Empty(truck.Movements);
        Assert.Equal("ABC1234", truck.Plate);
        var trips = await client.GetFromJsonAsync<Trip[]>(url + "/trips");
        Assert.Null(trips!.Single(t => t.Id == replacement.Id).DepartedAt);

        var movement = new { truckId = id, expectedTripId = replacement.Id };
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id, movement))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, await TruckCommand(id, plate))).StatusCode);
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id, movement))).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(url, await TruckCommand(id, plate))).EnsureSuccessStatusCode();
    }
}

public class FleetConstraintTests
{
    [Fact]
    public async Task MigrationProtectsLegacyPlatesAndOpenTripsEvenOutsideTheApi()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261224055311_ManageFleet");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Trucks (Id, Plate, Model, DriverName, IsInYard, Status)
            VALUES (7, ' abc-1234 ', 'Volvo FH', '', 1, 2);
            INSERT INTO Trips (TruckId, Origin, Destination) VALUES (7, 'CD', 'Santos');
            """);
        await db.Database.MigrateAsync();
        Assert.Equal(" abc-1234 ", (await db.Trucks.SingleAsync()).Plate);

        db.Trucks.Add(new Truck { Plate = "ABC1234" });
        await AssertUniqueConstraint(db);
        db.Trips.Add(new Trip { TruckId = 7, Origin = "CD", Destination = "Itu" });
        await AssertUniqueConstraint(db);
        Assert.Equal("Santos", (await db.Trips.SingleAsync()).Destination);
    }

    [Fact]
    public async Task MigrationStopsWithoutMergingLegacyTrucksThatShareAPlate()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261224055311_ManageFleet");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Trucks (Id, Plate, Model, DriverName, IsInYard, Status)
            VALUES (7, 'abc-1234', '', '', 1, 2), (8, 'ABC1234', '', '', 1, 2);
            INSERT INTO Trips (TruckId, Origin, Destination) VALUES (7, 'CD', 'Santos'), (8, 'CD', 'Itu');
            """);

        var error = await Assert.ThrowsAsync<SqliteException>(() => db.Database.MigrateAsync());
        Assert.Equal(2067, error.SqliteExtendedErrorCode);
        Assert.Equal(new[] { "abc-1234", "ABC1234" }, await db.Trucks.OrderBy(t => t.Id).Select(t => t.Plate).ToArrayAsync());
        Assert.Equal(new[] { 7, 8 }, await db.Trips.OrderBy(t => t.TruckId).Select(t => t.TruckId).ToArrayAsync());
    }

    private static async Task AssertUniqueConstraint(AppDbContext db)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(2067, Assert.IsType<SqliteException>(error.InnerException).SqliteExtendedErrorCode);
        db.ChangeTracker.Clear();
    }
}
