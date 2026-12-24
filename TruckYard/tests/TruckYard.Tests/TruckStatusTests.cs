using TruckYard.Models;

namespace TruckYard.Tests;

public class TruckStatusTests
{
    [Theory]
    [InlineData("inyard", TruckStatus.InYard)]
    [InlineData(" Maintenance ", TruckStatus.Maintenance)]
    [InlineData("2", TruckStatus.Loading)]
    public void AcceptsDefinedStatusValues(string input, TruckStatus expected)
    {
        Assert.True(Truck.TryParseStatus(input, out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("999")]
    [InlineData("Available,Loading")]
    public void RejectsInvalidOrCombinedStatusValues(string input)
    {
        Assert.False(Truck.TryParseStatus(input, out _));
    }

    [Theory]
    [InlineData(TruckStatus.InTransit, true, false)]
    [InlineData(TruckStatus.Loading, false, true)]
    [InlineData(TruckStatus.Unloading, false, true)]
    [InlineData(TruckStatus.InYard, false, true)]
    [InlineData(TruckStatus.Maintenance, true, true)]
    [InlineData(TruckStatus.Maintenance, false, false)]
    public void PhysicalStatusTakesPrecedenceOverPresenceFlag(TruckStatus status, bool current, bool expected)
    {
        Assert.Equal(expected, Truck.PresenceFor(status, current));
    }
}
