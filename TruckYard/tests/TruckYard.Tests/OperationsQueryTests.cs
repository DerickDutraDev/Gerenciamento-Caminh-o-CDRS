using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TruckYard.Data;
using TruckYard.Models;

namespace TruckYard.Tests;

public class OperationsQueryTests : ApiTest
{
    private Task<JsonElement> Read(string path) => client.GetFromJsonAsync<JsonElement>("/api/operations/" + path);

    [Fact]
    public async Task LateReturnAndOpenDeliveryHaveIndependentLifetimes()
    {
        var id = await RegisterVehicle("DEF1234", await AddDriver());
        var trip = await PlanTrip(id, "São Paulo");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var route = (await db.Trips.FindAsync(trip.Id))!;
        route.ExpectedReturnAt = DateTime.UtcNow.AddHours(-1);
        var cargo = new Cargo { TruckId = id, TripId = trip.Id, WeightKg = 5, Description = "Caixas" };
        db.Cargos.Add(cargo);
        await db.SaveChangesAsync();
        Assert.Equal(0, (await Read("pending")).GetProperty("total").GetInt32());

        var move = new { truckId = id, expectedTripId = trip.Id, delayReason = "Chuva" };
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(id, move))).EnsureSuccessStatusCode();
        var queue = await Read("pending");
        Assert.Equal(2, queue.GetProperty("total").GetInt32());
        Assert.Equal("late", queue.GetProperty("items")[0].GetProperty("kind").GetString());
        Assert.Equal(1, queue.GetProperty("counts").GetProperty("delivery").GetInt32());
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(id, move))).EnsureSuccessStatusCode();
        var delivery = Assert.Single((await Read("pending")).GetProperty("items").EnumerateArray());
        Assert.Equal("delivery", delivery.GetProperty("kind").GetString());
        Assert.Equal(trip.Id, delivery.GetProperty("tripId").GetInt32());

        var result = new { truckId = id, tripId = trip.Id, outcome = "Delivered", deliveredKg = 5 };
        (await client.PutAsJsonAsync($"/api/cargo/{cargo.Id}/delivery", result)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await Read("pending")).GetProperty("total").GetInt32());
        var history = await Read($"history/{id}");
        Assert.Equal(new[] { "deliveryResult", "entry", "exit" },
            history.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("kind").GetString()));
    }

    [Fact]
    public async Task FiltersKeepGlobalCountsAndExcludeValidLicensesAndCancelledTrips()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Drivers.AddRange(new Driver { Name = "Sem validade" },
            new Driver { Name = "Vence hoje", LicenseExpiresOn = Driver.Today },
            new Driver { Name = "Vencida", LicenseExpiresOn = Driver.Today.AddDays(-1) });
        var truck = new Truck { Plate = "XYZ9876", OdometerKm = 1000, NextServiceKm = 1000 };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        var trip = new Trip { TruckId = truck.Id, Origin = "CD", Destination = "Loja" };
        Assert.Null(trip.Cancel(DateTime.UtcNow, "Cliente ausente"));
        db.Cargos.Add(new Cargo { TruckId = truck.Id, Trip = trip, Description = "Carga" });
        await db.SaveChangesAsync();
        var data = await Read("pending?kind=license");
        Assert.Equal(2, data.GetProperty("total").GetInt32());
        Assert.Equal(1, data.GetProperty("counts").GetProperty("maintenance").GetInt32());
        Assert.Equal(3, (await Read("pending")).GetProperty("total").GetInt32());
        Assert.Equal("cancel", (await Read($"history/{truck.Id}")).GetProperty("items")[0].GetProperty("kind").GetString());
    }

    [Fact]
    public async Task SearchFindsDocumentsRoutesAndVehiclesWithoutExposingStoragePaths()
    {
        var id = await RegisterVehicle("ABC-1234");
        var trip = await PlanTrip(id, "São Paulo");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Nfes.Add(new Nfe { TruckId = id, TripId = trip.Id, FileName = "pedido.xml",
            Recipient = "Comércio", AccessKey = InvoiceTests.Key, FilePath = "private.xml" });
        db.Drivers.AddRange(Enumerable.Range(1, 21).Select(i => new Driver { Name = "João " + i }));
        await db.SaveChangesAsync();

        foreach (var q in new[] { "abc1234", "SÃO", "#" + trip.Id, "pedido", "COMÉRCIO", InvoiceTests.Key })
        {
            var data = await Read("search?q=" + Uri.EscapeDataString(q));
            var item = Assert.Single(data.GetProperty("items").EnumerateArray());
            Assert.Equal(id, item.GetProperty("truckId").GetInt32());
            Assert.DoesNotContain("private.xml", data.ToString());
        }
        var last = await Read("search?q=joão&page=9999");
        Assert.Equal(21, last.GetProperty("total").GetInt32());
        Assert.Equal(2, last.GetProperty("page").GetInt32());
        Assert.Single(last.GetProperty("items").EnumerateArray());
        Assert.Equal(0, (await Read("search?q=%25")).GetProperty("total").GetInt32());
    }

    [Theory]
    [InlineData("search?q=%20", 400)]
    [InlineData("pending?kind=other", 400)]
    [InlineData("pending?page=0", 400)]
    [InlineData("history/777", 404)]
    public async Task ValidatesPageAndScope(string path, int status)
    {
        using var response = await client.GetAsync("/api/operations/" + path);
        Assert.Equal((HttpStatusCode)status, response.StatusCode);
    }
}
