using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Hardware;

namespace OpenLaptopControl.Tests;

public sealed class FeatureValueTests
{
    [Theory]
    [InlineData(0x00070000u, true)]
    [InlineData(0x04020000u, true)]
    [InlineData(0x04030001u, true)]
    [InlineData(0x04030002u, true)]
    [InlineData(0x05010000u, false)]
    [InlineData(0x05040000u, false)]
    [InlineData(0x00000000u, false)]
    [InlineData(0x00070001u, false)]
    [InlineData(0x04030003u, false)]
    [InlineData(0xFFFFFFFFu, false)]
    public void GetFeatureValue_AllowsOnlyFourStage7Ids(uint featureId, bool expectedAllowed)
    {
        Assert.Equal(expectedAllowed, LenovoFeatureValueProvider.IsAllowedFeatureId(featureId));

        if (!expectedAllowed)
        {
            var provider = new LenovoFeatureValueProvider();
            Assert.Throws<ArgumentOutOfRangeException>(() => provider.GetFeatureValue(featureId));
        }
    }

    [Fact]
    public void AllowedFeatureIds_ContainsExactFourIds()
    {
        var ids = LenovoFeatureValueProvider.AllowedFeatureIds;
        Assert.Equal(4, ids.Count);
        Assert.Contains(0x00070000u, ids);
        Assert.Contains(0x04020000u, ids);
        Assert.Contains(0x04030001u, ids);
        Assert.Contains(0x04030002u, ids);
    }

    [Fact]
    public void DecodeSupportedPowerModes_Decodes0x0001001F_AndPreservesRawBit3()
    {
        const uint observed83JeMask = 0x0001001Fu;

        var decoded = LenovoFeatureValueProvider.DecodeSupportedPowerModes(observed83JeMask);

        Assert.Equal(observed83JeMask, decoded.RawSupportedPowerModes);
        Assert.Equal(65567u, decoded.RawSupportedPowerModes);
        Assert.NotEqual(0u, decoded.RawSupportedPowerModes & 0x00000008u);
        Assert.Equal(
            [PowerMode.Quiet, PowerMode.Balance, PowerMode.Performance, PowerMode.Extreme, PowerMode.Custom],
            decoded.SupportedPowerModes);
    }
}
