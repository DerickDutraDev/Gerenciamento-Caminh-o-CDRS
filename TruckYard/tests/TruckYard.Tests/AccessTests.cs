using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TruckYard.Security;

namespace TruckYard.Tests;

public class AccessTests : ApiTest
{
    private async Task<string> Create(string username, string role)
    {
        using var response = await client.PostAsJsonAsync("/api/admin/users", new { username, role, password });
        response.EnsureSuccessStatusCode();
        var user = await response.Content.ReadFromJsonAsync<JsonElement>();
        return user.GetProperty("id").GetString()!;
    }

    private async Task Login(HttpClient http, string username)
    {
        await Session(http);
        using var login = await http.PostAsJsonAsync("/api/session/login", new { username, password });
        login.EnsureSuccessStatusCode();
        await Session(http);
    }

    [Fact]
    public async Task AnonymousRequestsCannotReadDataOrRepeatSetup()
    {
        using var guest = NewClient();
        foreach (var url in new[] { "/api/trucks/page", "/api/admin/performance", "/api/dashboard", "/api/dashboard/report", "/api/admin/audit", "/api/trucks", "/api/nfe/download/1", "/swagger/index.html" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(url)).StatusCode);

        using var negotiation = await guest.PostAsync("/live/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.Unauthorized, negotiation.StatusCode);
        var session = await Session(guest);
        Assert.False(session.GetProperty("setup").GetBoolean());
        using var repeat = await guest.PostAsJsonAsync("/api/session/setup", new { code = "old", username = "admin2", password });
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
    }

    [Theory]
    [InlineData(Roles.Operator, HttpStatusCode.OK)]
    [InlineData(Roles.Manager, HttpStatusCode.Forbidden)]
    public async Task OnlyOperationsCanRegisterTrucks(string role, HttpStatusCode expected)
    {
        await Create("test", role);
        using var http = NewClient();
        await Login(http, "test");

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/admin/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/admin/performance")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await http.GetAsync("/auditoria.html")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.DeleteAsync("/api/trucks/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PutAsJsonAsync("/api/admin/settings", new { name = "Teste" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PutAsJsonAsync("/api/admin/users/1", new { role = Roles.Admin, active = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/admin/users/1/recovery", new { currentPassword = password })).StatusCode);
        var restricted = new { plate = "DEF1234", model = "Volvo", status = "Available", capacityKg = 500 };
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/trucks", restricted)).StatusCode);
        var truck = new { plate = "ABC1234", model = "Volvo", status = "Available" };
        Assert.Equal(expected, (await http.PostAsJsonAsync("/api/trucks", truck)).StatusCode);
    }

    [Fact]
    public async Task ChangingAccessInvalidatesExistingSessions()
    {
        var id = await Create("ana", Roles.Operator);
        using var http = NewClient();
        await Login(http, "ana");
        var url = $"/api/admin/users/{id}";

        (await client.PutAsJsonAsync(url, new { role = Roles.Manager, active = true })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/trucks")).StatusCode);
        await Login(http, "ana");
        (await client.PutAsJsonAsync(url, new { role = Roles.Manager, active = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/trucks")).StatusCode);
        await Session(http);
        using var login = await http.PostAsJsonAsync("/api/session/login", new { username = "ana", password });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task AdminCannotDisableOwnAccountOrAssignUnknownRole()
    {
        var users = await client.GetFromJsonAsync<JsonElement[]>("/api/admin/users");
        var id = Assert.Single(users!).GetProperty("id").GetString();
        var edit = new { role = Roles.Manager, active = false };
        using var update = await client.PutAsJsonAsync($"/api/admin/users/{id}", edit);
        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
        using var invalid = await client.PostAsJsonAsync("/api/admin/users", new { username = "test", password, role = "Outro" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task WritesRequireAntiforgeryTokenAndLogoutEndsAccess()
    {
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var url = "/api/admin/settings";
        var update = new { name = "CD Campinas" };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, update)).StatusCode);
        await Session(client);
        (await client.PutAsJsonAsync(url, update)).EnsureSuccessStatusCode();
        Assert.Equal(update.name, (await Session(client)).GetProperty("yard").GetString());
        (await client.PostAsync("/api/session/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/users")).StatusCode);
    }

    [Fact]
    public async Task ManagerCannotModifyOperationsOrUploadDocuments()
    {
        await Create("gestor", Roles.Manager);
        using var http = NewClient();
        await Login(http, "gestor");
        var report = await http.GetAsync("/api/dashboard/report?from=2026-01-01&until=2026-01-02");
        Assert.Equal(HttpStatusCode.OK, report.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/drivers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/drivers", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PutAsJsonAsync("/api/trucks/1/mileage", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/trucks/1/maintenance", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PutAsJsonAsync("/api/cargo/1/delivery", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PutAsJsonAsync("/api/drivers/1", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/trucks/1/maintenance/1/finish", new { })).StatusCode);
        var forecast = await http.PutAsJsonAsync("/api/trucks/1/trips/1/forecast",
            new { expectedReturnAt = DateTime.UtcNow.AddHours(2) });
        Assert.Equal(HttpStatusCode.Forbidden, forecast.StatusCode);
        var cancel = await http.PostAsJsonAsync("/api/trucks/1/trips/1/cancel", new { reason = "Teste" });
        Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);
        foreach (var url in new[]
        {
            "/api/trucks/1/trips", "/api/cargo", "/api/movements/entry",
            "/api/movements/exit", "/api/admin/users"
        })
        {
            using var response = await http.PostAsJsonAsync(url, new { });
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using var file = new MultipartFormDataContent();
        file.Add(new StringContent("Nota"), "file", "nota.txt");
        using var upload = await http.PostAsync("/api/nfe/upload/1", file);
        Assert.Equal(HttpStatusCode.Forbidden, upload.StatusCode);

        using var edit = await http.PutAsJsonAsync("/api/trucks/1", new { driverName = "Maria" });
        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
    }

    [Fact]
    public async Task ResettingPasswordRevokesSessionsAndRejectsPreviousPassword()
    {
        var id = await Create("operador", Roles.Operator);
        using var http = NewClient();
        await Login(http, "operador");

        var newPassword = password + "Nova";
        using var issue = await client.PostAsJsonAsync($"/api/admin/users/{id}/recovery", new { currentPassword = password });
        issue.EnsureSuccessStatusCode();
        var code = (await issue.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
        using var guest = NewClient();
        await Session(guest);
        var request = new { username = "operador", code, newPassword };
        using var reset = await guest.PostAsJsonAsync("/api/session/recover", request);
        reset.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.PostAsJsonAsync("/api/session/recover", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/dashboard")).StatusCode);
        await Session(http);
        using var rejected = await http.PostAsJsonAsync("/api/session/login", new { username = "operador", password });
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        using var accepted = await http.PostAsJsonAsync("/api/session/login", new { username = "operador", password = newPassword });
        accepted.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task PasswordChangeRequiresCurrentPasswordAndKeepsThisSession()
    {
        var newPassword = password + "Nova";
        using var rejected = await client.PostAsJsonAsync("/api/session/password", new { currentPassword = "errada", newPassword });
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using var changed = await client.PostAsJsonAsync("/api/session/password", new { currentPassword = password, newPassword });
        changed.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/users")).StatusCode);
    }
}
