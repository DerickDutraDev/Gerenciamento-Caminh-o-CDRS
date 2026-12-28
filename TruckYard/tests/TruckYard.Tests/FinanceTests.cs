using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Security;
using TruckYard.Services;

namespace TruckYard.Tests;

public class FinanceRuleTests
{
    [Fact]
    public void ProfitAndWeightedMarginUseCompletedTripsWithKnownFreight()
    {
        var today = new DateOnly(2026, 10, 10);
        TripBalance[] trips = [
            new(100, 50, 150, true, today, today),
            new(900, 900, 450, true, today.AddDays(-1), today),
            new(null, 0, 300, true, null, today),
            new(500, 0, 600, false, today.AddDays(-1), today)];
        var totals = FinanceTotals.Calculate(trips);
        Assert.Equal(2, totals.Included);
        Assert.Equal(1, totals.Losses);
        Assert.Equal(400, totals.Profit);
        Assert.Equal(40, totals.Margin);
        Assert.Equal(500, totals.Overdue);
        Assert.Equal(550, totals.Outstanding);
        Assert.False(trips[0].Overdue);
        Assert.Null(trips[2].Margin);
        Assert.Null(trips[3].Profit);
        Assert.Null(FinanceTotals.Calculate([]).Margin);
    }

    [Fact]
    public async Task MigrationKeepsExistingExpensesActiveWithoutCreatingFreight()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync("20261227153007_TrackTripCosts");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Trucks (Id, Plate, Model, DriverName, IsInYard, Status)
                VALUES (1, 'ABC1234', 'FH', '', 1, 1);
            INSERT INTO Trips (Id, TruckId, Origin, Destination, DepartedAt, CompletedAt, EstimatedFromHistory)
                VALUES (1, 1, 'CD', 'Santos', '2026-01-01', '2026-01-02', 0);
            INSERT INTO TripExpenses (TripId, OperationId, Category, Receipt, Amount, RecordedAt)
                VALUES (1, '9825732A-B298-47AC-9341-1527C713D28E', 'Toll', 'VIA 001', '17.89', '2026-01-01');
            """);
        await db.Database.MigrateAsync();
        var expense = await db.TripExpenses.SingleAsync();
        Assert.Null(expense.ReversedAt);
        Assert.Equal(17.89m, expense.Amount);
        Assert.False(await db.Freights.AnyAsync());
        Assert.False(await db.FreightPayments.AnyAsync());
    }

    [Fact]
    public void DepartureMonthUsesYardTimeEvenAcrossNewYear()
    {
        var midnight = YardCalendar.StartOfYear(2026);
        Assert.Equal(new DateOnly(2025, 12, 31), YardCalendar.Date(midnight.AddSeconds(-1)));
        Assert.Equal(new DateOnly(2026, 1, 1), YardCalendar.Date(midnight));
    }
}

public class FinanceTests : ApiTest
{
    private async Task<Trip> Depart()
    {
        var truck = await RegisterVehicle("ABC1234", await AddDriver());
        var trip = await PlanTrip(truck, "Santos");
        await Move(truck, "exit");
        return trip;
    }

    private static FreightRequest Invoice(Trip t) => new(t.TruckId, "Loja Sul", 100, Driver.Today.AddDays(5));

    [Fact]
    public async Task ConcurrentReceiptsCannotOverpayAndReplaysSurviveSettlement()
    {
        using var second = await Login(Roles.Operator);
        var trip = await Depart();
        var path = $"/api/finance/{trip.Id}";
        var invoice = Invoice(trip);
        (await client.PutAsJsonAsync(path + "/freight", invoice)).EnsureSuccessStatusCode();
        (await second.PutAsJsonAsync(path + "/freight", invoice)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await second.PutAsJsonAsync(path + "/freight", invoice with { Amount = 200 })).StatusCode);
        var partial = new PaymentRequest(trip.TruckId, Guid.NewGuid(), "Pix 01", 40.25m);
        path += "/payments";
        var replies = await Task.WhenAll(client.PostAsJsonAsync(path, partial), second.PostAsJsonAsync(path, partial));
        Assert.All(replies, r => r.EnsureSuccessStatusCode());
        Assert.Equal(await replies[0].Content.ReadAsStringAsync(), await replies[1].Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await second.PostAsJsonAsync(path,
            partial with { Reference = " PIX   01 ", OperationId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path, partial with { Amount = 10 })).StatusCode);

        var open = await client.GetFromJsonAsync<JsonElement>("/api/finance/receivables");
        Assert.Equal(59.75m, open.GetProperty("outstanding").GetDecimal());
        var last = new PaymentRequest(trip.TruckId, Guid.NewGuid(), "Pix 02", 59.75m);
        replies = await Task.WhenAll(client.PostAsJsonAsync(path, last),
            second.PostAsJsonAsync(path, last with { Reference = "Pix 03", OperationId = Guid.NewGuid() }));
        Assert.Single(replies, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(replies, r => r.IsSuccessStatusCode);
        (await client.PostAsJsonAsync(path, partial)).EnsureSuccessStatusCode();
        open = await client.GetFromJsonAsync<JsonElement>("/api/finance/receivables");
        Assert.Empty(open.GetProperty("trips").EnumerateArray());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(2, await db.AuditEvents.CountAsync(a => a.Action == "Recebimento registrado" && a.TripId == trip.Id));
        Assert.Equal(1, await db.AuditEvents.CountAsync(a => a.Action == "Frete registrado"));
    }

    [Fact]
    public async Task ReversalRequiresAdminPreservesOriginalAndRemovesCostAndLitersOnce()
    {
        using var second = await Login(Roles.Operator);
        var trip = await Depart();
        await Move(trip.TruckId, "entry");
        (await client.PutAsJsonAsync($"/api/finance/{trip.Id}/freight", Invoice(trip))).EnsureSuccessStatusCode();
        var path = $"/api/costs/{trip.Id}/expenses";
        var expense = new ExpenseRequest(trip.TruckId, Guid.NewGuid(), "Fuel", "Posto 1", 150, 30);
        var response = await client.PostAsJsonAsync(path, expense);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var reverse = $"{path}/{id}/reversal";
        var reason = new { reason = "Valor incorreto" };
        Assert.Equal(HttpStatusCode.Forbidden, (await second.PutAsJsonAsync(reverse, reason)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(reverse, new { reason = " " })).StatusCode);
        var report = await client.GetFromJsonAsync<JsonElement>("/api/finance");
        Assert.Equal(1, report.GetProperty("totals").GetProperty("losses").GetInt32());
        Assert.Equal(-50, report.GetProperty("vehicles")[0].GetProperty("totals").GetProperty("profit").GetDecimal());
        var replies = await Task.WhenAll(client.PutAsJsonAsync(reverse, reason), client.PutAsJsonAsync(reverse, reason));
        Assert.All(replies, r => r.EnsureSuccessStatusCode());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(reverse, new { reason = "Outro" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path, expense)).StatusCode);
        var corrected = expense with { OperationId = Guid.NewGuid(), Amount = 75, Liters = 15 };
        (await client.PostAsJsonAsync(path, corrected)).EnsureSuccessStatusCode();
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/costs/{trip.Id}");
        Assert.Equal(2, detail.GetProperty("expenses").GetArrayLength());
        Assert.Equal(15, detail.GetProperty("totals").GetProperty("liters").GetDecimal());
        report = await client.GetFromJsonAsync<JsonElement>("/api/finance");
        Assert.Equal(25, report.GetProperty("routes")[0].GetProperty("totals").GetProperty("profit").GetDecimal());
        Assert.Equal(12, report.GetProperty("monthly").GetArrayLength());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var audit = await db.AuditEvents.SingleAsync(a => a.Action == "Despesa estornada");
        Assert.Equal(reason.reason, audit.Reason);
        Assert.Equal("admin", audit.Actor);
        Assert.Equal(trip.TruckId, audit.TruckId);
        Assert.Equal(150, (await db.TripExpenses.FindAsync(id))!.Amount);
    }

    [Fact]
    public async Task OutstandingBalancesIncludePriorYearsWithoutInflatingCurrentRevenue()
    {
        var trip = await Depart();
        var year = YardCalendar.Today.Year;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Trips.Where(t => t.Id == trip.Id).ExecuteUpdateAsync(set =>
                set.SetProperty(t => t.DepartedAt, YardCalendar.StartOfYear(year).AddMinutes(-1)));
        }
        var path = $"/api/finance/{trip.Id}";
        var invoice = Invoice(trip) with { DueDate = new DateOnly(year - 1, 12, 31) };
        (await client.PutAsJsonAsync(path + "/freight", invoice)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync(path + "/payments",
            new PaymentRequest(trip.TruckId, Guid.NewGuid(), "Pix", 0.01m))).EnsureSuccessStatusCode();

        var report = await client.GetFromJsonAsync<JsonElement>($"/api/finance?year={year}");
        Assert.Empty(report.GetProperty("trips").EnumerateArray());
        report = await client.GetFromJsonAsync<JsonElement>($"/api/finance?year={year - 1}");
        var december = report.GetProperty("monthly")[11].GetProperty("totals");
        Assert.Equal(0, december.GetProperty("included").GetInt32());
        Assert.Equal(99.99m, december.GetProperty("outstanding").GetDecimal());
        var open = await client.GetFromJsonAsync<JsonElement>("/api/finance/receivables");
        Assert.Equal(99.99m, open.GetProperty("overdue").GetDecimal());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/finance?year=9999")).StatusCode);
    }

    [Fact]
    public async Task ValidatesDepartureDatesAmountsAndRoles()
    {
        var truck = await RegisterVehicle("ABC1234", await AddDriver());
        var trip = await PlanTrip(truck, "Santos");
        var invoice = Invoice(trip);
        var path = $"/api/finance/{trip.Id}/freight";
        var payments = $"/api/finance/{trip.Id}/payments";
        var payment = new PaymentRequest(truck, Guid.NewGuid(), "Pix", 1);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(path, invoice)).StatusCode);
        await Move(truck, "exit");
        using var manager = await Login(Roles.Manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync(path, invoice)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync(payments, payment)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(payments, payment)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path, invoice with { DueDate = Driver.Today.AddDays(-2) })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(path, invoice with { TruckId = truck + 1 })).StatusCode);
        foreach (var amount in new[] { 0m, -1m, 0.001m, 1000000.01m })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path, invoice with { Amount = amount })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(payments, payment with { Amount = amount })).StatusCode);
        }
        var data = await manager.GetFromJsonAsync<JsonElement>("/api/finance");
        Assert.Equal(JsonValueKind.Null, data.GetProperty("totals").GetProperty("profit").ValueKind);
        Assert.Equal(JsonValueKind.Null, data.GetProperty("trips")[0].GetProperty("balance").GetProperty("freight").ValueKind);
    }
}
