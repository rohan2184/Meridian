using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Tests;

public sealed class BatteryTelemetryTests
{
    [Fact]
    public void ComputeHealthPercent_ClampsAbove100_WhenFullChargeExceedsDesign()
    {
        // Observed on LOQ 15IRX10 (83JE): full charge 60510 mWh > design 60000 mWh.
        var health = BatteryTelemetry.ComputeHealthPercent(60510, 60000);
        Assert.Equal(100.0, health);
    }

    [Fact]
    public void ComputeHealthPercent_ReturnsExactPercentage_WhenBelowDesign()
    {
        var health = BatteryTelemetry.ComputeHealthPercent(54000, 60000);
        Assert.Equal(90.0, health);
    }

    [Theory]
    [InlineData(null, 60000.0)]
    [InlineData(60000.0, null)]
    [InlineData(60000.0, 0.0)]
    [InlineData(60000.0, -100.0)]
    [InlineData(-50.0, 60000.0)]
    public void ComputeHealthPercent_ReturnsNull_ForInvalidOrMissingCapacities(
        double? fullChargedMwh,
        double? designedMwh)
    {
        var health = BatteryTelemetry.ComputeHealthPercent(fullChargedMwh, designedMwh);
        Assert.Null(health);
    }

    [Fact]
    public void BatteryTelemetry_StoresExtendedWmiProperties()
    {
        var battery = new BatteryTelemetry
        {
            Name = "L24B4PK4",
            FullChargedCapacityMwh = 60510,
            DesignedCapacityMwh = 60000,
            HealthPercent = BatteryTelemetry.ComputeHealthPercent(60510, 60000),
            CycleCount = 161,
            PowerOnline = true,
            Charging = false,
            Discharging = false
        };

        Assert.Equal(100.0, battery.HealthPercent);
        Assert.Equal(161, battery.CycleCount);
        Assert.True(battery.PowerOnline);
        Assert.False(battery.Charging);
        Assert.False(battery.Discharging);
    }
}
