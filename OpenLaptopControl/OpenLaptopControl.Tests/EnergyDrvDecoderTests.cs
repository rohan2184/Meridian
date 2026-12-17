using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Hardware;

namespace OpenLaptopControl.Tests;

public sealed class EnergyDrvDecoderTests
{
    [Fact]
    public void Decode_Observed83JeValue_0x00860022_ReturnsConservationAndPreservesUnknownBits()
    {
        var decoded = EnergyDrvReadProvider.Decode(0x00860022u);

        Assert.Equal(0x00860022u, decoded.RawUint);
        Assert.Equal(0x22008600u, decoded.ByteReversedUint);
        Assert.False(decoded.Bit17);
        Assert.False(decoded.Bit26);
        Assert.True(decoded.Bit29);
        Assert.Equal(ChargeState.Conservation, decoded.ChargeState);
        // Bit 25 is set on 83JE and unexplained; raw bits remain intact.
        Assert.True((decoded.ByteReversedUint & (1u << 25)) != 0);
    }

    [Theory]
    // Synthetic: bit 17=1, bit 26=0, bit 29=0 -> reversed 0x00020000 -> raw 0x00000200 -> Normal
    [InlineData(0x00000200u, true, false, false, ChargeState.Normal)]
    // Synthetic: bit 17=1, bit 26=1, bit 29=0 -> reversed 0x04020000 -> raw 0x00000204 -> RapidCharge
    [InlineData(0x00000204u, true, true, false, ChargeState.RapidCharge)]
    // Synthetic: bit 17=0, bit 26=1, bit 29=0 -> reversed 0x04000000 -> raw 0x00000004 -> RapidCharge
    [InlineData(0x00000004u, false, true, false, ChargeState.RapidCharge)]
    // Synthetic: bit 17=0, bit 26=0, bit 29=1 -> reversed 0x20000000 -> raw 0x00000020 -> Conservation
    [InlineData(0x00000020u, false, false, true, ChargeState.Conservation)]
    // Synthetic: bit 17=1, bit 26=1, bit 29=1 -> reversed 0x24020000 -> raw 0x00000224 -> Conservation (bit 29 wins)
    [InlineData(0x00000224u, true, true, true, ChargeState.Conservation)]
    // Synthetic: all zero -> Normal
    [InlineData(0x00000000u, false, false, false, ChargeState.Normal)]
    public void Decode_SyntheticBitCombinations_DecodesExpectedChargeState(
        uint rawUint,
        bool expectedBit17,
        bool expectedBit26,
        bool expectedBit29,
        ChargeState expectedState)
    {
        var decoded = EnergyDrvReadProvider.Decode(rawUint);

        Assert.Equal(expectedBit17, decoded.Bit17);
        Assert.Equal(expectedBit26, decoded.Bit26);
        Assert.Equal(expectedBit29, decoded.Bit29);
        Assert.Equal(expectedState, decoded.ChargeState);
    }
}
