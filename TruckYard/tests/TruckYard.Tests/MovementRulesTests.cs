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
}
