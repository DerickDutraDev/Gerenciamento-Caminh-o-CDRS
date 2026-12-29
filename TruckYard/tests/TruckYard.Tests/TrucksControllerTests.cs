using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Controllers;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using TruckYard.Services;
using Xunit;

namespace TruckYard.Tests;

public class TrucksControllerTests
{
    private static TrucksController Controller(AppDbContext db) =>
        new(new FleetQuery(db), new TruckService(db, new MovementService(db)));

    private static AppDbContext GetDatabaseContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        var databaseContext = new AppDbContext(options);
        databaseContext.Database.OpenConnection();
        databaseContext.Database.EnsureCreated();
        return databaseContext;
    }

    [Fact]
    public async Task GetAll_ReturnsOkResult_WithListOfTrucks()
    {
        using var dbContext = GetDatabaseContext();
        dbContext.Trucks.Add(new Truck { Id = 1, Plate = "ABC-1234", Model = "Volvo", IsInYard = true });
        dbContext.Trucks.Add(new Truck { Id = 2, Plate = "XYZ-5678", Model = "Scania", IsInYard = false });
        await dbContext.SaveChangesAsync();

        var controller = Controller(dbContext);

        var result = await controller.GetAll();

        var okResult = Assert.IsType<OkObjectResult>(result);
        var returnTrucks = Assert.IsAssignableFrom<IEnumerable<TruckDto>>(okResult.Value);
        Assert.Equal(2, returnTrucks.Count());
    }

    [Fact]
    public async Task AddTruck_ReturnsOkResult_WhenTruckIsCreated()
    {
        using var dbContext = GetDatabaseContext();
        var controller = Controller(dbContext);
        var newTruck = new TruckCreateDto
        {
            Plate = "TEST-9999",
            Model = "Mercedes",
            IsInYard = true,
            Status = "Available"
        };

        var result = await controller.AddTruck(newTruck);

        Assert.IsType<OkObjectResult>(result);
        var truckInDb = await dbContext.Trucks.FirstOrDefaultAsync(t => t.Plate == "TEST-9999");
        Assert.NotNull(truckInDb);
        Assert.Equal("Mercedes", truckInDb.Model);
    }

    [Fact]
    public async Task GetYard_ReturnsOnlyTrucksInYard()
    {
        using var dbContext = GetDatabaseContext();
        dbContext.Trucks.Add(new Truck { Id = 1, Plate = "IN-YARD", IsInYard = true });
        dbContext.Trucks.Add(new Truck { Id = 2, Plate = "OUT-YARD", IsInYard = false });
        await dbContext.SaveChangesAsync();

        var controller = Controller(dbContext);

        var result = await controller.GetYard();

        var okResult = Assert.IsType<OkObjectResult>(result);
        var trucks = Assert.IsAssignableFrom<IEnumerable<TruckDto>>(okResult.Value);
        Assert.Single(trucks);
        Assert.Equal("IN-YARD", trucks.First().Plate);
    }

    [Fact]
    public async Task TruckQueriesIncludeTheSameCargoAndMovementHistory()
    {
        using var db = GetDatabaseContext();
        var timestamp = new DateTime(2026, 4, 12, 9, 30, 0, DateTimeKind.Utc);
        var truck = new Truck
        {
            Plate = "ABC-1234",
            IsInYard = true,
            Cargos = { new Cargo { Description = "Caixas", WeightKg = 42 } },
            Movements = { new Movement { Type = MovementType.Entry, Timestamp = timestamp } }
        };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var controller = Controller(db);
        var all = Assert.IsType<OkObjectResult>(await controller.GetAll());
        var yard = Assert.IsType<OkObjectResult>(await controller.GetYard());
        var details = Assert.IsType<OkObjectResult>(await controller.GetById(truck.Id));
        TruckDto[] results =
        [
            Assert.Single(Assert.IsAssignableFrom<IEnumerable<TruckDto>>(all.Value)),
            Assert.Single(Assert.IsAssignableFrom<IEnumerable<TruckDto>>(yard.Value)),
            Assert.IsType<TruckDto>(details.Value)
        ];

        foreach (var result in results)
        {
            var cargo = Assert.Single(result.Cargos);
            Assert.Equal(truck.Id, cargo.TruckId);
            Assert.Equal(42m, cargo.WeightKg);
            var entry = Assert.Single(result.Movements);
            Assert.Equal(truck.Id, entry.TruckId);
            Assert.Equal(timestamp, entry.Timestamp);
            Assert.Equal("Entry", entry.Type);
        }
    }

    [Fact]
    public async Task UpdateOnlyChangesProvidedFields()
    {
        using var db = GetDatabaseContext();
        var truck = new Truck
        {
            Plate = "ABC-1234", Model = "Volvo", DriverName = "Ana",
            IsInYard = true, Status = TruckStatus.InYard
        };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();

        var result = await Controller(db).Update(truck.Id, new TruckUpdateDto { ExpectedVersion = truck.Version, ExpectedTripId = 0, ExpectedDriverId = 0, ExpectedStatus = "InYard", Model = "Scania" });

        Assert.IsType<OkObjectResult>(result);
        await db.Entry(truck).ReloadAsync();
        Assert.Equal("Ana", truck.DriverName);
        Assert.Equal("ABC-1234", truck.Plate);
        Assert.Equal("Scania", truck.Model);
        Assert.True(truck.IsInYard);
        Assert.Equal(TruckStatus.InYard, truck.Status);
    }

    [Theory]
    [InlineData("999")]
    [InlineData("InYard,Loading")]
    [InlineData("Desconhecido")]
    public async Task InvalidStatusDoesNotCreateOrModifyTrucks(string status)
    {
        using var db = GetDatabaseContext();
        var truck = new Truck { Plate = "ABC-1234" };
        db.Trucks.Add(truck);
        await db.SaveChangesAsync();
        var controller = Controller(db);

        var create = await controller.AddTruck(new TruckCreateDto { Plate = "ABC-5678", Status = status });
        var update = await controller.Update(truck.Id, new TruckUpdateDto { ExpectedVersion = truck.Version, ExpectedTripId = 0, ExpectedDriverId = 0, ExpectedStatus = "Available", Plate = "ABC-0000", Status = status });

        Assert.IsType<BadRequestObjectResult>(create);
        Assert.IsType<BadRequestObjectResult>(update);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal("ABC-1234", Assert.Single(db.Trucks).Plate);
    }
}
