using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TruckYard.Data;
using TruckYard.Models;

namespace TruckYard.Tests;

public class FleetRulesTests
{
    [Theory]
    [InlineData(-1, "Expired", false)]
    [InlineData(0, "Expiring", true)]
    [InlineData(30, "Expiring", true)]
    [InlineData(31, "Valid", true)]
    public void LicenseIncludesTheExpirationDay(int days, string state, bool allowed)
    {
        var today = new DateOnly(2026, 12, 24);
        var expiry = today.AddDays(days);
        var truck = new Truck { Driver = new Driver { LicenseExpiresOn = expiry } };
        Assert.Equal(state, Driver.LicenseState(expiry, today));
        Assert.Equal(allowed, truck.DepartureConflict(today) == null);
    }

    [Theory]
    [InlineData(null, null, "Missing")]
    [InlineData(499, 1000, "Current")]
    [InlineData(500, 1000, "Soon")]
    [InlineData(1000, 1000, "Due")]
    [InlineData(1001, 1000, "Due")]
    public void MileageAlertsRespectTheLimit(int? reading, int? next, string state) =>
        Assert.Equal(state, FleetService.ServiceState(reading, next));

    [Fact]
    public async Task MigratesNamesWithoutCombiningPeopleAndKeepsExistingMaintenance()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261224044648_AddOperationAudit");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Trucks (Id, Plate, Model, DriverName, IsInYard, Status) VALUES
              (1, 'PL1', '', 'Ana', 1, 5), (2, 'PL2', '', 'Ana', 0, 4), (3, 'PL3', '', '', 0, 0);
            """);
        await db.Database.MigrateAsync();
        var fleet = await db.Trucks.Include(t => t.Driver).OrderBy(t => t.Id).ToListAsync();
        Assert.Equal(2, await db.Drivers.CountAsync());
        Assert.NotEqual(fleet[0].DriverId, fleet[1].DriverId);
        Assert.Null(fleet[2].DriverId);
        Assert.Null(fleet[0].Driver!.LicenseExpiresOn);
        Assert.NotNull(fleet[1].DepartureConflict(Driver.Today));
        var work = await db.Maintenance.SingleAsync();
        Assert.Null(work.StartedAt);
        Assert.Equal(1, work.TruckId);
    }
}

public class FleetApiTests : ApiTest
{
    private async Task<int> Truck(string plate = "ABC1234", int? driverId = null)
    {
        var result = await client.PostAsJsonAsync("/api/trucks", new { plate, model = "Volvo", driverId, status = "InYard" });
        result.EnsureSuccessStatusCode();
        return (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private async Task AssertBlocked(int id)
    {
        var exit = await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id));
        Assert.Equal(HttpStatusCode.Conflict, exit.StatusCode);
        foreach (var body in new object[] { new { status = "InTransit" }, new { isInYard = false } })
            Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/trucks/{id}", await TruckCommand(id, body))).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<Movement[]>("/api/movements"))!);
    }

    [Fact]
    public async Task AssignmentIsExclusiveAndAnExpiredLicenseNeverPreventsReturn()
    {
        var id = await Truck();
        var second = await Truck("XYZ4567");
        var path = "/api/trucks/" + id;
        await AssertBlocked(id);
        var driverId = await AddDriver(Driver.Today.AddDays(-1));
        var driverUrl = "/api/drivers/" + driverId;
        (await client.PutAsJsonAsync(path, await TruckCommand(id, new { driverId }))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync("/api/trucks/" + second, await TruckCommand(second, new { driverId }))).StatusCode);
        await AssertBlocked(id);

        var valid = new { name = "Ana Souza", licenseExpiresOn = Driver.Today, expectedVersion = await DriverVersion(driverId) };
        (await client.PutAsJsonAsync(driverUrl, valid)).EnsureSuccessStatusCode();
        var fleet = await client.GetFromJsonAsync<JsonElement[]>("/api/trucks/overview");
        Assert.Equal(valid.name, fleet!.Single(t => t.GetProperty("id").GetInt32() == id).GetProperty("driverName").GetString());
        (await client.PostAsJsonAsync(path + "/trips", await Versioned(id, new { origin = "CD", destination = "Loja" }, planning: true))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(path, await TruckCommand(id, new { driverId = 0 }))).StatusCode);
        var expired = new { name = valid.name, licenseExpiresOn = Driver.Today.AddDays(-1), expectedVersion = await DriverVersion(driverId) };
        (await client.PutAsJsonAsync(driverUrl, expired)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id))).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(path, await TruckCommand(id, new { driverId = 0 }))).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync("/api/trucks/" + second, await TruckCommand(second, new { driverId }))).EnsureSuccessStatusCode();
        var trip = Assert.Single((await client.GetFromJsonAsync<Trip[]>(path + "/trips"))!);
        Assert.Equal(valid.name, trip.DriverAtDeparture);
        Assert.NotNull(trip.CompletedAt);
    }

    [Fact]
    public async Task StaleAssignmentCannotDispatchOrDetachTheReplacement()
    {
        var driver = await AddDriver();
        var id = await Truck(driverId: driver);
        var replacement = await AddDriver();
        var path = "/api/trucks/" + id;
        (await client.PutAsJsonAsync(path, await TruckCommand(id, new { driverId = replacement, expectedDriverId = driver }))).EnsureSuccessStatusCode();
        var stale = new { expectedDriverId = driver, driverId = 0, truckId = id };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(path, await TruckCommand(id, stale))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id, stale))).StatusCode);
        (await client.PutAsJsonAsync(path, await TruckCommand(id, new { status = "Available", isInYard = false }))).EnsureSuccessStatusCode();
        var row = Assert.Single((await client.GetFromJsonAsync<JsonElement[]>("/api/trucks/overview"))!);
        Assert.Equal(replacement, row.GetProperty("driverId").GetInt32());
        Assert.Equal("InTransit", row.GetProperty("status").GetString());
    }

    [Fact]
    public async Task PreventiveServiceMustBeCompletedBeforeDispatchAndCannotBeBypassed()
    {
        var id = await Truck(driverId: await AddDriver());
        var path = "/api/trucks/" + id;
        var mileage = path + "/mileage";
        var orders = path + "/maintenance";
        var route = new { origin = "CD", destination = "Loja" };
        (await client.PutAsJsonAsync(mileage, await Versioned(id, new { odometerKm = 9900, nextServiceKm = 10000 }))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(mileage, await Versioned(id, new { odometerKm = 9899 }))).StatusCode);
        (await client.PutAsJsonAsync(mileage, await Versioned(id, new { odometerKm = 10000 }))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(mileage, await Versioned(id, new { odometerKm = 10000, nextServiceKm = 20000 }))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path + "/trips", await Versioned(id, route, planning: true))).StatusCode);
        await AssertBlocked(id);

        var work = new { kind = "Preventiva", description = "Revisão", odometerKm = 10000 };
        var started = await client.PostAsJsonAsync(orders, await Versioned(id, work));
        started.EnsureSuccessStatusCode();
        var record = (await started.Content.ReadFromJsonAsync<MaintenanceRecord>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(orders, await Versioned(id, work))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(path, await TruckCommand(id, new { status = "InYard" }))).StatusCode);
        await AssertBlocked(id);
        var finish = orders + "/" + record.Id + "/finish";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(finish, await Versioned(id, new { odometerKm = 10000 }))).StatusCode);
        var completed = new { odometerKm = 10001, nextServiceKm = 20000 };
        (await client.PostAsJsonAsync(finish, await Versioned(id, completed))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(finish, await Versioned(id, completed))).StatusCode);
        var result = Assert.Single((await client.GetFromJsonAsync<MaintenanceRecord[]>(orders))!);
        Assert.NotNull(result.FinishedAt);
        Assert.Equal(completed.nextServiceKm, result.NextServiceKm);
        (await client.PostAsJsonAsync(path + "/trips", await Versioned(id, route, planning: true))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(orders, await Versioned(id, work))).StatusCode);
    }

    [Fact]
    public async Task CorrectiveServiceKeepsThePreventiveDeadlineAndThePlannedTrip()
    {
        var id = await Truck(driverId: await AddDriver());
        var path = "/api/trucks/" + id;
        (await client.PostAsJsonAsync(path + "/trips", await Versioned(id, new { origin = "A", destination = "B" }, planning: true))).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(path + "/mileage", await Versioned(id, new { odometerKm = 100, nextServiceKm = 500 }))).EnsureSuccessStatusCode();
        var work = new { kind = "Corretiva", description = "Farol", odometerKm = 101 };
        var result = await client.PostAsJsonAsync(path + "/maintenance", await Versioned(id, work));
        var record = (await result.Content.ReadFromJsonAsync<MaintenanceRecord>())!;
        await AssertBlocked(id);
        var updated = await client.PostAsJsonAsync($"{path}/maintenance/{record.Id}/finish", await Versioned(id, new { odometerKm = 102 }));
        updated.EnsureSuccessStatusCode();
        var truck = Assert.Single((await client.GetFromJsonAsync<JsonElement[]>("/api/trucks/overview"))!);
        Assert.Equal(500, truck.GetProperty("nextServiceKm").GetInt32());
        Assert.Equal("InYard", truck.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Object, truck.GetProperty("trip").ValueKind);
        var audit = await client.GetStringAsync("/api/admin/audit?truckId=" + id);
        Assert.Contains("Farol", audit);
    }
}
