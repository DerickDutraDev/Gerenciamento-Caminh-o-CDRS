using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Controllers;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;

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
        var truck = new Truck { Plate = "ABC-1234", IsInYard = true };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        var trips = new TripsController(db);
        var movements = new MovementsController(db);
        var cargo = new CargoController(db);
        var route = new TripsController.Plan(" Campinas ", " Santos ");
        var created = Assert.IsType<OkObjectResult>(await trips.Create(truck.Id, route));
        var first = Assert.IsType<Trip>(created.Value);
        Assert.Equal("Campinas", first.Origin);
        Assert.Equal("Santos", first.Destination);
        Assert.IsType<ConflictObjectResult>(await trips.Create(truck.Id, route));

        var exit = new MovementExitDto { TruckId = truck.Id };
        Assert.IsType<OkObjectResult>(await movements.RegisterExit(exit));
        Assert.IsType<ConflictObjectResult>(await movements.RegisterExit(exit));
        Assert.IsType<OkObjectResult>(await movements.RegisterEntry(new MovementEntryDto { TruckId = truck.Id }));
        db.ChangeTracker.Clear();

        Assert.Null(await db.OpenTripIdAsync(truck.Id));
        var closed = await db.Trips.SingleAsync();
        var history = await db.Movements.OrderBy(m => m.Id).ToListAsync();
        Assert.Equal(2, history.Count);
        Assert.Equal(history[0].Timestamp, closed.DepartedAt);
        Assert.Equal(history[1].Timestamp, closed.CompletedAt);

        var planned = Assert.IsType<OkObjectResult>(await trips.Create(truck.Id, route));
        var next = Assert.IsType<Trip>(planned.Value);
        Assert.NotEqual(closed.Id, next.Id);
        var request = new CargoCreateDto { TruckId = truck.Id, Description = "Paletes", WeightKg = 50 };
        Assert.IsType<OkObjectResult>(await cargo.AddCargo(request));
        db.ChangeTracker.Clear();

        var list = Assert.IsType<OkObjectResult>(await cargo.GetCargoByTruck(truck.Id));
        var item = Assert.Single(Assert.IsAssignableFrom<IEnumerable<CargoDto>>(list.Value));
        Assert.Equal(next.Id, item.TripId);
    }

    [Fact]
    public async Task FailedMovementInsertRollsBackTruckAndTripChanges()
    {
        var truck = new Truck { Plate = "ABC-1234", IsInYard = true, Status = TruckStatus.InYard };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        db.Trips.Add(new Trip { TruckId = truck.Id, Origin = "CD", Destination = "Loja" });
        await db.SaveChangesAsync();

        // Reproduz uma falha de gravação sem trocar o provedor ou simular o DbContext.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER reject_movement BEFORE INSERT ON Movements
            BEGIN SELECT RAISE(ABORT, 'movement rejected'); END;
            """);
        var controller = new MovementsController(db);
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            controller.RegisterExit(new MovementExitDto { TruckId = truck.Id }));
        db.ChangeTracker.Clear();

        Assert.Empty(db.Movements);
        Assert.Null((await db.Trips.SingleAsync()).DepartedAt);
        var saved = await db.Trucks.SingleAsync();
        Assert.True(saved.IsInYard);
        Assert.Equal(TruckStatus.InYard, saved.Status);
    }
}
