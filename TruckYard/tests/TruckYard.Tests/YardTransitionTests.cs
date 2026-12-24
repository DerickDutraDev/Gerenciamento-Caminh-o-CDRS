using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TruckYard.Controllers;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;

namespace TruckYard.Tests;

public class YardTransitionTests : ApiTest
{
    [Fact]
    public async Task ChangingLoadingToTransitRegistersOneDepartureEvenWithAnOutdatedPresenceFlag()
    {
        var create = await client.PostAsJsonAsync("/api/trucks", new { plate = "ABC1234", status = "Loading" });
        create.EnsureSuccessStatusCode();
        var id = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var url = $"/api/trucks/{id}";
        var route = new { origin = "CD", destination = "Santos" };
        (await client.PostAsJsonAsync(url + "/trips", route)).EnsureSuccessStatusCode();
        var yard = await client.GetFromJsonAsync<TruckDto[]>("/api/trucks/patio");
        Assert.Equal(id, Assert.Single(yard!).Id);

        var stale = await client.PostAsJsonAsync("/api/movements/exit", new { truckId = id, expectedTripId = 0 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var update = new { status = "InTransit", isInYard = true };
        (await client.PutAsJsonAsync(url, update)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(url, update)).EnsureSuccessStatusCode();

        Assert.Empty((await client.GetFromJsonAsync<TruckDto[]>("/api/trucks/patio"))!);
        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(0, dashboard.GetProperty("inYard").GetInt32());
        Assert.Equal(0, dashboard.GetProperty("loading").GetInt32());
        Assert.Equal(1, dashboard.GetProperty("inTransit").GetInt32());
        var truck = await client.GetFromJsonAsync<TruckDto>(url);
        Assert.NotNull(truck);
        var exit = Assert.Single(truck.Movements);
        Assert.Equal("Exit", exit.Type);
        var overview = await client.GetFromJsonAsync<JsonElement[]>("/api/trucks/overview");
        var row = Assert.Single(overview!);
        Assert.False(row.GetProperty("isInYard").GetBoolean());
        Assert.Equal(exit.Timestamp, row.GetProperty("trip").GetProperty("departedAt").GetDateTime());

        var obsolete = await client.PutAsJsonAsync(url, new { status = "Loading", expectedStatus = "InYard" });
        Assert.Equal(HttpStatusCode.Conflict, obsolete.StatusCode);
        (await client.PostAsJsonAsync("/api/movements/entry", new { truckId = id })).EnsureSuccessStatusCode();
        var trips = await client.GetFromJsonAsync<Trip[]>(url + "/trips");
        Assert.NotNull(Assert.Single(trips!).CompletedAt);
        Assert.Single((await client.GetFromJsonAsync<TruckDto[]>("/api/trucks/patio"))!);
    }

    [Fact]
    public async Task MovementLimitReturnsTheLatestEventWithoutChangingTheFullHistory()
    {
        var response = await client.PostAsJsonAsync("/api/trucks", new { plate = "ABC1234", status = "Available" });
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        (await client.PostAsJsonAsync("/api/movements/entry", new { truckId = id })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/movements/exit", new { truckId = id })).EnsureSuccessStatusCode();

        var recent = await client.GetFromJsonAsync<MovementDto[]>("/api/movements?limit=1");
        Assert.Equal("Exit", Assert.Single(recent!).Type);
        Assert.Equal(2, (await client.GetFromJsonAsync<MovementDto[]>("/api/movements"))!.Length);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/movements?limit=0")).StatusCode);
    }

    [Fact]
    public async Task MigrationReconcilesLegacyPresenceAndPlannedDeparture()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261223233604_AddAccounts");
        var timestamp = new DateTime(2026, 6, 21, 10, 0, 0, DateTimeKind.Utc);
        var truck = new Truck { Plate = "ABC1234", IsInYard = true, Status = TruckStatus.InTransit, LastUpdate = timestamp };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO Trips (TruckId, Origin, Destination) VALUES ({truck.Id}, 'CD', 'Loja')");
        db.ChangeTracker.Clear();

        await db.Database.MigrateAsync();

        Assert.False((await db.Trucks.SingleAsync()).IsInYard);
        Assert.Equal(timestamp, (await db.Trips.SingleAsync()).DepartedAt);
        Assert.Empty(db.Movements);
    }
}
