using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using TruckYard.Models;
using TruckYard.Security;

namespace TruckYard.Tests;

public abstract class ApiTest : IAsyncLifetime
{
    protected readonly DirectoryInfo root = Directory.CreateTempSubdirectory("truckyard-tests-");
    protected readonly WebApplicationFactory<Program> factory;
    protected readonly HttpClient client;
    protected readonly string password = "Ab1" + Guid.NewGuid().ToString("N");

    protected ApiTest()
    {
        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            var database = Path.Combine(root.FullName, "yard.db");
            builder.UseContentRoot(root.FullName);
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={database};Pooling=False");
        });
        client = NewClient();
    }

    protected async Task<int> AddDriver(DateOnly? expires = null)
    {
        var data = new { name = "Ana", licenseExpiresOn = expires ?? DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1) };
        using var response = await client.PostAsJsonAsync("/api/drivers", data);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    protected async Task<int> RegisterVehicle(string plate, int? driverId = null, decimal? capacityKg = 1000)
    {
        var data = new { plate, capacityKg, model = "Volvo FH", driverId, status = "InYard" };
        using var response = await client.PostAsJsonAsync("/api/trucks", data);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    protected async Task<Trip> PlanTrip(int truckId, string destination)
    {
        var plan = new { origin = "Campinas", destination };
        using var response = await client.PostAsJsonAsync($"/api/trucks/{truckId}/trips", plan);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Trip>())!;
    }

    protected async Task<HttpClient> Login(string role)
    {
        var account = new { username = "segundo", role, password };
        (await client.PostAsJsonAsync("/api/admin/users", account)).EnsureSuccessStatusCode();
        var http = NewClient();
        await Session(http);
        (await http.PostAsJsonAsync("/api/session/login", account)).EnsureSuccessStatusCode();
        await Session(http);
        return http;
    }

    protected async Task Move(int id, string type) =>
        (await client.PostAsJsonAsync("/api/movements/" + type, new { truckId = id })).EnsureSuccessStatusCode();

    protected HttpClient NewClient() =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    protected static async Task<JsonElement> Session(HttpClient http)
    {
        var session = await http.GetFromJsonAsync<JsonElement>("/api/session");
        http.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        http.DefaultRequestHeaders.Add("X-CSRF-TOKEN", session.GetProperty("token").GetString());
        return session;
    }

    public async Task InitializeAsync()
    {
        var session = await Session(client);
        Assert.True(session.GetProperty("setup").GetBoolean());
        var path = Path.Combine(root.FullName, "data", "first-access.txt");
        var code = await File.ReadAllTextAsync(path);
        using var response = await client.PostAsJsonAsync("/api/session/setup", new { code, username = "admin", password });
        response.EnsureSuccessStatusCode();
        Assert.False(File.Exists(path));
        Assert.Equal(Roles.Admin, (await Session(client)).GetProperty("role").GetString());
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await factory.DisposeAsync();
        root.Delete(recursive: true);
    }
}
