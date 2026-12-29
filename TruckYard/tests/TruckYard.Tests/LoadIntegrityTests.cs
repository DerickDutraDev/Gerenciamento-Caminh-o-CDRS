using System.Net;
using System.Net.Http.Json;
using TruckYard.Dtos;
using TruckYard.Models;
using TruckYard.Security;

namespace TruckYard.Tests;

public class LoadLimitTests
{
    [Fact]
    public void ExactCapacityPassesWithoutRoundingOrOverflow()
    {
        Assert.True(LoadLimit.Fits(10, [8.99m, 1], 0.01m));
        Assert.False(LoadLimit.Fits(10, [8.99m, 1], 0.02m));
        Assert.False(LoadLimit.Fits(10, [decimal.MaxValue, decimal.MaxValue]));
        Assert.False(LoadLimit.Valid(0.001m));
        Assert.False(LoadLimit.Valid(1_000_000_000));
        Assert.True(LoadLimit.Valid(0.01m));
    }
}

public class LoadIntegrityTests : ApiTest
{
    private async Task<HttpClient> Operator()
    {
        var account = new { username = "bruno", password, role = Roles.Operator };
        (await client.PostAsJsonAsync("/api/admin/users", account)).EnsureSuccessStatusCode();
        var other = NewClient();
        await Session(other);
        (await other.PostAsJsonAsync("/api/session/login", account)).EnsureSuccessStatusCode();
        await Session(other);
        return other;
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient http, string url, string text, string name = "nota.pdf")
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(text), "file", name);
        return await http.PostAsync(url, form);
    }

    [Fact]
    public async Task RetryAndTwoOperatorsCannotDuplicateTheSameLoad()
    {
        var truckId = await RegisterVehicle("AAA1234", capacityKg: 20);
        var trip = await PlanTrip(truckId, "Itu");
        var data = new { truckId, expectedTripId = trip.Id, operationId = Guid.NewGuid(), description = "Peças", weightKg = 10 };
        var responses = await Task.WhenAll(client.PostAsJsonAsync("/api/cargo", data), client.PostAsJsonAsync("/api/cargo", data));
        var first = await responses[0].EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CargoDto>();
        var retry = await responses[1].EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CargoDto>();
        Assert.Equal(first!.Id, retry!.Id);
        using var other = await Operator();
        var duplicate = data with { operationId = Guid.NewGuid(), description = " peças " };
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsJsonAsync("/api/cargo", duplicate)).StatusCode);
        var changed = data with { weightKg = 5 };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/cargo", changed)).StatusCode);
        var another = new { duplicate.truckId, duplicate.expectedTripId, duplicate.operationId, duplicate.description, duplicate.weightKg, lot = "CX2" };
        (await other.PostAsJsonAsync("/api/cargo", another)).EnsureSuccessStatusCode();
        var rows = (await client.GetFromJsonAsync<CargoDto[]>($"/api/cargo/truck/{truckId}"))!;
        Assert.Equal(2, rows.Length);
        Assert.Equal(20, rows.Sum(row => row.WeightKg));
        var settings = $"/api/trucks/{truckId}";
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync(settings, new { capacityKg = 40 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(settings, await TruckCommand(truckId, new { capacityKg = 19 }))).StatusCode);
    }

    [Fact]
    public async Task PlanningCannotHideStandaloneWeightAndReturnFreesTheCapacity()
    {
        var id = await RegisterVehicle("ABC1234", await AddDriver(), 10);
        var load = new { truckId = id, expectedTripId = 0, operationId = Guid.NewGuid(), weightKg = 6, description = "A" };
        (await client.PostAsJsonAsync("/api/cargo", load)).EnsureSuccessStatusCode();
        var trip = await PlanTrip(id, "Itu");
        var extra = load with { expectedTripId = trip.Id, operationId = Guid.NewGuid(), description = "B" };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/cargo", extra)).StatusCode);
        var move = new { truckId = id, expectedTripId = trip.Id };
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id, move))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id, move))).EnsureSuccessStatusCode();
        var history = Assert.Single((await client.GetFromJsonAsync<CargoDto[]>($"/api/cargo/truck/{id}"))!);
        Assert.NotNull(history.ReleasedAt);
        Assert.Null(history.TripId);
        var next = load with { operationId = Guid.NewGuid(), weightKg = 10 };
        (await client.PostAsJsonAsync("/api/cargo", next)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task CompetingLoadsCannotExceedCapacity()
    {
        var truckId = await RegisterVehicle("ABC1000", capacityKg: 10);
        var data = new { truckId, operationId = Guid.NewGuid(), expectedTripId = 0, weightKg = 6, description = "A" };
        var second = data with { operationId = Guid.NewGuid(), description = "B" };
        var results = await Task.WhenAll(client.PostAsJsonAsync("/api/cargo", data), client.PostAsJsonAsync("/api/cargo", second));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        var item = Assert.Single((await client.GetFromJsonAsync<CargoDto[]>($"/api/cargo/truck/{truckId}"))!);
        Assert.Equal(6, item.WeightKg);
    }

    [Fact]
    public async Task MissingContextAndInvalidWeightsAreRejected()
    {
        var truckId = await RegisterVehicle("XYZ0001", capacityKg: null);
        var data = new { truckId, operationId = Guid.NewGuid(), weightKg = 5, description = "Caixa" };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/cargo", data)).StatusCode);
        var upload = $"/api/nfe/upload/{truckId}?operationId={data.operationId}";
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, upload, "A")).StatusCode);
        var load = new { truckId, data.operationId, data.description, data.weightKg, expectedTripId = 0 };
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/cargo", load)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/cargo", load with { operationId = Guid.Empty })).StatusCode);
        foreach (var weightKg in new decimal[] { 0.001m, 10.999m, 1000000000m })
        {
            var invalid = new { truckId, data.operationId, data.description, weightKg, expectedTripId = 0 };
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/cargo", invalid)).StatusCode);
        }
    }

    [Fact]
    public async Task DuplicateFilesNeverCreateAdditionalRowsOrFiles()
    {
        var id = await RegisterVehicle("ABC1234");
        var path = $"/api/nfe/upload/{id}?expectedTripId=0&operationId=";
        var url = path + Guid.NewGuid();
        var responses = await Task.WhenAll(Upload(client, url, "A"), Upload(client, url, "A"));
        var note = await responses[0].EnsureSuccessStatusCode().Content.ReadFromJsonAsync<NfeDto>();
        var retry = await responses[1].EnsureSuccessStatusCode().Content.ReadFromJsonAsync<NfeDto>();
        Assert.Equal(note!.Id, retry!.Id);
        using var other = await Operator();
        Assert.Equal(HttpStatusCode.Conflict, (await Upload(other, path + Guid.NewGuid(), "A", "outra.pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Upload(client, url, "B")).StatusCode);
        Assert.Single((await client.GetFromJsonAsync<NfeDto[]>($"/api/nfe/truck/{id}"))!);
        Assert.Single(Directory.GetFiles(Path.Combine(root.FullName, "uploads")));
    }
}
