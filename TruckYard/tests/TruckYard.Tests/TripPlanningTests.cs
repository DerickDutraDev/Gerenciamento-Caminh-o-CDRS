using TruckYard.Models;

namespace TruckYard.Tests;

public class TripPlanningTests
{
    [Theory]
    [InlineData(null, 7, false)]
    [InlineData(null, null, false)]
    [InlineData(0, null, true)]
    [InlineData(0, 7, false)]
    [InlineData(7, null, false)]
    [InlineData(7, 8, false)]
    [InlineData(7, 7, true)]
    public void ExpectedTripDistinguishesNoTripFromAnOmittedCheck(int? expected, int? open, bool matches) =>
        Assert.Equal(matches, Trip.MatchesExpected(expected, open));

    [Theory]
    [InlineData(false, TruckStatus.Available, false, false)]
    [InlineData(true, TruckStatus.Maintenance, false, false)]
    [InlineData(true, TruckStatus.InYard, true, false)]
    [InlineData(true, TruckStatus.InYard, false, true)]
    [InlineData(true, TruckStatus.Loading, false, true)]
    public void PlanningRequiresAnAvailableTruckWithoutAnOpenTrip(
        bool inYard, TruckStatus status, bool hasOpenTrip, bool allowed)
    {
        var truck = new Truck { IsInYard = inYard, Status = status };

        var conflict = truck.TripPlanningConflict(hasOpenTrip);

        Assert.Equal(allowed, conflict == null);
    }
}
