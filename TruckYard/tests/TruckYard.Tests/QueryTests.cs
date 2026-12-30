using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Services;

namespace TruckYard.Tests;

public sealed class QueryTests : IAsyncLifetime
{
    private sealed class ReadCounter : DbCommandInterceptor
    {
        public int Count { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)) Count++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private readonly ReadCounter reads = new();
    private readonly AppDbContext db;

    public QueryTests()
    {
        db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").AddInterceptors(reads).Options);
    }

    public async Task InitializeAsync()
    {
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        db.Trucks.Add(new Truck { Id = 1, Plate = "ABC1234", IsInYard = true, Status = TruckStatus.InYard });
        await db.SaveChangesAsync();
        reads.Count = 0;
    }

    public Task DisposeAsync() => db.DisposeAsync().AsTask();

    [Fact]
    public async Task UnfilteredPageReusesFleetCountAndFilteredPageCountsOnlyMatches()
    {
        var fleet = new FleetQuery(db);
        var all = await fleet.Page("all", null, "   ", 1, 25, default);
        Assert.Equal(2, reads.Count);
        Assert.Equal(1, JsonSerializer.SerializeToElement(all).GetProperty("Total").GetInt32());

        reads.Count = 0;
        var filtered = await fleet.Page("all", TruckStatus.InTransit, null, 1, 25, default);
        Assert.Equal(3, reads.Count);
        Assert.Equal(0, JsonSerializer.SerializeToElement(filtered).GetProperty("Total").GetInt32());
    }

    [Fact]
    public async Task DeletionLoadsTruckAndAllRestrictionsInOneRead()
    {
        var trucks = new TruckService(db, new MovementService(db));
        var version = db.Trucks.Local.Single().Version;
        db.ChangeTracker.Clear();
        var result = await trucks.Delete(1, version);
        Assert.Null(result.Failure);
        Assert.Equal(1, reads.Count);
        Assert.False(await db.Trucks.AnyAsync());
        Assert.Equal(FailureKind.Missing, (await trucks.Delete(1, version)).Failure!.Kind);
    }

    [Theory]
    [InlineData("movement", "movimentações")]
    [InlineData("trip", "viagens")]
    [InlineData("cargo", "cargas ou notas fiscais")]
    [InlineData("document", "cargas ou notas fiscais")]
    [InlineData("maintenance", "manutenção")]
    [InlineData("transit", "em trânsito")]
    public async Task DeletionPreservesEveryHistoryRestriction(string kind, string reason)
    {
        switch (kind)
        {
            case "movement":
                db.Movements.Add(new Movement { TruckId = 1, Type = MovementType.Entry });
                db.Trips.Add(new Trip { TruckId = 1 });
                break;
            case "trip":
                db.Trips.Add(new Trip { TruckId = 1, CompletedAt = DateTime.UtcNow });
                break;
            case "cargo":
                db.Cargos.Add(new Cargo { TruckId = 1, Description = "Caixas", WeightKg = 100 });
                break;
            case "document":
                db.Nfes.Add(new Nfe { TruckId = 1, FileName = "nota.xml", FilePath = "nota" });
                break;
            case "maintenance":
                db.Maintenance.Add(new MaintenanceRecord { TruckId = 1, FinishedAt = DateTime.UtcNow });
                break;
            case "transit":
                (await db.Trucks.FindAsync(1))!.Status = TruckStatus.InTransit;
                break;
        }
        await db.SaveChangesAsync();
        var version = db.Trucks.Local.Single().Version;
        db.ChangeTracker.Clear();
        reads.Count = 0;
        var result = await new TruckService(db, new MovementService(db)).Delete(1, version);
        Assert.Equal(FailureKind.Conflict, result.Failure!.Kind);
        Assert.Contains(reason, result.Failure.Message);
        Assert.Equal(1, reads.Count);
        Assert.True(await db.Trucks.AnyAsync());
    }

