using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TruckYard.Dtos;
using TruckYard.Models;

namespace TruckYard.Tests;

public class DocumentApiTests : ApiTest
{
    private async Task<int> CreateTruck()
    {
        var truck = new TruckCreateDto
        {
            Plate = "ABC-1234",
            DriverId = await AddDriver(),
            Status = "InYard",
            IsInYard = true
        };
        using var response = await client.PostAsJsonAsync("/api/trucks", truck);
        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        return created.GetProperty("id").GetInt32();
    }

    private async Task<HttpResponseMessage> Upload(int truckId, int expectedTripId, string content)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(content), "file", "nota.txt");
        return await client.PostAsync($"/api/nfe/upload/{truckId}?expectedTripId={expectedTripId}", form);
    }

    [Fact]
    public async Task DocumentStaysWithTheTripAfterReturn()
    {
        var id = await CreateTruck();
        var plan = new { origin = "Campinas", destination = "Santos" };
        using var created = await client.PostAsJsonAsync($"/api/trucks/{id}/trips", plan);
        created.EnsureSuccessStatusCode();
        var trip = await created.Content.ReadFromJsonAsync<Trip>();
        Assert.NotNull(trip);

        using var uploaded = await Upload(id, trip.Id, "Nota da viagem");
        uploaded.EnsureSuccessStatusCode();
        var note = await uploaded.Content.ReadFromJsonAsync<NfeDto>();
        Assert.NotNull(note);

        using var guest = NewClient();
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync("/uploads/" + note.FilePath)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/nfe/download/" + note.Id)).StatusCode);

        using var exit = await client.PostAsJsonAsync("/api/movements/exit", new { truckId = id });
        exit.EnsureSuccessStatusCode();
        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(1, dashboard.GetProperty("inTransit").GetInt32());
        Assert.Equal(0, dashboard.GetProperty("inYard").GetInt32());

        using var entry = await client.PostAsJsonAsync("/api/movements/entry", new { truckId = id });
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
    public async Task InvalidUploadsDoNotLeaveFilesBehind()
    {
        var id = await CreateTruck();
        using var empty = await Upload(id, 0, "");
        using var missingTruck = await Upload(id + 1, 0, "Nota");
        using var missingFile = await client.GetAsync("/api/nfe/download/999");

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingTruck.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingFile.StatusCode);
        Assert.Empty(root.GetFiles("*.txt", SearchOption.AllDirectories));
    }
}
