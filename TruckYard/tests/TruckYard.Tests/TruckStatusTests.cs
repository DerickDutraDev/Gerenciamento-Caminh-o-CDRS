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
}
