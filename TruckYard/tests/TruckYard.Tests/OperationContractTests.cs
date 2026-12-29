using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;

namespace TruckYard.Tests;

public class OperationContractTests : ApiTest
{
    [Theory]
    [InlineData("InTransit")]
    [InlineData("Maintenance")]
    public async Task InitialStateCannotSkipTheOperationalFlow(string status)
    {
        var data = new { plate = "ABC1234", model = "Volvo", status, driverId = await AddDriver() };
        var response = await client.PostAsJsonAsync("/api/trucks", data);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<TruckDto[]>("/api/trucks"))!);
    }

    [Fact]
    public async Task OutsideTruckNeedsAnEntryBeforeDeparture()
    {
        var data = new { plate = "ABC1234", model = "  Volvo  ", status = "Available",
            isInYard = true, driverId = await AddDriver() };
        var response = await client.PostAsJsonAsync("/api/trucks", data);
        response.EnsureSuccessStatusCode();
        var truck = Assert.Single((await client.GetFromJsonAsync<TruckDto[]>("/api/trucks"))!);
        Assert.False(truck.IsInYard);
        Assert.Equal("Volvo", truck.Model);
        var command = await TruckCommand(truck.Id, new { status = "InTransit" });
        var update = await client.PutAsJsonAsync($"/api/trucks/{truck.Id}", command);
        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
        await Move(truck.Id, "entry");
        await Move(truck.Id, "exit");
    }

    [Fact]
    public async Task RegistrationRulesApplyOnCreationAndUpdate()
    {
        var id = await RegisterVehicle("ABC1234");
        foreach (var model in new[] { "", "  ", new string('a', 101) })
        {
            var request = new { plate = "BCD2345", model, status = "InYard" };
            var create = await client.PostAsJsonAsync("/api/trucks", request);
            var update = await client.PutAsJsonAsync($"/api/trucks/{id}", await TruckCommand(id, request));
            Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
        }
        var legacy = new { plate = "BCD2345", model = "FH", status = "InYard", driverName = "Ana" };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/trucks", legacy)).StatusCode);
        var edit = await client.PutAsJsonAsync($"/api/trucks/{id}", await TruckCommand(id, legacy));
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<Driver[]>("/api/drivers"))!);
        Assert.Equal("Volvo FH", Assert.Single((await client.GetFromJsonAsync<TruckDto[]>("/api/trucks"))!).Model);
    }

    [Theory]
    [InlineData("operationId")]
    [InlineData("expectedVersion")]
    [InlineData("expectedStatus")]
    [InlineData("expectedTripId")]
    [InlineData("expectedDriverId")]
    public async Task MissingConfirmationNeverDispatchesTheVehicle(string field)
    {
        var id = await RegisterVehicle("ABC1234", await AddDriver());
        var command = await MovementCommand(id);
        Assert.True(command.Remove(field));
        var response = await client.PostAsJsonAsync("/api/movements/exit", command);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("missing_context", problem.GetProperty("code").GetString());
        if (field != "operationId")
        {
            command["status"] = "InTransit";
            var edit = await client.PutAsJsonAsync($"/api/trucks/{id}", command);
            Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);
        }
        var saved = await client.GetFromJsonAsync<TruckDto>($"/api/trucks/{id}");
        Assert.True(saved!.IsInYard);
        Assert.Empty(saved.Movements);
    }

    [Fact]
    public async Task ReturningCannotReuseTheVersionFromBeforeDeparture()
    {
        var id = await RegisterVehicle("ABC1234", await AddDriver());
        var previous = await TruckVersion(id);
        await Move(id, "exit");
        var entry = await MovementCommand(id, new { expectedVersion = previous });
        var response = await client.PostAsJsonAsync("/api/movements/entry", entry);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False((await client.GetFromJsonAsync<TruckDto>($"/api/trucks/{id}"))!.IsInYard);
        await Move(id, "entry");
    }

    [Fact]
    public async Task TripCommandsRequireIdentificationAndVersion()
    {
        var id = await RegisterVehicle("ABC1234");
        var url = $"/api/trucks/{id}/trips";
        var plan = new Plan("Campinas", "Santos", OperationId: Guid.NewGuid(), ExpectedVersion: await TruckVersion(id));
        foreach (var invalid in new[] { plan with { OperationId = null }, plan with { OperationId = Guid.Empty },
            plan with { ExpectedVersion = null }, plan with { ExpectedVersion = Guid.Empty },
            plan with { Destination = new string('x', 121) }, plan with { Origin = "   " } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, invalid)).StatusCode);
        var trip = await PlanTrip(id, "Santos");
        var forecast = new Forecast(DateTimeOffset.UtcNow.AddHours(2));
        var change = await client.PutAsJsonAsync($"{url}/{trip.Id}/forecast", forecast);
        var cancel = await client.PostAsJsonAsync($"{url}/{trip.Id}/cancel", new Cancellation("Motivo"));
        Assert.Equal(HttpStatusCode.BadRequest, change.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, cancel.StatusCode);
        Assert.Equal(trip.Version, await TripVersion(id, trip.Id));
    }

    [Fact]
    public async Task DriverChangesRequireTheCurrentVersion()
    {
        var id = await AddDriver();
        var url = $"/api/drivers/{id}";
        var change = new Registration("Ana Santos", Driver.Today.AddYears(2));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, change)).StatusCode);
        var current = change with { ExpectedVersion = await DriverVersion(id) };
        var results = await Task.WhenAll(client.PutAsJsonAsync(url, current),
            client.PutAsJsonAsync(url, current with { Name = "Ana Alves" }));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.NotEqual(current.ExpectedVersion, await DriverVersion(id));
    }

    [Fact]
    public async Task MileageMaintenanceAndRemovalRequireTheCurrentVehicleVersion()
    {
        var id = await RegisterVehicle("ABC1234");
        var url = $"/api/trucks/{id}";
        var reading = new Mileage(100, 500);
        var work = new WorkOrder("Corretiva", "Farol", 100);
        var before = await TruckVersion(id);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url + "/mileage", reading)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url + "/maintenance", work)).StatusCode);
        var saved = await client.PutAsJsonAsync(url + "/mileage", reading with { ExpectedVersion = before });
        saved.EnsureSuccessStatusCode();
        var stale = await client.PostAsJsonAsync(url + "/maintenance", work with { ExpectedVersion = before });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"{url}?expectedVersion={before}")).StatusCode);
        var current = await TruckVersion(id);
        var start = await client.PostAsJsonAsync(url + "/maintenance", work with { ExpectedVersion = current });
        start.EnsureSuccessStatusCode();
        var order = await start.Content.ReadFromJsonAsync<MaintenanceRecord>();
        var finish = $"{url}/maintenance/{order!.Id}/finish";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(finish, reading)).StatusCode);
        var late = await client.PostAsJsonAsync(finish, reading with { ExpectedVersion = current });
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        var during = await client.PutAsJsonAsync(url + "/mileage", reading with { ExpectedVersion = await TruckVersion(id) });
        Assert.Equal(HttpStatusCode.Conflict, during.StatusCode);
    }
}

public class VersionMigrationTests
{
    [Fact]
    public async Task MigrationInitializesLegacyVersionsAndPreservesExistingOnes()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261228160345_FreightSettlement");
        var existing = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Drivers (Id, Name) VALUES (1, 'Ana'), (2, 'Maria');
            INSERT INTO Trucks (Id, Plate, Model, DriverName, IsInYard, Status)
            VALUES (1, 'ABC1234', 'Volvo', 'Ana', 1, 1);
            INSERT INTO Trips (TruckId, Origin, Destination, EstimatedFromHistory, Version)
            VALUES (1, 'CD', 'Santos', 0, {existing});
            """);
        await db.Database.MigrateAsync();
        var versions = await db.Drivers.Select(d => d.Version).ToListAsync();
        Assert.Equal(2, versions.Distinct().Count());
        Assert.DoesNotContain(Guid.Empty, versions);
        Assert.NotEqual(Guid.Empty, (await db.Trucks.SingleAsync()).Version);
        Assert.Equal(existing, (await db.Trips.SingleAsync()).Version);
    }
}
