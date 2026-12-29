using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;

namespace TruckYard.Tests;

public class YardTransitionTests : ApiTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothRoutesPreserveDispatchAndReleaseLoadsOnReturn(bool editStatus)
    {
        var truckId = await RegisterVehicle("ABC1234", await AddDriver(), 25m);
        var trip = await PlanTrip(truckId, "Santos");
        var load = new { truckId, expectedTripId = trip.Id, operationId = Guid.NewGuid(),
            description = "Caixas", weightKg = 25m };
        (await client.PostAsJsonAsync("/api/cargo", load)).EnsureSuccessStatusCode();

        async Task Move(string path, string status)
        {
            var request = new { truckId, expectedTripId = trip.Id, status };
            using var response = editStatus
                ? await client.PutAsJsonAsync($"/api/trucks/{truckId}", await TruckCommand(truckId, request))
                : await client.PostAsJsonAsync("/api/movements/" + path, await MovementCommand(truckId, request));
            response.EnsureSuccessStatusCode();
        }

        await Move("exit", "InTransit");
        await Move("entry", "InYard");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var history = await db.Movements.OrderBy(m => m.Id).ToListAsync();
        var saved = await db.Trips.SingleAsync();
        Assert.Equal(2, history.Count);
        Assert.Equal(MovementType.Exit, history[0].Type);
        Assert.Equal(25m, history[0].LoadedKg);
        Assert.Equal(25m, history[0].CapacityKg);
        Assert.Equal(saved.DepartedAt, history[0].Timestamp);
        Assert.Equal(MovementType.Entry, history[1].Type);
        Assert.Equal(saved.CompletedAt, history[1].Timestamp);
        Assert.Equal(saved.CompletedAt, (await db.Cargos.SingleAsync()).ReleasedAt);
        Assert.True((await db.Trucks.SingleAsync()).IsInYard);
        Assert.Single(await db.Intervals.Where(i => i.EndedAt == null).ToListAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectedDepartureKeepsTheOriginalStateAndAudit(bool editStatus)
    {
        var truckId = await RegisterVehicle("ABC1234", await AddDriver(Driver.Today.AddDays(-1)));
        var trip = await PlanTrip(truckId, "Santos");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var before = await db.AuditEvents.CountAsync();
        var request = new { truckId, status = "InTransit", expectedTripId = trip.Id, model = "Outro" };
        using var response = editStatus
            ? await client.PutAsJsonAsync($"/api/trucks/{truckId}", await TruckCommand(truckId, request))
            : await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(truckId, request));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("CNH vencida", problem.GetProperty("detail").GetString());
        Assert.Equal(before, await db.AuditEvents.CountAsync());
        Assert.False(await db.Movements.AnyAsync());
        Assert.Null((await db.Trips.SingleAsync()).DepartedAt);
        var truck = await db.Trucks.SingleAsync();
        Assert.True(truck.IsInYard);
        Assert.Equal("Volvo FH", truck.Model);
    }

    [Fact]
    public async Task ChangingLoadingToTransitRegistersOneDepartureEvenWithAnOutdatedPresenceFlag()
    {
        var create = await client.PostAsJsonAsync("/api/trucks", new { plate = "ABC1234", model = "Volvo", driverId = await AddDriver(), status = "Loading" });
        create.EnsureSuccessStatusCode();
        var id = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var url = $"/api/trucks/{id}";
        var route = new { origin = "CD", destination = "Santos" };
        (await client.PostAsJsonAsync(url + "/trips", await Versioned(id, route, planning: true))).EnsureSuccessStatusCode();
        var yard = await client.GetFromJsonAsync<TruckDto[]>("/api/trucks/patio");
        Assert.Equal(id, Assert.Single(yard!).Id);

        var stale = await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id, new { truckId = id, expectedTripId = 0 }));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var update = new { status = "InTransit", isInYard = true };
        (await client.PutAsJsonAsync(url, await TruckCommand(id, update))).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(url, await TruckCommand(id, update))).EnsureSuccessStatusCode();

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

        var obsolete = await client.PutAsJsonAsync(url, await TruckCommand(id, new { status = "Loading", expectedStatus = "InYard" }));
        Assert.Equal(HttpStatusCode.Conflict, obsolete.StatusCode);
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id))).EnsureSuccessStatusCode();
        var trips = await client.GetFromJsonAsync<Trip[]>(url + "/trips");
        Assert.NotNull(Assert.Single(trips!).CompletedAt);
        Assert.Single((await client.GetFromJsonAsync<TruckDto[]>("/api/trucks/patio"))!);
    }

    [Fact]
    public async Task MovementLimitReturnsTheLatestEventWithoutChangingTheFullHistory()
    {
        var response = await client.PostAsJsonAsync("/api/trucks", new { plate = "ABC1234", model = "Volvo", driverId = await AddDriver(), status = "Available" });
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id))).EnsureSuccessStatusCode();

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
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Trucks (Id, Plate, Model, DriverName, IsInYard, Status, LastUpdate)
            VALUES (1, 'ABC1234', '', 'Ana', 1, 4, {timestamp});
            INSERT INTO Trips (TruckId, Origin, Destination) VALUES (1, 'CD', 'Loja');
            """);

        await db.Database.MigrateAsync();

        Assert.False((await db.Trucks.SingleAsync()).IsInYard);
        Assert.Equal(timestamp, (await db.Trips.SingleAsync()).DepartedAt);
        Assert.Empty(db.Movements);
    }
}
