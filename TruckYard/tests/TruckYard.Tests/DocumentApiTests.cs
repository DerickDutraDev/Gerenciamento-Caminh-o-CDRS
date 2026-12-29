using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TruckYard.Dtos;
using TruckYard.Models;

namespace TruckYard.Tests;

public class DocumentApiTests : ApiTest
{
    private async Task<HttpResponseMessage> Upload(int truckId, int expectedTripId, string content)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(content), "file", "nota.txt");
        return await client.PostAsync($"/api/nfe/upload/{truckId}?expectedTripId={expectedTripId}&operationId={Guid.NewGuid()}", form);
    }

    [Fact]
    public async Task DownloadRefusesChangedAndMissingContents()
    {
        var truck = await RegisterVehicle("ABC1234");
        using var upload = await Upload(truck, 0, "Nota original");
        var id = (await upload.Content.ReadFromJsonAsync<NfeDto>())!.Id;
        var path = Assert.Single(Directory.GetFiles(Path.Combine(root.FullName, "uploads")));
        await File.WriteAllTextAsync(path, "Conteúdo alterado");
        using var response = await client.GetAsync("/api/nfe/download/" + id);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.DoesNotContain("Conteúdo alterado", await response.Content.ReadAsStringAsync());
        File.Delete(path);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync("/api/nfe/download/" + id)).StatusCode);
    }

    [Fact]
    public async Task DocumentStaysWithTheTripAfterReturn()
    {
        var id = await RegisterVehicle("ABC-1234", await AddDriver());
        var trip = await PlanTrip(id, "Santos");

        using var uploaded = await Upload(id, trip.Id, "Nota da viagem");
        uploaded.EnsureSuccessStatusCode();
        var note = await uploaded.Content.ReadFromJsonAsync<NfeDto>();
        Assert.NotNull(note);

        using var guest = NewClient();
        var storedName = Path.GetFileName(Assert.Single(Directory.GetFiles(Path.Combine(root.FullName, "uploads"))));
        Assert.DoesNotContain(storedName, await uploaded.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync("/uploads/" + storedName)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/nfe/download/" + note.Id)).StatusCode);

        using var exit = await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id));
        exit.EnsureSuccessStatusCode();
        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(1, dashboard.GetProperty("inTransit").GetInt32());
        Assert.Equal(0, dashboard.GetProperty("inYard").GetInt32());

        using var entry = await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id));
        entry.EnsureSuccessStatusCode();
        using var stale = await Upload(id, trip.Id, "Envio atrasado");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var files = await client.GetFromJsonAsync<JsonElement[]>($"/api/nfe/truck/{id}");
        Assert.NotNull(files);
        var stored = Assert.Single(files);
        Assert.Equal(trip.Id, stored.GetProperty("tripId").GetInt32());
        Assert.Equal(note.Id, stored.GetProperty("id").GetInt32());
        Assert.Equal("Nota da viagem", await client.GetStringAsync(stored.GetProperty("downloadUrl").GetString()));
        Assert.Single(Directory.GetFiles(Path.Combine(root.FullName, "uploads")));
    }

    [Fact]
    public async Task SameModelTrucksCarrySeparateLoadsAndMultipleNotesWithTheSameFilename()
    {
        var first = await RegisterVehicle("ABC-1234", await AddDriver());
        var second = await RegisterVehicle("ABC-1235", await AddDriver());
        var santos = await PlanTrip(first, "Santos");
        var itu = await PlanTrip(second, "Itu");

        await Load(santos, "Peças");
        await Load(itu, "Bebidas");
        using var extra = await Upload(first, santos.Id, "Embalagens");
        extra.EnsureSuccessStatusCode();
        var receipt = await extra.Content.ReadFromJsonAsync<NfeDto>();
        Assert.Equal(santos.Id, receipt!.TripId);
        Assert.Equal(first, receipt.TruckId);
        Assert.NotEqual(default, receipt.UploadDate);

        using var wrongTruck = await Upload(first, itu.Id, "Documento de outro caminhão");
        Assert.Equal(HttpStatusCode.Conflict, wrongTruck.StatusCode);
        var wrongCargo = await client.PostAsJsonAsync("/api/cargo",
            new { operationId = Guid.NewGuid(), truckId = second, expectedTripId = santos.Id, description = "Peças", weightKg = 20 });
        Assert.Equal(HttpStatusCode.Conflict, wrongCargo.StatusCode);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(root.FullName, "uploads")).Length);

        foreach (var trip in new[] { santos, itu })
        {
            var departure = new { truckId = trip.TruckId, expectedTripId = trip.Id };
            (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(trip.TruckId, departure))).EnsureSuccessStatusCode();
        }
        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(2, dashboard.GetProperty("inTransit").GetInt32());
        var entry = new { truckId = first, expectedTripId = santos.Id };
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(first, entry))).EnsureSuccessStatusCode();
        await PlanTrip(first, "Jundiaí");
        var active = Assert.Single((await client.GetFromJsonAsync<Trip[]>($"/api/trucks/{second}/trips"))!);
        Assert.NotNull(active.DepartedAt);
        Assert.Null(active.CompletedAt);
        await CheckDelivery(santos, "Peças", "Embalagens");
        await CheckDelivery(itu, "Bebidas");
    }

    private async Task Load(Trip trip, string product)
    {
        var cargo = new { operationId = Guid.NewGuid(), truckId = trip.TruckId, expectedTripId = trip.Id, description = product, weightKg = 10 };
        (await client.PostAsJsonAsync("/api/cargo", cargo)).EnsureSuccessStatusCode();
        using var note = await Upload(trip.TruckId, trip.Id, product);
        note.EnsureSuccessStatusCode();
    }

    private async Task CheckDelivery(Trip trip, string product, params string[] extraNotes)
    {
        var cargo = Assert.Single((await client.GetFromJsonAsync<CargoDto[]>($"/api/cargo/truck/{trip.TruckId}"))!);
        Assert.Equal(trip.Id, cargo.TripId);
        Assert.Equal(product, cargo.Description);
        var notes = await client.GetFromJsonAsync<JsonElement[]>($"/api/nfe/truck/{trip.TruckId}");
        var contents = new List<string>();
        foreach (var note in notes!)
        {
            Assert.Equal(trip.Id, note.GetProperty("tripId").GetInt32());
            Assert.Equal("nota.txt", note.GetProperty("fileName").GetString());
            contents.Add(await client.GetStringAsync(note.GetProperty("downloadUrl").GetString()));
        }
        Assert.Equal(extraNotes.Append(product).Order(), contents.Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StandaloneRecordsPreventTruckDeletion(bool withNote)
    {
        var id = await RegisterVehicle("ABC1234");
        using var saved = withNote
            ? await Upload(id, 0, "Avulsa")
            : await client.PostAsJsonAsync("/api/cargo", new { operationId = Guid.NewGuid(), expectedTripId = 0, truckId = id, description = "Avulsa", weightKg = 10 });
        saved.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/trucks/{id}?expectedVersion={await TruckVersion(id)}")).StatusCode);
        await PlanTrip(id, "Santos");
        var endpoint = withNote ? "nfe" : "cargo";
        var item = Assert.Single((await client.GetFromJsonAsync<JsonElement[]>($"/api/{endpoint}/truck/{id}"))!);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("tripId").ValueKind);
    }

    [Theory]
    [InlineData(" ", 5)]
    [InlineData("Caixas", 0)]
    [InlineData("Caixas", -5)]
    public async Task InvalidCargoDoesNotEnterTheManifest(string description, int weightKg)
    {
        var truckId = await RegisterVehicle("ABC1234");
        var response = await client.PostAsJsonAsync("/api/cargo", new { truckId, description, weightKg, expectedTripId = 0, operationId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<CargoDto[]>($"/api/cargo/truck/{truckId}"))!);
    }

    [Fact]
    public async Task InvalidUploadsDoNotLeaveFilesBehind()
    {
        var id = await RegisterVehicle("ABC-1234");
        using var empty = await Upload(id, 0, "");
        using var missingTruck = await Upload(id + 1, 0, "Nota");
        using var missingFile = await client.GetAsync("/api/nfe/download/999");

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingTruck.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingFile.StatusCode);
        Assert.Empty(root.GetFiles("*.txt", SearchOption.AllDirectories));
    }
}
