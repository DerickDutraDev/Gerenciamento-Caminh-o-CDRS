using TruckYard.Models;

namespace TruckYard.Tests;

public class LicensePlateTests
{
    [Theory]
    [InlineData(" abc-1234 ", "ABC-1234", "ABC1234")]
    [InlineData("ABC 1234", "ABC1234", "ABC1234")]
    [InlineData("abc1d23", "ABC1D23", "ABC1D23")]
    [InlineData("DEMO-01", "DEMO-01", "DEMO01")]
    public void FormattingDoesNotChangeVehicleIdentity(string value, string display, string key)
    {
        var plate = LicensePlate.Parse(value);
        Assert.NotNull(plate);
        Assert.Equal(display, plate.Display);
        Assert.Equal(key, plate.Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("    ")]
    [InlineData(" - - ")]
    [InlineData("ABC/1234")]
    [InlineData("123456789012345678901")]
    public void RejectsInvalidIdentifiers(string? value) => Assert.Null(LicensePlate.Parse(value));
}
