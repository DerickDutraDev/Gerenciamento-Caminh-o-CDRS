using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Security;

namespace TruckYard.Tests;

public class AuditTests : ApiTest
{
    private async Task<JsonElement[]> Audit(string query = "")
    {
        var result = await client.GetFromJsonAsync<JsonElement>("/api/admin/audit" + query);
        return result.GetProperty("items").EnumerateArray().ToArray();
    }

    private static string? Action(JsonElement item) => item.GetProperty("action").GetString();

    private async Task<int> AddTruck(int? driverId = null)
    {
        var response = await client.PostAsJsonAsync("/api/trucks", new { plate = "ABC1234", model = "Volvo", status = "InYard", driverId, capacityKg = 1000 });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task TruckHistoryFollowsPlateChangesAndSurvivesDeletion()
    {
        var id = await AddTruck();
        var update = new { plate = "XYZ9876", model = "FH", actor = "forjado" };
        (await client.PutAsJsonAsync($"/api/trucks/{id}", await TruckCommand(id, update))).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/trucks/{id}", await TruckCommand(id, update))).EnsureSuccessStatusCode();
        (await client.DeleteAsync($"/api/trucks/{id}?expectedVersion={await TruckVersion(id)}")).EnsureSuccessStatusCode();
        var records = await Audit("?plate=abc-1234&actor=ADMIN");
        Assert.Equal(3, records.Length);
        Assert.Equal(3, (await Audit("?plate=XYZ")).Length);
        Assert.Empty(await Audit("?actor=forjado"));
        Assert.Empty(await Audit("?plate=%25"));
        Assert.Empty(await Audit("?actor=_"));
        Assert.All(records, row => Assert.Equal(id, row.GetProperty("truckId").GetInt32()));
        Assert.Equal("Caminhão removido", Action(records[0]));
        var change = records[1].GetProperty("changes").GetProperty("Plate");
        Assert.Equal("ABC1234", change.GetProperty("before").GetString());
        Assert.Equal("XYZ9876", change.GetProperty("after").GetString());
        var before = records[1].GetProperty("id").GetInt64();
        Assert.Single(await Audit($"?truckId={id}&before={before}"));
        Assert.Empty(await Audit("?until=2000-01-01"));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/admin/audit?from=2026-01-02&until=2026-01-01")).StatusCode);
    }

    [Fact]
    public async Task CancelPreservesCargoAndReleasesTheTruckForANewTrip()
    {
        var id = await AddTruck();
        var path = $"/api/trucks/{id}/trips";
        var route = new { origin = "CD", destination = "Loja" };
        var planned = await client.PostAsJsonAsync(path, await Versioned(id, route, planning: true));
        var tripId = (await planned.Content.ReadFromJsonAsync<Trip>())!.Id;
        var cancel = $"{path}/{tripId}/cancel";
        (await client.PostAsJsonAsync("/api/cargo", new { truckId = id, expectedTripId = tripId, operationId = Guid.NewGuid(), description = "Teste", weightKg = 12 })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(cancel, new { reason = "   ", expectedVersion = await TripVersion(id, tripId) })).StatusCode);
        var body = new { reason = "Pedido suspenso", expectedVersion = await TripVersion(id, tripId) };
        (await client.PostAsJsonAsync(cancel, body)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(cancel, body)).StatusCode);
        var trip = Assert.Single((await client.GetFromJsonAsync<JsonElement[]>(path))!);
        Assert.Equal(JsonValueKind.String, trip.GetProperty("cancelledAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, trip.GetProperty("completedAt").ValueKind);
        Assert.DoesNotContain(body.reason, trip.GetRawText());
        var fleet = await client.GetFromJsonAsync<JsonElement[]>("/api/trucks/overview");
        Assert.Equal(JsonValueKind.Null, Assert.Single(fleet!).GetProperty("trip").ValueKind);
        var cargo = await client.GetFromJsonAsync<JsonElement[]>($"/api/cargo/truck/{id}");
        Assert.Equal(tripId, Assert.Single(cargo!).GetProperty("tripId").GetInt32());
        var log = await Audit("?tripId=" + tripId);
        var cancelled = Assert.Single(log, item => Action(item) == "Viagem cancelada");
        Assert.Equal(body.reason, cancelled.GetProperty("reason").GetString());
        Assert.Equal(3, log.Length);
        Assert.Empty((await client.GetFromJsonAsync<Movement[]>("/api/movements"))!);
        (await client.PostAsJsonAsync(path, await Versioned(id, route, planning: true))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/trucks/{id}?expectedVersion={await TruckVersion(id)}")).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateReturnAndRescheduleRequireReasons(bool reschedule)
    {
        var id = await AddTruck(await AddDriver());
        var path = $"/api/trucks/{id}/trips";
        var planned = await client.PostAsJsonAsync(path, await Versioned(id, new { origin = "A", destination = "B" }, planning: true));
        var tripId = (await planned.Content.ReadFromJsonAsync<Trip>())!.Id;
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id))).EnsureSuccessStatusCode();
        var url = $"{path}/{tripId}";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(url + "/cancel", new { reason = "X" })).StatusCode);
        var previous = DateTime.UtcNow.AddMinutes(-5);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Trips.Where(t => t.Id == tripId).ExecuteUpdateAsync(set => set.SetProperty(t => t.ExpectedReturnAt, previous));
        }
        var forecast = DateTime.UtcNow.AddHours(2);
        var expectedVersion = await TripVersion(id, tripId);
        var original = await Audit();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url + "/forecast", new { expectedReturnAt = forecast, expectedVersion })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/trucks/{id}", await TruckCommand(id, new { status = "InYard" }))).StatusCode);
        Assert.Equal(original.Length, (await Audit()).Length);
        var data = new { truckId = id, delayReason = "Interdição na rodovia", expectedReturnAt = forecast };
        var response = reschedule ? await client.PutAsJsonAsync(url + "/forecast", new { data.expectedReturnAt, data.delayReason, expectedVersion })
            : await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id, data));
        response.EnsureSuccessStatusCode();
        var log = await Audit("?tripId=" + tripId);
        var result = Assert.Single(log, item => Action(item) == (reschedule ? "Previsão alterada" : "Viagem concluída"));
        Assert.Equal(data.delayReason, result.GetProperty("reason").GetString());
        if (reschedule)
        {
            var change = result.GetProperty("changes").GetProperty("ExpectedReturnAt");
            Assert.Equal(previous, change.GetProperty("before").GetDateTime());
            Assert.Equal(forecast, change.GetProperty("after").GetDateTime());
        }
    }

    [Fact]
    public async Task AccountActivityDoesNotExposeCredentials()
    {
        var user = new { username = "operador", password, role = Roles.Operator };
        var response = await client.PostAsJsonAsync("/api/admin/users", user);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        var url = "/api/admin/users/" + id;
        (await client.PutAsJsonAsync(url, new { role = Roles.Manager, active = true })).EnsureSuccessStatusCode();
        var issued = await client.PostAsJsonAsync(url + "/recovery", new { currentPassword = password });
        var code = (await issued.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;
        using var guest = NewClient();
        await Session(guest);
        (await guest.PostAsJsonAsync("/api/session/recover",
            new { user.username, code, newPassword = password + "1" })).EnsureSuccessStatusCode();
        var records = await Audit();
        Assert.Contains(records, item => Action(item) == "Código de recuperação emitido");
        Assert.Contains(records, item => Action(item) == "Senha recuperada");
        Assert.DoesNotContain(code, JsonSerializer.Serialize(records));
        Assert.Contains(records, item => Action(item) == "Acesso alterado");
        var text = JsonSerializer.Serialize(records);
        Assert.DoesNotContain(password, text);
        Assert.DoesNotContain("PasswordHash", text);
        Assert.DoesNotContain("SecurityStamp", text);
    }

    [Fact]
    public async Task AuditPagesAreStableWhenNewEventsArrive()
    {
        var id = await AddTruck();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AuditEvents.AddRange(Enumerable.Range(1, 30).Select(n => new AuditEvent
            {
                Actor = "ana", ActorId = "test", TruckId = id, Action = "Evento " + n, OccurredAt = DateTime.UtcNow
            }));
            await db.SaveChangesAsync();
        }

        var path = "/api/admin/audit?truckId=" + id;
        var page = await client.GetFromJsonAsync<JsonElement>(path);
        var batch = page.GetProperty("items");
        Assert.Equal(30, batch.GetArrayLength());
        var cursor = page.GetProperty("next").GetInt64();
        Assert.Equal(batch[29].GetProperty("id").GetInt64(), cursor);
        (await client.PutAsJsonAsync($"/api/trucks/{id}", await TruckCommand(id, new { model = "Scania" }))).EnsureSuccessStatusCode();
        var previous = await client.GetFromJsonAsync<JsonElement>(path + "&before=" + cursor);
        Assert.Equal("Caminhão cadastrado", Action(Assert.Single(previous.GetProperty("items").EnumerateArray())));
        Assert.Equal(JsonValueKind.Null, previous.GetProperty("next").ValueKind);
    }

    [Fact]
    public async Task AuditFailureRollsBackTheBusinessOperation()
    {
        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        http.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "ana")], "Test"));
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").Options, http);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_audit BEFORE INSERT ON AuditEvents
            BEGIN SELECT RAISE(ABORT, 'audit rejected'); END;
            """);
        db.Trucks.Add(new Truck { Plate = "TEST" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.Empty(db.Trucks);
    }
}
