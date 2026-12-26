using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TruckYard.Api;
using TruckYard.Data;
using TruckYard.Models;

namespace TruckYard.Tests;

public class FleetPageTests : ApiTest
{
    private Task<JsonElement> Page(string query) =>
        client.GetFromJsonAsync<JsonElement>("/api/trucks/page?" + query);

    [Fact]
    public async Task StablePagesIncludeTiesAndKeepTotalsIndependentOfFilters()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        for (var i = 1; i <= 30; i++)
            db.Trucks.Add(new Truck
            {
                Plate = $"ABC-{i:0000}", LastUpdate = now,
                Status = i == 1 ? TruckStatus.InTransit : TruckStatus.Loading, IsInYard = i != 1,
                DriverName = i == 2 ? "João Luís" : ""
            });
        await db.SaveChangesAsync();

        var first = await Page("scope=yard");
        var last = await Page("scope=yard&page=2");
        var rows = first.GetProperty("items").EnumerateArray().Concat(last.GetProperty("items").EnumerateArray());
        Assert.Equal(25, first.GetProperty("items").GetArrayLength());
        Assert.Equal(29, rows.Select(t => t.GetProperty("id").GetInt32()).Distinct().Count());
        Assert.Equal(2, (await Page("scope=yard&page=2147483647")).GetProperty("page").GetInt32());
        foreach (var term in new[] { "abc%200002", "abc-0002", "JO%C3%83O", "lu%C3%ADs" })
        {
            var filtered = await Page($"status=Loading&q={term}");
            Assert.Equal(1, filtered.GetProperty("total").GetInt32());
            Assert.Equal("ABC-0002", filtered.GetProperty("items")[0].GetProperty("plate").GetString());
            Assert.Equal(29, filtered.GetProperty("totals").GetProperty("loading").GetInt32());
            Assert.Equal(1, filtered.GetProperty("totals").GetProperty("transit").GetInt32());
        }
        Assert.Equal(0, (await Page("q=%25")).GetProperty("total").GetInt32());
        Assert.Equal(1, (await Page("scope=outside")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task EmptyFleetAndInvalidParameters()
    {
        var result = await Page("scope=transit");
        Assert.Equal(0, result.GetProperty("totals").GetProperty("fleet").GetInt32());
        Assert.Equal(0, result.GetProperty("items").GetArrayLength());
        foreach (var query in new[] { "page=0", "size=101", "size=-1", "scope=other", "status=unknown", "q=" + new string('a', 101) })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/trucks/page?" + query)).StatusCode);
    }

    [Fact]
    public async Task MetricsCountFailedRequests()
    {
        using var invalid = await client.GetAsync("/api/trucks/page?page=-1");
        var result = await client.GetFromJsonAsync<ApiSnapshot>("/api/admin/performance");
        Assert.NotNull(result);
        Assert.True(result.Requests > 0);
        Assert.Equal(1, result.ClientErrors);
        Assert.Equal(0, result.ServerErrors);
    }

    [Fact]
    public void ConcurrentMeasurementsKeepErrorsAndLatencySeparate()
    {
        var metrics = new ApiMetrics();
        Parallel.For(0, 1000, _ =>
        {
            metrics.Record(500, 500);
            metrics.Record(400, 100);
            metrics.Record(200, 0);
        });
        var values = metrics.Snapshot();
        Assert.Equal(3000, values.Requests);
        Assert.Equal(1000, values.ClientErrors);
        Assert.Equal(1000, values.ServerErrors);
        Assert.Equal(1000, values.Slow);
        Assert.Equal(200, values.AverageMs);
        Assert.Equal(500, values.MaxMs);
    }
}
