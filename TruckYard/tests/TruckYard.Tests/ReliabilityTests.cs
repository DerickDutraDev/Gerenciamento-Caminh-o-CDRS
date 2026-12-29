using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TruckYard.Dtos;
using TruckYard.Security;

namespace TruckYard.Tests;

public class ReliabilityTests : ApiTest
{
    private async Task<HttpClient> Operator(string name)
    {
        var account = new { username = name, role = Roles.Operator, password };
        (await client.PostAsJsonAsync("/api/admin/users", account)).EnsureSuccessStatusCode();
        var http = NewClient();
        await Session(http);
        (await http.PostAsJsonAsync("/api/session/login", account)).EnsureSuccessStatusCode();
        await Session(http);
        return http;
    }

    [Fact]
    public async Task ConcurrentEditsFromTwoOperatorsCannotOverwriteEachOther()
    {
        using var first = await Operator("ana");
        using var second = await Operator("bruno");
        var id = await RegisterVehicle("ABC1234");
        var path = $"/api/trucks/{id}";
        var truck = await first.GetFromJsonAsync<TruckDto>(path);
        var expectedVersion = truck!.Version;
        var edit = new { expectedVersion, expectedTripId = 0, expectedDriverId = 0, expectedStatus = truck.Status, model = "A" };
        var results = await Task.WhenAll(
            first.PutAsJsonAsync(path, edit),
            second.PutAsJsonAsync(path, edit with { model = "B" }));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        var saved = await second.GetFromJsonAsync<TruckDto>(path);
        Assert.NotEqual(expectedVersion, saved!.Version);
        Assert.Equal(results[0].IsSuccessStatusCode ? "A" : "B", saved.Model);
    }

    [Fact]
    public async Task DelayedExitReplayCannotDispatchTruckAgainAfterReturn()
    {
        var truckId = await RegisterVehicle("ABC1234", await AddDriver());
        var exit = await MovementCommand(truckId);
        const string path = "/api/movements/exit";
        var results = await Task.WhenAll(client.PostAsJsonAsync(path, exit), client.PostAsJsonAsync(path, exit));
        var original = await results[0].EnsureSuccessStatusCode().Content.ReadFromJsonAsync<MovementDto>();
        var duplicate = await results[1].EnsureSuccessStatusCode().Content.ReadFromJsonAsync<MovementDto>();
        Assert.Equal(original!.Id, duplicate!.Id);
        var entry = await MovementCommand(truckId);
        (await client.PostAsJsonAsync("/api/movements/entry", entry)).EnsureSuccessStatusCode();
        var replay = await client.PostAsJsonAsync(path, exit);
        Assert.Equal(original.Id, (await replay.Content.ReadFromJsonAsync<MovementDto>())!.Id);
        exit["notes"] = "Outro";
        var conflict = await client.PostAsJsonAsync(path, exit);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path, entry)).StatusCode);
        var vehicle = await client.GetFromJsonAsync<TruckDto>($"/api/trucks/{truckId}");
        Assert.True(vehicle!.IsInYard);
        Assert.Equal(2, vehicle.Movements.Count);
    }

    [Fact]
    public async Task ReplayingCancelledPlanReturnsOriginalTripWithoutOpeningAnother()
    {
        var id = await RegisterVehicle("ABC1234");
        var path = $"/api/trucks/{id}/trips";
        var plan = new Plan("Campinas", "Santos", OperationId: Guid.NewGuid(), ExpectedVersion: await TruckVersion(id));
        var first = await client.PostAsJsonAsync(path, plan);
        var trip = await first.Content.ReadFromJsonAsync<JsonElement>();
        var tripId = trip.GetProperty("id").GetInt32();
        var version = trip.GetProperty("version").GetGuid();
        var forecast = new Forecast(DateTimeOffset.UtcNow.AddHours(2), ExpectedVersion: version);
        (await client.PutAsJsonAsync($"{path}/{tripId}/forecast", forecast)).EnsureSuccessStatusCode();
        var cancel = new Cancellation("Mudança de rota", version);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{path}/{tripId}/cancel", cancel)).StatusCode);
        (await client.PostAsJsonAsync($"{path}/{tripId}/cancel", new Cancellation("Mudança de rota", await TripVersion(id, tripId)))).EnsureSuccessStatusCode();
        var replay = await client.PostAsJsonAsync(path, plan);
        Assert.Equal(tripId, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
        var stale = await client.PostAsJsonAsync(path, plan with { OperationId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var other = await client.PostAsJsonAsync(path, plan with { Destination = "Bauru" });
        Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);
        var trips = await client.GetFromJsonAsync<JsonElement[]>(path);
        Assert.NotEqual(JsonValueKind.Null, Assert.Single(trips!).GetProperty("cancelledAt").ValueKind);
    }

    [Fact]
    public async Task AccessLimitIncludesSetupAndKeepsReadsAvailable()
    {
        using var guest = NewClient();
        await Session(guest);
        for (var i = 0; i < 11; i++)
        {
            using var result = await guest.PostAsJsonAsync("/api/session/setup", new { });
            Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        }
        using var limited = await guest.PostAsJsonAsync("/api/session/login", new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        var body = await limited.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("rate_limited", body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/trucks/page")).StatusCode);
    }
}
