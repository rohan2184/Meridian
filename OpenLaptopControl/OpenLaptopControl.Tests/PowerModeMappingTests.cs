using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Hardware;

namespace OpenLaptopControl.Tests;

public sealed class PowerModeMappingTests
{
    [Theory]
    [InlineData(1, PowerMode.Quiet)]
    [InlineData(2, PowerMode.Balance)]
    [InlineData(3, PowerMode.Performance)]
    [InlineData(255, PowerMode.Custom)]
    [InlineData(224, PowerMode.Extreme)]
    [InlineData(0, PowerMode.Unknown)]
    [InlineData(null, PowerMode.Unknown)]
    [InlineData(99, PowerMode.Unknown)]
    public void MapSmartFanMode_MapsKnownAndUnknownValues(int? rawValue, PowerMode expected)
    {
        var mapped = LenovoWmiProvider.MapSmartFanMode(rawValue);
        Assert.Equal(expected, mapped);
    }

    [Fact]
    public void TelemetrySnapshot_PreservesRawValue_ForUnknownAndExtreme()
    {
        var unknownSnap = new TelemetrySnapshot
        {
            CurrentPowerMode = LenovoWmiProvider.MapSmartFanMode(99),
            RawSmartFanMode = 99
        };
        Assert.Equal(PowerMode.Unknown, unknownSnap.CurrentPowerMode);
        Assert.Equal(99, unknownSnap.RawSmartFanMode);

        var extremeSnap = new TelemetrySnapshot
        {
            CurrentPowerMode = LenovoWmiProvider.MapSmartFanMode(224),
            RawSmartFanMode = 224
        };
        Assert.Equal(PowerMode.Extreme, extremeSnap.CurrentPowerMode);
        Assert.Equal(224, extremeSnap.RawSmartFanMode);
    }
}
