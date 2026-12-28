using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TruckYard.Security;

namespace TruckYard.Tests;

public class SecurityTests : ApiTest
{
    private static async Task<JsonElement[]> Devices(HttpClient http) =>
        (await http.GetFromJsonAsync<JsonElement[]>("/api/session/devices"))!;

    [Fact]
    public async Task SessionOwnerCanRevokeAnotherBrowserButNotTheCurrentSessionOrAnotherAccount()
    {
        using var browser = NewClient();
        browser.DefaultRequestHeaders.UserAgent.ParseAdd("Firefox/120.0");
        await Session(browser);
        (await browser.PostAsJsonAsync("/api/session/login", new { username = "admin", password })).EnsureSuccessStatusCode();
        await Session(browser);
        var list = await Devices(client);
        Assert.Equal(2, list.Length);
        var other = Assert.Single(list, v => !v.GetProperty("current").GetBoolean());
        Assert.Contains("Firefox", other.GetProperty("device").GetString());
        var current = list[0].GetProperty("id").GetGuid();
        var path = "/api/session/devices/" + other.GetProperty("id").GetGuid();
        using var reader = await Login(Roles.Manager);
        Assert.Single(await Devices(reader));
        (await reader.DeleteAsync(path)).EnsureSuccessStatusCode();
        Assert.Equal(2, (await Devices(browser)).Length);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync("/api/session/devices/" + current)).StatusCode);
        (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
        (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
        Assert.Single(await Devices(client));
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/admin/status")).StatusCode);
    }

    [Fact]
    public async Task FailedLoginLimitPersistsAcrossBrowsersAndOnlyNewestRecoveryCodeUnlocksAccount()
    {
        var account = new { username = "consulta", password, role = Roles.Manager };
        var created = await client.PostAsJsonAsync("/api/admin/users", account);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        var path = "/api/admin/users/" + id + "/recovery";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path, new { currentPassword = "errada" })).StatusCode);
        async Task<string> Issue()
        {
            var response = await client.PostAsJsonAsync(path, new { currentPassword = password });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;
        }
        using var first = NewClient();
        using var second = NewClient();
        await Session(first);
        await Session(second);
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await first.PostAsJsonAsync("/api/session/login",
                new { account.username, password = "incorreta" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.PostAsJsonAsync("/api/session/login", account)).StatusCode);
        var old = await Issue();
        var code = await Issue();
        var request = new { account.username, code, newPassword = password + "Nova" };
        Assert.Equal(HttpStatusCode.BadRequest, (await first.PostAsJsonAsync("/api/session/recover",
            new { account.username, code = old, request.newPassword })).StatusCode);
        var responses = await Task.WhenAll(first.PostAsJsonAsync("/api/session/recover", request),
            second.PostAsJsonAsync("/api/session/recover", request));
        Assert.Single(responses, r => r.IsSuccessStatusCode);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.BadRequest);
        (await second.PostAsJsonAsync("/api/session/login",
            new { account.username, password = request.newPassword })).EnsureSuccessStatusCode();
        Assert.Equal(TimeSpan.FromMinutes(15), factory.Services
            .GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>().Value.TokenLifespan);
    }

    [Fact]
    public async Task PasswordChangeReplacesThisSessionAndEndsOtherBrowsers()
    {
        using var second = NewClient();
        await Session(second);
        (await second.PostAsJsonAsync("/api/session/login", new { username = "admin", password })).EnsureSuccessStatusCode();
        var original = (await Devices(client))[0].GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync("/api/session/password",
            new { currentPassword = password, newPassword = password + "Nova" })).EnsureSuccessStatusCode();
        Assert.NotEqual(original, Assert.Single(await Devices(client)).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/dashboard")).StatusCode);
    }

    [Fact]
    public async Task MonitoringRequiresAdminAndErrorReferencesMatchResponseHeaders()
    {
        var status = await client.GetFromJsonAsync<JsonElement>("/api/admin/status");
        Assert.Equal("Healthy", status.GetProperty("database").GetString());
        Assert.Equal("disabled", status.GetProperty("backup").GetProperty("status").GetString());
        using var guest = NewClient();
        var response = await guest.GetAsync("/api/admin/status");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(problem.GetProperty("traceId").GetString(), response.Headers.GetValues("X-Trace-Id").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }
}
