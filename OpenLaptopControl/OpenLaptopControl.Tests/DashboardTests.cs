using OpenLaptopControl.Core.Ipc;
using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Desktop;

namespace OpenLaptopControl.Tests;

public sealed class DashboardTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Broker : IIpcClient
    {
        public Queue<Task<IpcResponse?>> Responses { get; } = new();
        public int Writes;
        public void Add(TelemetrySnapshot t, bool allowed = true) =>
            Responses.Enqueue(Task.FromResult<IpcResponse?>(new() { Success = true, Telemetry = t, WritesAllowed = allowed }));
        public Task<IpcResponse?> QueryAllAsync(CancellationToken ct) => Responses.Dequeue();
        public Task<IpcResponse?> SetSmartFanModeAsync(int targetMode, CancellationToken ct)
        {
            Writes++;
            return Task.FromResult<IpcResponse?>(new() { Success = true });
        }
        public Task<IpcResponse?> SetConservationModeAsync(bool enableConservation, CancellationToken ct) =>
            SetSmartFanModeAsync(0, ct);
    }

    private static TelemetrySnapshot Sample => new()
    {
        IsServiceElevated = true, CurrentPowerMode = PowerMode.Quiet,
        Battery = new() { PowerOnline = true, ConservationModeEnabled = true, ChargeLevelPercent = 72 },
        Cpu = new() { TotalLoadPercent = 32, WmiTempCelsius = 50 }
    };

    [Fact]
    public async Task Resume_ExpiresControlsAndRejectsOldSamples()
    {
        var clock = new Clock();
        var broker = new Broker();
        var vm = new MainViewModel(broker, clock);
        broker.Add(Sample);
        await vm.PollAsync();
        Assert.True(vm.IsPerformanceEnabled);
        clock.Now += TimeSpan.FromMinutes(5);
        vm.CheckFreshness();
        Assert.Equal("Unavailable", vm.CpuPrimary);
        Assert.False(vm.IsQuietEnabled);
        Assert.False(vm.IsConservationButtonsEnabled);
        broker.Add(Sample);
        await vm.PollAsync();
        Assert.False(vm.IsPerformanceEnabled);
        broker.Add(Sample with { TimestampUtc = clock.Now, CurrentPowerMode = PowerMode.Balance });
        await vm.PollAsync();
        Assert.Equal("Balance", vm.PowerModeTitle);
    }

    [Fact]
    public async Task Restart_ClearsOldReadingsAndHonorsNewPermissions()
    {
        var broker = new Broker();
        var vm = new MainViewModel(broker);
        broker.Add(Sample);
        broker.Responses.Enqueue(Task.FromException<IpcResponse?>(new IOException()));
        broker.Add(Sample, false);
        await vm.PollAsync();
        await vm.PollAsync();
        Assert.Equal("Unavailable", vm.BatteryPrimary);
        Assert.Empty(vm.Capabilities);
        await vm.PollAsync();
        Assert.Contains("72", vm.BatteryPrimary);
        await vm.SetPowerModeAsync(1);
        await vm.SetConservationModeAsync(false);
        Assert.Equal(0, broker.Writes);
    }

    [Fact]
    public async Task Polling_UsesFreshModeAndAcRegardlessOfEventCounts()
    {
        var broker = new Broker();
        var vm = new MainViewModel(broker);
        broker.Add(Sample);
        broker.Add(Sample with
        {
            CurrentPowerMode = PowerMode.Balance, Battery = new() { PowerOnline = false },
            WmiEventStatus = new() { Classes = new Dictionary<string, WmiEventClassStatus>
            {
                ["LENOVO_GAMEZONE_SMART_FAN_MODE_EVENT"] = new() { Subscribed = true },
                ["LENOVO_GAMEZONE_THERMAL_MODE_EVENT"] = new() { Subscribed = true, EventCount = 2, LastDecodedMode = "Quiet" },
                ["LENOVO_GAMEZONE_POWER_CHARGE_MODE_EVENT"] = new() { Error = "unavailable" }
            }}
        });
        await vm.PollAsync();
        await vm.PollAsync();
        Assert.Equal("Balance", vm.PowerModeTitle);
        Assert.False(vm.IsPerformanceEnabled);
        Assert.Contains("no events", vm.EventHealth);
        Assert.Contains("2 received", vm.EventHealth);
        Assert.Contains("Charge: error", vm.EventHealth);
    }

    [Fact]
    public async Task LatePoll_CannotOverwritePostWriteSnapshot()
    {
        var broker = new Broker();
        var vm = new MainViewModel(broker);
        broker.Add(Sample);
        var late = new TaskCompletionSource<IpcResponse?>();
        broker.Responses.Enqueue(late.Task);
        broker.Add(Sample with { CurrentPowerMode = PowerMode.Balance });
        await vm.PollAsync();
        var old = vm.PollAsync();
        await vm.PollAsync();
        await vm.SetPowerModeAsync(2);
        late.SetResult(new() { Success = true, Telemetry = Sample });
        await old;
        Assert.Equal(1, broker.Writes);
        Assert.Equal("Balance", vm.PowerModeTitle);
    }

    [Fact]
    public async Task CorruptSample_FailsClosedThenReconnects()
    {
        var broker = new Broker();
        var vm = new MainViewModel(broker);
        broker.Add(Sample with { Cpu = null! });
        broker.Add(Sample);
        await vm.PollAsync();
        Assert.False(vm.IsBalanceEnabled);
        Assert.Equal("Unavailable", vm.CpuPrimary);
        await vm.PollAsync();
        Assert.True(vm.IsBalanceEnabled);
    }

    [Fact]
    public async Task BrokerFrame_RequiresBoundedCompleteLine()
    {
        Assert.Equal("{}", await IpcClient.ReadResponseAsync(new StringReader("{}\r\n"), default));
        await Assert.ThrowsAsync<EndOfStreamException>(() => IpcClient.ReadResponseAsync(new StringReader("{}"), default));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            IpcClient.ReadResponseAsync(new StringReader(new string('a', 262145) + "\n"), default));
    }
}
