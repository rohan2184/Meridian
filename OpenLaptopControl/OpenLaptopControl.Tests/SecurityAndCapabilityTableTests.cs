using System.Security.Principal;
using OpenLaptopControl.Core.Ipc;
using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Hardware;
using OpenLaptopControl.Service;

namespace OpenLaptopControl.Tests;

public sealed class SecurityAndCapabilityTableTests
{
    [Theory]
    [InlineData("GetAll", true)]
    [InlineData("GetVersion", true)]
    [InlineData("SetSmartFanMode", true)]
    [InlineData("SetConservationMode", true)]
    [InlineData("setconservationmode", false)]
    [InlineData("SetRapidCharge", false)]
    [InlineData("SetFeatureValue", false)]
    [InlineData("Fan_Set_Table", false)]
    [InlineData("sets martfanmode", false)]
    [InlineData("setsmartfanmode", false)]
    [InlineData("Ping", false)]
    [InlineData("GetTelemetry", false)]
    [InlineData("getall", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IpcCommand_IsAllowed_StrictlyAllowlistsApprovedCommands(string? command, bool expected)
    {
        Assert.Equal(expected, IpcCommand.IsAllowed(command));
    }

    [Fact]
    public void IsClientSidAuthorized_AllowsMatchingUserAndSystem_RejectsOthers()
    {
        var allowedSid = new SecurityIdentifier("S-1-5-21-1000-2000-3000-1001");
        var otherSid = new SecurityIdentifier("S-1-5-21-1000-2000-3000-1002");
        var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

        Assert.True(IpcPipeServer.IsClientSidAuthorized(allowedSid, allowedSid, systemSid));
        Assert.True(IpcPipeServer.IsClientSidAuthorized(systemSid, allowedSid, systemSid));
        Assert.False(IpcPipeServer.IsClientSidAuthorized(otherSid, allowedSid, systemSid));
        Assert.False(IpcPipeServer.IsClientSidAuthorized(null, allowedSid, systemSid));
    }

    [Fact]
    public void LenovoCapabilityTableParser_KeysByInstanceNameAndId_PreservingDuplicateIds()
    {
        var records = new[]
        {
            new CapabilityTableRecord(@"ACPI\PNP0C14\GMZN_51", 0x02050200u, 329, 0, 0, 200, 150),
            new CapabilityTableRecord(@"ACPI\PNP0C14\GMZN_61", 0x02050200u, 87, 0, 0, 200, 150),
            new CapabilityTableRecord(@"ACPI\PNP0C14\GMZN_71", 0x02050200u, 353, 0, 0, 200, 150),
        };

        var indexed = LenovoCapabilityTableParser.IndexByInstanceAndId(records);

        Assert.Equal(3, indexed.Count);
        Assert.Equal(329, indexed[new CapabilityTableKey(@"ACPI\PNP0C14\GMZN_51", 0x02050200u)].Capability);
        Assert.Equal(87, indexed[new CapabilityTableKey(@"ACPI\PNP0C14\GMZN_61", 0x02050200u)].Capability);
        Assert.Equal(353, indexed[new CapabilityTableKey(@"ACPI\PNP0C14\GMZN_71", 0x02050200u)].Capability);
    }
}
