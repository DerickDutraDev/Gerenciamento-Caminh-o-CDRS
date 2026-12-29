using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Controllers;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using TruckYard.Services;

namespace TruckYard.Tests;

public class YardPersistenceTests : IDisposable
{
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:")
        .Options);

    public YardPersistenceTests()
    {
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
    }

    public void Dispose() => db.Dispose();

    [Fact]
    public async Task OnlyTheOpenTripReceivesCargoAndMovementTimestamps()
    {
        var truck = new Truck { Plate = "ABC-1234", CapacityKg = 1000, Driver = new Driver { Name = "Ana", LicenseExpiresOn = Driver.Today }, IsInYard = true };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        var trips = new TripsController(db, new TripService(db));
        var movements = new MovementsController(db, new MovementService(db));
        var cargo = new CargoController(db, new CargoService(db));
        var route = new Plan(" Campinas ", " Santos ", OperationId: Guid.NewGuid(), ExpectedVersion: truck.Version);
        var created = Assert.IsType<OkObjectResult>(await trips.Create(truck.Id, route));
        var first = Assert.IsType<Trip>(created.Value);
        Assert.Equal("Campinas", first.Origin);
        Assert.Equal("Santos", first.Destination);
        Assert.IsType<ConflictObjectResult>(await trips.Create(truck.Id, route with { OperationId = Guid.NewGuid() }));

        var exit = MovementRequest.For(truck, first.Id);
        Assert.IsType<OkObjectResult>(await movements.RegisterExit(exit));
        var inTransit = await db.Trucks.AsNoTracking().SingleAsync();
        Assert.IsType<ConflictObjectResult>(await movements.RegisterExit(MovementRequest.For(inTransit, first.Id)));
        Assert.IsType<OkObjectResult>(await movements.RegisterEntry(MovementRequest.For(inTransit, first.Id)));
        db.ChangeTracker.Clear();

        Assert.Null(await db.OpenTripIdAsync(truck.Id));
        var closed = await db.Trips.SingleAsync();
        var history = await db.Movements.OrderBy(m => m.Id).ToListAsync();
        Assert.Equal(2, history.Count);
        Assert.Equal(history[0].Timestamp, closed.DepartedAt);
        Assert.Equal(history[1].Timestamp, closed.CompletedAt);

        var planned = Assert.IsType<OkObjectResult>(await trips.Create(truck.Id, route with { OperationId = Guid.NewGuid(), ExpectedVersion = await db.Trucks.Select(t => t.Version).SingleAsync() }));
        var next = Assert.IsType<Trip>(planned.Value);
        Assert.NotEqual(closed.Id, next.Id);
        var request = new CargoCreateDto { OperationId = Guid.NewGuid(), ExpectedTripId = next.Id, TruckId = truck.Id, Description = "Paletes", WeightKg = 50 };
        Assert.IsType<OkObjectResult>(await cargo.AddCargo(request));
        db.ChangeTracker.Clear();

        var list = Assert.IsType<OkObjectResult>(await cargo.GetCargoByTruck(truck.Id));
        var item = Assert.Single(Assert.IsAssignableFrom<IEnumerable<CargoDto>>(list.Value));
        Assert.Equal(next.Id, item.TripId);
    }

    [Fact]
    public async Task StaleCommandsCannotAffectADifferentTrip()
    {
        var truck = new Truck { Plate = "ABC1234", Status = TruckStatus.InTransit };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        var trip = new Trip { TruckId = truck.Id, DepartedAt = DateTime.UtcNow };
        db.Trips.Add(trip);
        await db.SaveChangesAsync();

        var movements = new MovementsController(db, new MovementService(db));
        var entry = MovementRequest.For(truck, 0);
        Assert.IsType<ConflictObjectResult>(await movements.RegisterEntry(entry));
        entry.ExpectedTripId = trip.Id;
        entry.ExpectedStatus = "Available";
        Assert.IsType<ConflictObjectResult>(await movements.RegisterEntry(entry));
        var cargo = new CargoCreateDto { OperationId = Guid.NewGuid(), TruckId = truck.Id, ExpectedTripId = 0, Description = "Caixas", WeightKg = 50 };
        Assert.IsType<ConflictObjectResult>(await new CargoController(db, new CargoService(db)).AddCargo(cargo));

        db.ChangeTracker.Clear();
        Assert.Empty(db.Cargos);
        Assert.Empty(db.Movements);
        Assert.Null((await db.Trips.SingleAsync()).CompletedAt);
        Assert.False((await db.Trucks.SingleAsync()).IsInYard);
    }

    [Theory]
    [InlineData(0, "Loading", true)]
    [InlineData(42, "InYard", true)]
    [InlineData(42, "Loading", false)]
    [InlineData(null, null, false)]
    public void StateChecksRejectOnlyStaleValues(int? driverId, string? status, bool conflict)
    {
        var truck = new Truck { DriverId = 42, Status = TruckStatus.Loading };
        Assert.Equal(conflict, truck.StateConflict(driverId, status) != null);
    }

    [Fact]
    public async Task RejectedDepartureDoesNotLeavePendingDriverChanges()
    {
        var truck = new Truck { Plate = "ABC1234", Status = TruckStatus.InYard, IsInYard = true };
        db.Add(truck);
        await db.SaveChangesAsync();
        var service = new TruckService(db, new MovementService(db));
        var result = await service.Update(truck.Id, new TruckUpdateDto { ExpectedVersion = truck.Version, ExpectedTripId = 0, ExpectedDriverId = 0, ExpectedStatus = "InYard", DriverName = "Ana", Status = "InTransit" });

        Assert.Equal(FailureKind.Conflict, result.Failure?.Kind);
        Assert.False(db.ChangeTracker.HasChanges());
        var retry = await service.Update(truck.Id, new TruckUpdateDto { ExpectedVersion = truck.Version, ExpectedTripId = 0, ExpectedDriverId = 0, ExpectedStatus = "InYard", Model = "Volvo" });
        Assert.Null(retry.Failure);
        db.ChangeTracker.Clear();
        Assert.Empty(db.Drivers);
        Assert.Empty(db.Movements);
        Assert.True((await db.Trucks.SingleAsync()).IsInYard);
    }

    [Fact]
    public async Task FailedMovementInsertRollsBackTruckAndTripChanges()
    {
        var truck = new Truck { Plate = "ABC-1234", Driver = new Driver { Name = "Ana", LicenseExpiresOn = Driver.Today }, IsInYard = true, Status = TruckStatus.InYard };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        db.Trips.Add(new Trip { TruckId = truck.Id, Origin = "CD", Destination = "Loja" });
        await db.SaveChangesAsync();

        // Reproduz uma falha de gravação sem trocar o provedor ou simular o DbContext.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_movement BEFORE INSERT ON Movements
            BEGIN SELECT RAISE(ABORT, 'movement rejected'); END;
            """);
        var controller = new MovementsController(db, new MovementService(db));
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            controller.RegisterExit(MovementRequest.For(truck, db.Trips.Single().Id)));
        db.ChangeTracker.Clear();

        Assert.Empty(db.Movements);
        Assert.Null((await db.Trips.SingleAsync()).DepartedAt);
        var saved = await db.Trucks.SingleAsync();
        Assert.True(saved.IsInYard);
        Assert.Equal(TruckStatus.InYard, saved.Status);
    }
}
