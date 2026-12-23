using TruckYard.Models;

namespace TruckYard.Tests;

public class MovementRulesTests
{
    [Theory]
    [InlineData(false, MovementType.Entry, true)]
    [InlineData(true, MovementType.Entry, false)]
    [InlineData(true, MovementType.Exit, true)]
    [InlineData(false, MovementType.Exit, false)]
    public void MovementDependsOnPresence(bool inside, MovementType type, bool expected)
    {
        var truck = new Truck { IsInYard = inside };
        Assert.Equal(expected, truck.CanRegister(type));
    }

    private static readonly DateTime Departure = new(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void DepartureAndReturnUseTheSameTimestampsAsTheTrip()
    {
        var truck = new Truck { Id = 12, IsInYard = true };
        var trip = new Trip { TruckId = truck.Id };
        var arrival = Departure.AddHours(5);

        var exit = truck.RegisterMovement(MovementType.Exit, Departure, "Portão A", trip);

        Assert.NotNull(exit);
        Assert.Equal(truck.Id, exit.TruckId);
        Assert.Equal(MovementType.Exit, exit.Type);
        Assert.Equal("Portão A", exit.Notes);
        Assert.Equal(Departure, exit.Timestamp);
        Assert.Equal(exit.Timestamp, trip.DepartedAt);
        Assert.Null(trip.CompletedAt);
        Assert.False(truck.IsInYard);
        Assert.Equal(TruckStatus.InTransit, truck.Status);
        Assert.Equal(Departure, truck.LastUpdate);

        var entry = truck.RegisterMovement(MovementType.Entry, arrival, null, trip);

        Assert.NotNull(entry);
        Assert.Equal(Departure, trip.DepartedAt);
        Assert.Equal(arrival, trip.CompletedAt);
        Assert.Equal(arrival, entry.Timestamp);
        Assert.Equal(arrival, truck.LastUpdate);
        Assert.True(truck.IsInYard);
        Assert.Equal(TruckStatus.InYard, truck.Status);
    }

    [Theory]
    [InlineData(true, MovementType.Entry)]
    [InlineData(false, MovementType.Exit)]
    [InlineData(false, (MovementType)99)]
    public void RejectedMovementKeepsTruckAndTripUnchanged(bool inside, MovementType type)
    {
        var truck = new Truck { IsInYard = inside, Status = TruckStatus.Maintenance };
        var trip = new Trip { DepartedAt = Departure };

        var movement = truck.RegisterMovement(type, Departure.AddHours(1), null, trip);

        Assert.Null(movement);
        Assert.Equal(inside, truck.IsInYard);
        Assert.Equal(TruckStatus.Maintenance, truck.Status);
        Assert.Null(truck.LastUpdate);
        Assert.Equal(Departure, trip.DepartedAt);
        Assert.Null(trip.CompletedAt);
    }

    [Fact]
    public void EntryDoesNotCloseATripBeforeDeparture()
    {
        var truck = new Truck();
        var trip = new Trip();
        Assert.NotNull(truck.RegisterMovement(MovementType.Entry, Departure, null, trip));
        Assert.Null(trip.CompletedAt);
        Assert.Null(trip.DepartedAt);
    }

    [Fact]
    public void TruckCanMoveWithoutATrip()
    {
        var truck = new Truck();
        Assert.NotNull(truck.RegisterMovement(MovementType.Entry, Departure, null, null));
        Assert.NotNull(truck.RegisterMovement(MovementType.Exit, Departure.AddHours(1), null, null));
        Assert.False(truck.IsInYard);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(1, true)]
    public void InvalidTripIsRejectedBeforeChangingTheTruck(int truckId, bool completed)
    {
        var truck = new Truck { Id = 1, IsInYard = true };
        var trip = new Trip { TruckId = truckId, CompletedAt = completed ? Departure : null };
        Assert.Throws<ArgumentException>(() =>
            truck.RegisterMovement(MovementType.Exit, Departure, null, trip));
        Assert.True(truck.IsInYard);
        Assert.Null(trip.DepartedAt);
    }
}
