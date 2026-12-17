using OpenLaptopControl.Core.Ipc;
using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Hardware;

namespace OpenLaptopControl.Tests;

public sealed class BatteryConservationWriteServiceTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class FakeConservationDriver : IEnergyDrvConservationDriver
    {
        public Queue<EnergyDrvReading> ReadQueue { get; } = new();
        public List<string> WriteCalls { get; } = [];
        public Exception? ExceptionOnEnable { get; set; }
        public Exception? ExceptionOnDisable { get; set; }
        public Exception? ExceptionOnRead { get; set; }
        public int ReadCalls { get; private set; }

        public EnergyDrvReading ReadFresh()
        {
            ReadCalls++;
            if (ExceptionOnRead is not null)
            {
                throw ExceptionOnRead;
            }

            return ReadQueue.Count > 0
                ? ReadQueue.Dequeue()
                : MakeSupportedReading(0x00860022u);
        }

        public Task EnableConservationAsync(CancellationToken ct = default)
        {
            WriteCalls.Add("Enable");
            if (ExceptionOnEnable is not null)
            {
                throw ExceptionOnEnable;
            }

            return Task.CompletedTask;
        }

        public Task DisableConservationAsync(CancellationToken ct = default)
        {
            WriteCalls.Add("Disable");
            if (ExceptionOnDisable is not null)
            {
                throw ExceptionOnDisable;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeIoctlWriteChannel : IEnergyDrvWriteChannel
    {
        public List<uint> SentCodes { get; } = [];
        public int? FailOnCallIndex { get; set; }

        public void SendCode(uint code)
        {
            var callIndex = SentCodes.Count;
            if (FailOnCallIndex == callIndex)
            {
                throw new InvalidOperationException($"Simulated IOCTL fault at call index {callIndex} for 0x{code:X2}");
            }

            SentCodes.Add(code);
        }
    }

    private static EnergyDrvReading MakeSupportedReading(uint rawUint) =>
        new(CapabilityStatus.Supported, EnergyDrvReadProvider.Decode(rawUint), null);

    [Fact]
    public async Task DriverInterface_HasNoRawUintMethod_AndExactOnOffSequencesNeverSend0x07()
    {
        // Verify IEnergyDrvConservationDriver exposes no method accepting uint/UInt32.
        var uintParams = typeof(IEnergyDrvConservationDriver)
            .GetMethods()
            .SelectMany(m => m.GetParameters())
            .Where(p => p.ParameterType == typeof(uint) || p.ParameterType == typeof(uint?))
            .ToArray();
        Assert.Empty(uintParams);

        var readProvider = new EnergyDrvReadProvider(new FakeTimeProvider());
        var channel = new FakeIoctlWriteChannel();
        var driver = new EnergyDrvConservationDriver(readProvider, channel, TimeSpan.Zero);

        await driver.EnableConservationAsync();
        await driver.DisableConservationAsync();

        Assert.Equal(new uint[] { 0x08u, 0x03u, 0x05u, 0x08u }, channel.SentCodes);
        Assert.DoesNotContain(0x07u, channel.SentCodes);
    }

    [Fact]
    public async Task EnergyDrvConservationDriver_FirstStepFailure_StopsSecondStep()
    {
        var readProvider = new EnergyDrvReadProvider(new FakeTimeProvider());
        var channel = new FakeIoctlWriteChannel { FailOnCallIndex = 0 };
        var driver = new EnergyDrvConservationDriver(readProvider, channel, TimeSpan.Zero);

        var ex = await Assert.ThrowsAsync<ConservationWriteStepException>(() => driver.EnableConservationAsync());
        Assert.Equal(1, ex.Step);
        Assert.Contains("step 1", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(channel.SentCodes);
    }

    [Fact]
    public async Task EnergyDrvConservationDriver_SecondStepFailure_ReportsStep2()
    {
        var readProvider = new EnergyDrvReadProvider(new FakeTimeProvider());
        var channel = new FakeIoctlWriteChannel { FailOnCallIndex = 1 };
        var driver = new EnergyDrvConservationDriver(readProvider, channel, TimeSpan.Zero);

        var ex = await Assert.ThrowsAsync<ConservationWriteStepException>(() => driver.DisableConservationAsync());
        Assert.Equal(2, ex.Step);
        Assert.Contains("step 2", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new uint[] { 0x05u }, channel.SentCodes);
    }

    [Fact]
    public async Task SetConservationModeAsync_MissingArgument_ReturnsRejectedInvalidArgument_WithoutReadOrWrite()
    {
        var driver = new FakeConservationDriver();
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), driver, () => true, TimeSpan.Zero);

        var result = await sut.SetConservationModeAsync(null);

        Assert.False(result.Success);
        Assert.Equal(SetConservationModeResultCode.RejectedInvalidArgument, result.ResultCode);
        Assert.Equal(0, driver.ReadCalls);
        Assert.Empty(driver.WriteCalls);
    }

    [Fact]
    public async Task SetConservationModeAsync_NotElevated_ReturnsRequiresAdmin_WithoutReadOrWrite()
    {
        var driver = new FakeConservationDriver();
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), driver, () => false, TimeSpan.Zero);

        var result = await sut.SetConservationModeAsync(false);

        Assert.False(result.Success);
        Assert.Equal(SetConservationModeResultCode.RequiresAdmin, result.ResultCode);
        Assert.Equal(false, result.RequestedEnabled);
        Assert.Equal(0, driver.ReadCalls);
        Assert.Empty(driver.WriteCalls);
    }

    [Fact]
    public async Task SetConservationModeAsync_FailedPreRead_ReturnsDriverError_WithoutWrite()
    {
        var driver = new FakeConservationDriver();
        driver.ReadQueue.Enqueue(new EnergyDrvReading(CapabilityStatus.Error, null, "CreateFile failed"));
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), driver, () => true, TimeSpan.Zero);

        var result = await sut.SetConservationModeAsync(false);

        Assert.False(result.Success);
        Assert.Equal(SetConservationModeResultCode.DriverError, result.ResultCode);
        Assert.Contains("pre-read", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, driver.ReadCalls);
        Assert.Empty(driver.WriteCalls);
    }

    [Theory]
    [InlineData(0x00860002u)] // Previously simulated Normal word, never observed in the device trial.
    [InlineData(0xFFFFFFFFu)]
    [InlineData(0x00000000u)] // raw zero
    [InlineData(0x00860004u)] // bit 0x04 (Rapid Charge) set
    [InlineData(0x00860024u)] // both Conservation (0x20) and Rapid Charge (0x04) set
    public async Task SetConservationModeAsync_UnexpectedPreReadState_ReturnsRejectedUnexpectedState_WithoutWrite(uint rawUint)
    {
        var driver = new FakeConservationDriver();
        driver.ReadQueue.Enqueue(MakeSupportedReading(rawUint));
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), driver, () => true, TimeSpan.Zero);

        var result = await sut.SetConservationModeAsync(false);

        Assert.False(result.Success);
        Assert.Equal(SetConservationModeResultCode.RejectedUnexpectedState, result.ResultCode);
        Assert.Equal(rawUint, result.PreviousRawUint);
        Assert.Null(result.ObservedRawUint);
        Assert.Equal(1, driver.ReadCalls);
        Assert.Empty(driver.WriteCalls);
    }

    [Theory]
    [InlineData(0x00860022u, true)]
    [InlineData(0x00860200u, false)]
    public async Task SetConservationModeAsync_AlreadyInRequestedState_ReturnsNoChange_WithoutWrite(uint rawUint, bool requested)
    {
        var driver = new FakeConservationDriver();
        driver.ReadQueue.Enqueue(MakeSupportedReading(rawUint));
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), driver, () => true, TimeSpan.Zero);

        var result = await sut.SetConservationModeAsync(requested);

        Assert.True(result.Success);
        Assert.Equal(SetConservationModeResultCode.NoChange, result.ResultCode);
        Assert.Equal(requested, result.PreviousEnabled);
        Assert.Equal(requested, result.RequestedEnabled);
        Assert.Equal(requested, result.ObservedEnabled);
        Assert.Equal(rawUint, result.PreviousRawUint);
        Assert.Equal(rawUint, result.ObservedRawUint);
        Assert.Equal(1, driver.ReadCalls);
        Assert.Empty(driver.WriteCalls);
    }

    [Fact]
    public async Task SetConservationModeAsync_EndToEndOffAndOn_SendsExactSequencesAndReturnsOk()
    {
        var readProvider = new EnergyDrvReadProvider(new FakeTimeProvider());
        var channel = new FakeIoctlWriteChannel();
        var innerDriver = new EnergyDrvConservationDriver(readProvider, channel, TimeSpan.Zero);

        var reads = new Queue<EnergyDrvReading>(new[]
        {
            MakeSupportedReading(0x00860022u), // pre-read for OFF (Conservation ON)
            MakeSupportedReading(0x00860200u), // post-read for OFF (Conservation OFF)
            MakeSupportedReading(0x00860200u), // pre-read for ON (Conservation OFF)
            MakeSupportedReading(0x00860022u)  // post-read for ON (Conservation ON)
        });

        var wrapper = new DelegatingDriver(reads, innerDriver);
        var timeProvider = new FakeTimeProvider();
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), wrapper, () => true, TimeSpan.Zero, timeProvider);

        var offResult = await sut.SetConservationModeAsync(false);
        Assert.True(offResult.Success);
        Assert.Equal(SetConservationModeResultCode.Ok, offResult.ResultCode);
        Assert.Equal(true, offResult.PreviousEnabled);
        Assert.Equal(false, offResult.RequestedEnabled);
        Assert.Equal(false, offResult.ObservedEnabled);
        Assert.Equal(0x00860022u, offResult.PreviousRawUint);
        Assert.Equal(0x00860200u, offResult.ObservedRawUint);

        timeProvider.Advance(TimeSpan.FromSeconds(2));

        var onResult = await sut.SetConservationModeAsync(true);
        Assert.True(onResult.Success);
        Assert.Equal(SetConservationModeResultCode.Ok, onResult.ResultCode);
        Assert.Equal(false, onResult.PreviousEnabled);
        Assert.Equal(true, onResult.RequestedEnabled);
        Assert.Equal(true, onResult.ObservedEnabled);
        Assert.Equal(0x00860200u, onResult.PreviousRawUint);
        Assert.Equal(0x00860022u, onResult.ObservedRawUint);

        Assert.Equal(new uint[] { 0x05u, 0x08u, 0x08u, 0x03u }, channel.SentCodes);
        Assert.DoesNotContain(0x07u, channel.SentCodes);
    }

    [Fact]
    public async Task SetConservationModeAsync_ReadBackMismatch_ReturnsExternalChangeDetectedWithSuccessFalse()
    {
        var driver = new FakeConservationDriver();
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860022u)); // ON
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860022u)); // Still ON after Disable!
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), driver, () => true, TimeSpan.Zero);

        var result = await sut.SetConservationModeAsync(false);

        Assert.False(result.Success);
        Assert.Equal(SetConservationModeResultCode.ExternalChangeDetected, result.ResultCode);
        Assert.Equal(true, result.PreviousEnabled);
        Assert.Equal(false, result.RequestedEnabled);
        Assert.Equal(true, result.ObservedEnabled);
        Assert.Equal(0x00860022u, result.PreviousRawUint);
        Assert.Equal(0x00860022u, result.ObservedRawUint);
        Assert.Single(driver.WriteCalls, "Disable");
    }

    [Fact]
    public async Task UnknownReadBack_KeepsWritesBlockedUntilKnownStateReturns()
    {
        var guard = TestHardware.Supported();
        var driver = new FakeConservationDriver();
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860022u));
        for (int i = 0; i < 3; i++) driver.ReadQueue.Enqueue(MakeSupportedReading(0x00100000u));
        var sut = new BatteryConservationWriteService(guard, driver, () => true, TimeSpan.Zero);

        var result = await sut.SetConservationModeAsync(false);

        Assert.False(result.Success);
        Assert.Equal(WriteSafetyCode.StateUncertain, result.ResultCode);
        Assert.NotNull(guard.ReadOnlyReason());
        Assert.Null(guard.ReadOnlyReason());
        Assert.Single(driver.WriteCalls);
    }

    [Fact]
    public async Task SetConservationModeAsync_PostWriteReadFailure_ReturnsDriverErrorNamingReadBackStep()
    {
        var driver = new FakeConservationDriver();
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860022u));
        driver.ReadQueue.Enqueue(new EnergyDrvReading(CapabilityStatus.Error, null, "Read-back IOCTL error"));
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), driver, () => true, TimeSpan.Zero);

        var result = await sut.SetConservationModeAsync(false);

        Assert.False(result.Success);
        Assert.Equal(SetConservationModeResultCode.DriverError, result.ResultCode);
        Assert.Contains("read-back", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Single(driver.WriteCalls, "Disable");
    }

    [Fact]
    public async Task SetConservationModeAsync_CooldownWithFakeClock_AllowsAfter2SecondsAndRejectsWithin2Seconds()
    {
        var driver = new FakeConservationDriver();
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860022u));
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860200u));
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860200u));
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860022u));

        var timeProvider = new FakeTimeProvider();
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), driver, () => true, TimeSpan.Zero, timeProvider);

        var first = await sut.SetConservationModeAsync(false);
        Assert.True(first.Success);
        Assert.Equal(SetConservationModeResultCode.Ok, first.ResultCode);

        timeProvider.Advance(TimeSpan.FromMilliseconds(1999));
        var tooSoon = await sut.SetConservationModeAsync(true);
        Assert.False(tooSoon.Success);
        Assert.Equal(SetConservationModeResultCode.RejectedCooldown, tooSoon.ResultCode);
        Assert.Single(driver.WriteCalls);
        Assert.Equal(2, driver.ReadCalls);

        timeProvider.Advance(TimeSpan.FromMilliseconds(1));
        var afterCooldown = await sut.SetConservationModeAsync(true);
        Assert.True(afterCooldown.Success);
        Assert.Equal(SetConservationModeResultCode.Ok, afterCooldown.ResultCode);
        Assert.Equal(new[] { "Disable", "Enable" }, driver.WriteCalls);
    }

    [Fact]
    public async Task SetConservationModeAsync_Steps1_2_3_4_5_6_DoNotStartCooldown_WhileStep7StartsCooldown()
    {
        var elevated = false;
        var driver = new FakeConservationDriver();
        var timeProvider = new FakeTimeProvider();
        var sut = new BatteryConservationWriteService(TestHardware.Supported(), driver, () => elevated, TimeSpan.Zero, timeProvider);

        // Step 1: Invalid argument
        Assert.Equal(SetConservationModeResultCode.RejectedInvalidArgument, (await sut.SetConservationModeAsync(null)).ResultCode);

        // Step 2: Not elevated
        Assert.Equal(SetConservationModeResultCode.RequiresAdmin, (await sut.SetConservationModeAsync(false)).ResultCode);
        elevated = true;

        // Step 4: Failed pre-read
        driver.ReadQueue.Enqueue(new EnergyDrvReading(CapabilityStatus.Error, null, "Read failed"));
        Assert.Equal(SetConservationModeResultCode.DriverError, (await sut.SetConservationModeAsync(false)).ResultCode);

        // Step 5: Unexpected state (0 and RapidCharge)
        driver.ReadQueue.Enqueue(MakeSupportedReading(0u));
        Assert.Equal(SetConservationModeResultCode.RejectedUnexpectedState, (await sut.SetConservationModeAsync(false)).ResultCode);
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860004u));
        Assert.Equal(SetConservationModeResultCode.RejectedUnexpectedState, (await sut.SetConservationModeAsync(false)).ResultCode);

        // Step 6: NoChange
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860022u));
        Assert.Equal(SetConservationModeResultCode.NoChange, (await sut.SetConservationModeAsync(true)).ResultCode);

        // None of the above armed cooldown -> immediate Step 7 write succeeds!
        driver.ReadQueue.Enqueue(MakeSupportedReading(0x00860022u));
        driver.ExceptionOnDisable = new ConservationWriteStepException(1, "Write failed at step 1: simulated");
        var step1Fail = await sut.SetConservationModeAsync(false);
        Assert.Equal(SetConservationModeResultCode.DriverError, step1Fail.ResultCode);
        Assert.Contains("step 1", step1Fail.Error, StringComparison.OrdinalIgnoreCase);

        // Step 7 failure MUST have started cooldown (Step 3 now triggers!)
        var cooledDown = await sut.SetConservationModeAsync(false);
        Assert.Equal(SetConservationModeResultCode.RejectedCooldown, cooledDown.ResultCode);
    }

    private sealed class DelegatingDriver(Queue<EnergyDrvReading> reads, EnergyDrvConservationDriver inner) : IEnergyDrvConservationDriver
    {
        public EnergyDrvReading ReadFresh() => reads.Dequeue();
        public Task EnableConservationAsync(CancellationToken ct = default) => inner.EnableConservationAsync(ct);
        public Task DisableConservationAsync(CancellationToken ct = default) => inner.DisableConservationAsync(ct);
    }
}