    [Fact]
    public async Task DispatchUsesOnlyCompletedTripsWithTheSameStopsAndActiveExpenses()
    {
        var truck = (await db.Trucks.FindAsync(1))!;
        truck.Driver = new Driver { Name = "Ana", LicenseExpiresOn = Driver.Today.AddDays(1) };
        truck.CapacityKg = 500;
        truck.OdometerKm = 100;
        truck.NextServiceKm = 400;
        var now = DateTime.UtcNow;
        for (var i = 1; i <= 5; i++)
        {
            db.Trips.Add(new Trip { Id = i, TruckId = 1, Origin = "Itu", Destination = "Santos",
                DepartedAt = now.AddDays(-3), CompletedAt = now.AddDays(-1) });
            db.Cargos.Add(new Cargo { TruckId = 1, TripId = i, Destination = i == 4 ? "Campinas" : "Salto",
                Description = "Peças", WeightKg = 10, ReleasedAt = now });
            db.TripExpenses.Add(new TripExpense { TripId = i, Receipt = $"VIA {i}", OperationId = Guid.NewGuid(),
                Amount = 100 * i, Category = "Toll", RecordedAt = now, ReversedAt = i == 5 ? now : null });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var service = new DispatchPlanner(db, new InsightsQuery(db));
        var request = new DispatchRequest("ITU", "Santos", [new("Salto/SP", 5)], Revenue: 400);
        var plan = (await service.Simulate(request, default)).Value!;
        Assert.Equal(new DispatchEstimate(200, 200, 50, 3), plan.Estimate);
        Assert.NotNull(plan.Vehicle);
        var other = (await service.Simulate(request with { Loads = [new("Campinas", 10)] }, default)).Value!;
        Assert.Equal(new DispatchEstimate(null, null, null, 1), other.Estimate);
        var far = (await service.Simulate(request with { RoadKm = 300, CostPerKm = 3 }, default)).Value!;
        Assert.Null(far.Vehicle);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ReferenceRouteMatchesAccentsAndDirectionAndUsesOnlyTheLatestTenTrips()
    {
        var now = DateTime.UtcNow;
        var truck = (await db.Trucks.FindAsync(1))!;
        truck.Driver = new Driver { Name = "Ana", LicenseExpiresOn = Driver.Today.AddDays(10) };
        truck.CapacityKg = 500;
        truck.OdometerKm = 100;
        truck.NextServiceKm = 5000;
        for (int i = 1; i <= 14; i++)
        {
            var (origin, destination) = i switch
            {
                1 => (" São Paulo ", "ITU"),
                13 => ("Itu", "São Paulo"),
                14 => ("Sao Paulo", "Itu"),
                _ => ("SÃO PAULO", " itu ")
            };
            db.Trips.Add(new Trip { Id = i, TruckId = 1, Origin = origin, Destination = destination,
                DepartedAt = now.AddDays(-2), CompletedAt = now.AddDays(-1), StartKm = 100, EndKm = 100 + i });
            db.TripExpenses.Add(new TripExpense { TripId = i, Receipt = $"VIA {i}", OperationId = Guid.NewGuid(),
                Amount = 10 * i, Category = "Toll", RecordedAt = now });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var query = new InsightsQuery(db);
        var response = JsonSerializer.SerializeToElement(await query.Suggestions(500, 1, default));
        var candidate = Assert.Single(response.GetProperty("Matches").EnumerateArray());
        Assert.Equal(12, candidate.GetProperty("RouteTrips").GetInt32());
        Assert.Equal(75, candidate.GetProperty("Costs").GetProperty("Median").GetDecimal());
        Assert.Equal(7.5m, response.GetProperty("Distance").GetProperty("Median").GetDecimal());
        Assert.Empty(db.ChangeTracker.Entries());
        var report = await query.Report(default);
        Assert.Equal(3, report.Routes.Count);
        Assert.Equal(75, report.Routes.Single(r => r.Trips == 12).Estimate.Median);
    }
}
