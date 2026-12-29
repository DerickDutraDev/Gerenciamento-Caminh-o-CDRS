using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Security;

namespace TruckYard.Tests;

public class ApiProblemTests : ApiTest
{
    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)status, body.GetProperty("status").GetInt32());
        Assert.Equal(code, body.GetProperty("code").GetString());
        foreach (var key in new[] { "title", "detail", "traceId" })
            Assert.False(string.IsNullOrWhiteSpace(body.GetProperty(key).GetString()));
        return body;
    }

    [Fact]
    public async Task MissingSessionAndInvalidTokenHaveStructuredErrors()
    {
        using var guest = NewClient();
        await Problem(await guest.GetAsync("/api/trucks"), HttpStatusCode.Unauthorized, "unauthorized");
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        await Problem(await client.PostAsync("/api/session/logout", null), HttpStatusCode.BadRequest, "invalid_request");
    }

    [Fact]
    public async Task MissingPermissionProducesAnApiErrorButPagesStillRedirect()
    {
        var account = new { username = "leitor", role = Roles.Manager, password };
        (await client.PostAsJsonAsync("/api/admin/users", account)).EnsureSuccessStatusCode();
        using var reader = NewClient();
        await Session(reader);
        (await reader.PostAsJsonAsync("/api/session/login", account)).EnsureSuccessStatusCode();
        await Problem(await reader.GetAsync("/api/admin/users"), HttpStatusCode.Forbidden, "forbidden");
        Assert.Equal(HttpStatusCode.Redirect, (await reader.GetAsync("/admin.html")).StatusCode);
    }

    [Fact]
    public async Task InvalidInputPreservesFieldErrors()
    {
        var response = await client.PostAsJsonAsync("/api/drivers", new { name = "Ana", licenseExpiresOn = "??" });
        var problem = await Problem(response, HttpStatusCode.BadRequest, "invalid_request");
        Assert.Contains("licenseExpiresOn", problem.GetProperty("errors").GetRawText());
    }

    [Fact]
    public async Task DuplicatePlatePreservesTheBusinessMessage()
    {
        var truck = new { plate = "ABC1234", model = "Volvo", status = "InYard" };
        (await client.PostAsJsonAsync("/api/trucks", truck)).EnsureSuccessStatusCode();
        var response = await client.PostAsJsonAsync("/api/trucks", truck);
        var problem = await Problem(response, HttpStatusCode.Conflict, "conflict");
        Assert.Equal("Placa já cadastrada.", problem.GetProperty("detail").GetString());
    }

    [Theory]
    [InlineData("/api/unknown")]
    [InlineData("/api/trucks/900")]
    public async Task UnknownRoutesAndMissingRecordsHaveTheSameContract(string url)
    {
        await Problem(await client.GetAsync(url), HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task RequestsForMissingTrucksAndUnsupportedFormatsAreDistinguishable()
    {
        var update = await client.PutAsJsonAsync("/api/trucks/999", new { status = "InYard" });
        var missing = await Problem(update, HttpStatusCode.NotFound, "not_found");
        Assert.Equal("Caminhão não encontrado.", missing.GetProperty("detail").GetString());
        await Problem(await client.PatchAsync("/api/trucks/999", null), HttpStatusCode.MethodNotAllowed, "method_not_allowed");
        var text = await client.PostAsync("/api/trucks", new StringContent("texto"));
        await Problem(text, HttpStatusCode.UnsupportedMediaType, "unsupported_media_type");
    }

    [Fact]
    public async Task DriverNameCannotChangeUntilTheTruckReturns()
    {
        var driverId = await AddDriver();
        var truck = new { plate = "ABC1234", model = "Volvo", status = "InYard", driverId };
        var created = await client.PostAsJsonAsync("/api/trucks", truck);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        await Move(id, "exit");
        var data = new { expectedVersion = await DriverVersion(driverId), name = "Outra pessoa", licenseExpiresOn = Driver.Today.AddYears(1) };
        var edit = await client.PutAsJsonAsync($"/api/drivers/{driverId}", data);
        var problem = await Problem(edit, HttpStatusCode.Conflict, "conflict");
        Assert.Contains("retorno", problem.GetProperty("detail").GetString());
        await Problem(await client.DeleteAsync($"/api/trucks/{id}?expectedVersion={await TruckVersion(id)}"), HttpStatusCode.Conflict, "conflict");
    }

    [Fact]
    public async Task LateReturnPromptsForAReasonOnBothEndpoints()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var truck = new Truck { Plate = "ABC1234", Status = TruckStatus.InTransit };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        db.Trips.Add(new Trip { TruckId = truck.Id, DepartedAt = DateTime.UtcNow.AddHours(-2),
            ExpectedReturnAt = DateTime.UtcNow.AddHours(-1) });
        await db.SaveChangesAsync();

        var entry = await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(truck.Id));
        await Problem(entry, HttpStatusCode.BadRequest, "delay_reason");
        var update = await client.PutAsJsonAsync($"/api/trucks/{truck.Id}", await TruckCommand(truck.Id, new { status = "InYard" }));
        await Problem(update, HttpStatusCode.BadRequest, "delay_reason");
        Assert.Empty(db.Movements);
    }

    [Fact]
    public async Task UnexpectedFailuresDoNotExposeDatabaseDetails()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_truck BEFORE INSERT ON Trucks
            BEGIN SELECT RAISE(ABORT, 'internal database details'); END;
            """);
        var response = await client.PostAsJsonAsync("/api/trucks", new { plate = "ABC1234", model = "Volvo", status = "InYard" });
        var problem = await Problem(response, HttpStatusCode.InternalServerError, "internal_error");
        Assert.DoesNotContain("internal database details", problem.GetRawText());
        Assert.Empty(db.Trucks);
    }
}
