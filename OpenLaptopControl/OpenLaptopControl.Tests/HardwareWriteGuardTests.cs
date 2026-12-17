using System.Text.Json;
using OpenLaptopControl.Core.Ipc;
using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Hardware;

namespace OpenLaptopControl.Tests;

internal static class TestHardware
{
    internal static HardwareWriteGuard Supported() => new(() => new("LENOVO", "83JE", "R3CN44WW"));
}

public sealed class HardwareWriteGuardTests
{
    private sealed class Device : ILenovoPowerModeWriter, IBatteryPowerSource, IEnergyDrvConservationDriver
    {
        public int Reads;
        public int Writes;
        public bool Offline;
        public int? Mode = 1;
        public Func<CancellationToken, Task>? OnDisable;
        public int? GetSmartFanMode() { Reads++; return Mode; }
        public int? GetThermalMode() => Mode;
        public bool? IsPowerOnline() => true;
        public void SetSmartFanMode(uint mode) { Writes++; Mode = (int)mode; }
        public EnergyDrvReading ReadFresh()
        {
            Reads++;
            if (Offline) throw new IOException();
            return new(CapabilityStatus.Supported, EnergyDrvReadProvider.Decode(0x00860022), null);
        }

        public Task EnableConservationAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task DisableConservationAsync(CancellationToken ct = default)
        {
            Writes++;
            return OnDisable?.Invoke(ct) ?? Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("LENOVO", "83JE", null)]
    [InlineData("LENOVO", "83JE", "R3CN44WW2")]
    [InlineData("LENOVO", "83JF", "R3CN44WW")]
    [InlineData("OTHER", "83JE", "R3CN44WW")]
    public async Task UnverifiedIdentity_RejectsBothCommandsBeforeDeviceAccess(string? vendor, string? product, string? bios)
    {
        var guard = new HardwareWriteGuard(() => new(vendor, product, bios));
        var d = new Device();
        var power = new PowerModeWriteService(guard, d, d, () => true);
        var battery = new BatteryConservationWriteService(guard, d, () => true);
        Assert.Equal(WriteSafetyCode.UnsupportedHardware, (await power.SetSmartFanModeAsync(2)).ResultCode);
        Assert.Equal(WriteSafetyCode.UnsupportedHardware, (await battery.SetConservationModeAsync(false)).ResultCode);
        Assert.Equal(0, d.Reads);
        Assert.Equal(0, d.Writes);
    }

    [Fact]
    public void IdentityFailure_FailsClosed()
    {
        Assert.False(new HardwareWriteGuard(() => null).IsSupported());
        Assert.False(new HardwareWriteGuard(() => throw new UnauthorizedAccessException()).IsSupported());
    }

    [Fact]
    public async Task UnknownInitialMode_NeverWrites()
    {
        var d = new Device { Mode = null };
        var power = new PowerModeWriteService(TestHardware.Supported(), d, d, () => true);
        Assert.False((await power.SetSmartFanModeAsync(2)).Success);
        Assert.Equal(0, d.Writes);
    }

    [Fact]
    public async Task SecondStepFailure_BlocksBothWritersUntilFreshRead_NoReplay()
    {
        var d = new Device();
        d.OnDisable = _ =>
        {
            d.Offline = true;
            throw new ConservationWriteStepException(2, "simulated");
        };
        var guard = TestHardware.Supported();
        var battery = new BatteryConservationWriteService(guard, d, () => true, TimeSpan.Zero);
        var power = new PowerModeWriteService(guard, d, d, () => true, TimeSpan.Zero);
        Assert.False((await battery.SetConservationModeAsync(false)).Success);
        Assert.Equal(2, d.Reads);
        Assert.NotNull(guard.ReadOnlyReason());
        Assert.Equal(WriteSafetyCode.StateUncertain, (await power.SetSmartFanModeAsync(2)).ResultCode);
        Assert.Equal(WriteSafetyCode.StateUncertain, (await battery.SetConservationModeAsync(false)).ResultCode);
        d.Offline = false;
        Assert.Null(guard.ReadOnlyReason());
        Assert.Equal(1, d.Writes);
        Assert.True((await power.SetSmartFanModeAsync(2)).Success);
    }

    [Fact]
    public async Task Cancellation_AfterDispatchCompletesVerification_QueuedCommandNeverRuns()
    {
        var d = new Device();
        var guard = TestHardware.Supported();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        d.OnDisable = ct => release.Task.WaitAsync(ct);
        var battery = new BatteryConservationWriteService(guard, d, () => true, TimeSpan.Zero);
        var power = new PowerModeWriteService(guard, d, d, () => true, TimeSpan.Zero);
        using var cancel = new CancellationTokenSource();
        var pending = battery.SetConservationModeAsync(false, cancel.Token);
        var queued = power.SetSmartFanModeAsync(2, cancel.Token);
        Assert.False(queued.IsCompleted);
        Assert.NotNull(guard.ReadOnlyReason());
        cancel.Cancel();
        release.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        Assert.False((await pending).Success); // Fake device still reports enabled.
        Assert.Equal(2, d.Reads);
        Assert.Equal(1, d.Writes);
    }

    [Theory]
    [InlineData("{\"command\":\"GetAll\",\"command\":\"SetSmartFanMode\"}")]
    [InlineData("{\"command\":\"SetSmartFanMode\",\"targetMode\":1,\"targetMode\":3}")]
    [InlineData("{\"command\":\"GetAll\",\"targetMode\":1}")]
    [InlineData("{\"command\":\"SetConservationMode\",\"raw\":7}")]
    [InlineData("{\"command\":\"SetSmartFanMode\",\"enableConservation\":true}")]
    public void AmbiguousRequest_Rejected(string json) =>
        Assert.Throws<JsonException>(() => IpcJson.ParseRequest(json));

    [Fact]
    public void DesktopRequest_StillAccepted()
    {
        var request = new IpcRequest(IpcCommand.SetConservationMode, EnableConservation: false);
        Assert.Equal(request, IpcJson.ParseRequest(JsonSerializer.Serialize(request, IpcJson.Options)));
    }
}
