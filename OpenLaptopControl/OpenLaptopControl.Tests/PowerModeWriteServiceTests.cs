using OpenLaptopControl.Core.Ipc;
using OpenLaptopControl.Hardware;

namespace OpenLaptopControl.Tests;

public sealed class PowerModeWriteServiceTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class FakePowerModeWriter : ILenovoPowerModeWriter
    {
        public int? CurrentSmartFanMode { get; set; } = 1;
        public int? CurrentThermalMode { get; set; } = 1;
        public int? PostWriteSmartFanMode { get; set; }
        public int? PostWriteThermalMode { get; set; }
        public Exception? ExceptionOnWrite { get; set; }
        public Exception? ExceptionOnRead { get; set; }

        public int ReadSmartFanCalls { get; private set; }
        public int ReadThermalCalls { get; private set; }
        public List<uint> WriteCalls { get; } = [];

        public int? GetSmartFanMode()
        {
            ReadSmartFanCalls++;
            if (ExceptionOnRead is not null)
            {
                throw ExceptionOnRead;
            }

            return CurrentSmartFanMode;
        }

        public int? GetThermalMode()
        {
            ReadThermalCalls++;
            if (ExceptionOnRead is not null)
            {
                throw ExceptionOnRead;
            }

            return CurrentThermalMode;
        }

        public void SetSmartFanMode(uint mode)
        {
            WriteCalls.Add(mode);
            if (ExceptionOnWrite is not null)
            {
                throw ExceptionOnWrite;
            }

            CurrentSmartFanMode = PostWriteSmartFanMode ?? (int)mode;
            CurrentThermalMode = PostWriteThermalMode ?? (int)mode;
        }
    }

    private sealed class FakeBatteryPowerSource(bool? powerOnline) : IBatteryPowerSource
    {
        public bool? PowerOnline { get; set; } = powerOnline;
        public int CallCount { get; private set; }

        public bool? IsPowerOnline()
        {
            CallCount++;
            return PowerOnline;
        }
    }

    [Theory]
    [InlineData(224)]
    [InlineData(255)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(99)]
    [InlineData(null)]
    public async Task SetSmartFanModeAsync_RejectsInvalidTargets_WithoutTouchingWmi(int? targetMode)
    {
        var writer = new FakePowerModeWriter();
        var battery = new FakeBatteryPowerSource(true);
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero);

        var result = await sut.SetSmartFanModeAsync(targetMode);

        Assert.False(result.Success);
        Assert.Equal("Rejected_InvalidMode", result.ResultCode);
        Assert.Equal(0, writer.ReadSmartFanCalls);
        Assert.Equal(0, writer.ReadThermalCalls);
        Assert.Empty(writer.WriteCalls);
        Assert.Equal(0, battery.CallCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task SetSmartFanModeAsync_RejectsNonElevatedService_WithoutTouchingWmi(int targetMode)
    {
        var writer = new FakePowerModeWriter();
        var battery = new FakeBatteryPowerSource(true);
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => false, TimeSpan.Zero);

        var result = await sut.SetSmartFanModeAsync(targetMode);

        Assert.False(result.Success);
        Assert.Equal("RequiresAdmin", result.ResultCode);
        Assert.Equal(targetMode, result.RequestedMode);
        Assert.Equal(0, writer.ReadSmartFanCalls);
        Assert.Equal(0, writer.ReadThermalCalls);
        Assert.Empty(writer.WriteCalls);
        Assert.Equal(0, battery.CallCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task SetSmartFanModeAsync_RejectsPerformanceOnBatteryOrUnknownAc_WithoutTouchingWmi(bool? powerOnline)
    {
        var writer = new FakePowerModeWriter();
        var battery = new FakeBatteryPowerSource(powerOnline);
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero);

        var result = await sut.SetSmartFanModeAsync(3);

        Assert.False(result.Success);
        Assert.Equal("Rejected_AcRequired", result.ResultCode);
        Assert.Equal(3, result.RequestedMode);
        Assert.Equal(1, battery.CallCount);
        Assert.Equal(0, writer.ReadSmartFanCalls);
        Assert.Empty(writer.WriteCalls);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(1, null)]
    [InlineData(2, null)]
    public async Task SetSmartFanModeAsync_AllowsQuietAndBalance_WhileOnBattery(int targetMode, bool? powerOnline)
    {
        var writer = new FakePowerModeWriter { CurrentSmartFanMode = targetMode == 1 ? 2 : 1 };
        var battery = new FakeBatteryPowerSource(powerOnline);
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero);

        var result = await sut.SetSmartFanModeAsync(targetMode);

        Assert.True(result.Success);
        Assert.Equal("OK", result.ResultCode);
        Assert.Single(writer.WriteCalls, (uint)targetMode);
        Assert.Equal(targetMode, result.ObservedSmartFanMode);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public async Task SetSmartFanModeAsync_SucceedsAndReturnsReadBackFields(int initialMode, int targetMode)
    {
        var writer = new FakePowerModeWriter
        {
            CurrentSmartFanMode = initialMode,
            CurrentThermalMode = initialMode
        };
        var battery = new FakeBatteryPowerSource(true);
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero);

        var result = await sut.SetSmartFanModeAsync(targetMode);

        Assert.True(result.Success);
        Assert.Equal("OK", result.ResultCode);
        Assert.Equal(initialMode, result.PreviousMode);
        Assert.Equal(targetMode, result.RequestedMode);
        Assert.Equal(targetMode, result.ObservedSmartFanMode);
        Assert.Equal(targetMode, result.ObservedThermalMode);
        Assert.Null(result.Error);
        Assert.Single(writer.WriteCalls, (uint)targetMode);
        Assert.Equal(2, writer.ReadSmartFanCalls);
        Assert.Equal(1, writer.ReadThermalCalls);
    }

    [Fact]
    public async Task UnrecognizedPostWriteMode_ReportsUncertainAndBlocksWrites()
    {
        var guard = TestHardware.Supported();
        var writer = new FakePowerModeWriter { PostWriteSmartFanMode = 255 };
        var sut = new PowerModeWriteService(guard, writer, new FakeBatteryPowerSource(true), () => true, TimeSpan.Zero);
        var result = await sut.SetSmartFanModeAsync(2);
        Assert.False(result.Success);
        Assert.Equal(WriteSafetyCode.StateUncertain, result.ResultCode);
        Assert.NotNull(guard.ReadOnlyReason());
        writer.CurrentSmartFanMode = 2;
        Assert.Null(guard.ReadOnlyReason());
        Assert.Single(writer.WriteCalls);
    }

    [Fact]
    public async Task SetSmartFanModeAsync_ReturnsExternalChangeDetected_WithoutRetrying_WhenReadBackDiffers()
    {
        var writer = new FakePowerModeWriter
        {
            CurrentSmartFanMode = 1,
            CurrentThermalMode = 1,
            PostWriteSmartFanMode = 1,
            PostWriteThermalMode = 1
        };
        var battery = new FakeBatteryPowerSource(true);
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero);

        var result = await sut.SetSmartFanModeAsync(2);

        Assert.False(result.Success);
        Assert.Equal("ExternalChangeDetected", result.ResultCode);
        Assert.Equal(1, result.PreviousMode);
        Assert.Equal(2, result.RequestedMode);
        Assert.Equal(1, result.ObservedSmartFanMode);
        Assert.Equal(1, result.ObservedThermalMode);
        Assert.NotNull(result.Error);
        Assert.Single(writer.WriteCalls);
    }

    [Fact]
    public async Task SetSmartFanModeAsync_ReturnsWmiErrorWithExactText_AndDoesNotRetry()
    {
        const string expectedError = "WMI provider failure: Generic failure";
        var writer = new FakePowerModeWriter
        {
            CurrentSmartFanMode = 1,
            ExceptionOnWrite = new InvalidOperationException(expectedError)
        };
        var battery = new FakeBatteryPowerSource(true);
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero);

        var result = await sut.SetSmartFanModeAsync(2);

        Assert.False(result.Success);
        Assert.Equal("WmiError", result.ResultCode);
        Assert.Equal(1, result.PreviousMode);
        Assert.Equal(2, result.RequestedMode);
        Assert.Equal(expectedError, result.Error);
        Assert.Single(writer.WriteCalls);
    }

    [Fact]
    public async Task SetSmartFanModeAsync_BackToBackWithinCooldown_ReturnsRejectedCooldown_WithoutTouchingWmi()
    {
        var writer = new FakePowerModeWriter { CurrentSmartFanMode = 1, CurrentThermalMode = 1 };
        var battery = new FakeBatteryPowerSource(true);
        var timeProvider = new FakeTimeProvider();
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero, timeProvider);

        var first = await sut.SetSmartFanModeAsync(2);
        timeProvider.Advance(TimeSpan.FromMilliseconds(1999));
        var second = await sut.SetSmartFanModeAsync(1);

        Assert.True(first.Success);
        Assert.Equal(SetSmartFanModeResultCode.Ok, first.ResultCode);

        Assert.False(second.Success);
        Assert.Equal(SetSmartFanModeResultCode.RejectedCooldown, second.ResultCode);
        Assert.Null(second.PreviousMode);
        Assert.Equal(1, second.RequestedMode);
        Assert.Null(second.ObservedSmartFanMode);
        Assert.Null(second.ObservedThermalMode);
        Assert.Contains("2 seconds", second.Error);

        Assert.Single(writer.WriteCalls, 2u);
        Assert.Equal(2, writer.ReadSmartFanCalls);
        Assert.Equal(1, writer.ReadThermalCalls);
    }

    [Fact]
    public async Task SetSmartFanModeAsync_AfterCooldownElapses_AllowsSecondWrite()
    {
        var writer = new FakePowerModeWriter { CurrentSmartFanMode = 1, CurrentThermalMode = 1 };
        var battery = new FakeBatteryPowerSource(true);
        var timeProvider = new FakeTimeProvider();
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero, timeProvider);

        var first = await sut.SetSmartFanModeAsync(2);
        timeProvider.Advance(TimeSpan.FromSeconds(2));
        var second = await sut.SetSmartFanModeAsync(3);

        Assert.True(first.Success);
        Assert.Equal(SetSmartFanModeResultCode.Ok, first.ResultCode);

        Assert.True(second.Success);
        Assert.Equal(SetSmartFanModeResultCode.Ok, second.ResultCode);
        Assert.Equal(2, second.PreviousMode);
        Assert.Equal(3, second.ObservedSmartFanMode);
        Assert.Equal(new uint[] { 2u, 3u }, writer.WriteCalls);
    }

    [Fact]
    public async Task SetSmartFanModeAsync_RejectedCalls_DoNotArmCooldown()
    {
        var elevated = false;
        var writer = new FakePowerModeWriter { CurrentSmartFanMode = 1, CurrentThermalMode = 1 };
        var battery = new FakeBatteryPowerSource(false);
        var timeProvider = new FakeTimeProvider();
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => elevated, TimeSpan.Zero, timeProvider);

        var invalid = await sut.SetSmartFanModeAsync(224);
        Assert.Equal(SetSmartFanModeResultCode.RejectedInvalidMode, invalid.ResultCode);

        var nonAdmin = await sut.SetSmartFanModeAsync(2);
        Assert.Equal(SetSmartFanModeResultCode.RequiresAdmin, nonAdmin.ResultCode);

        elevated = true;
        var acRequired = await sut.SetSmartFanModeAsync(3);
        Assert.Equal(SetSmartFanModeResultCode.RejectedAcRequired, acRequired.ResultCode);

        battery.PowerOnline = true;
        var valid = await sut.SetSmartFanModeAsync(2);
        Assert.True(valid.Success);
        Assert.Equal(SetSmartFanModeResultCode.Ok, valid.ResultCode);
        Assert.Single(writer.WriteCalls, 2u);
    }

    [Fact]
    public async Task SetSmartFanModeAsync_InvalidTargetDuringActiveCooldown_ReturnsRejectedInvalidMode()
    {
        var writer = new FakePowerModeWriter { CurrentSmartFanMode = 1, CurrentThermalMode = 1 };
        var battery = new FakeBatteryPowerSource(true);
        var timeProvider = new FakeTimeProvider();
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero, timeProvider);

        var first = await sut.SetSmartFanModeAsync(2);
        Assert.True(first.Success);

        timeProvider.Advance(TimeSpan.FromMilliseconds(500));
        var invalidDuringCooldown = await sut.SetSmartFanModeAsync(224);

        Assert.False(invalidDuringCooldown.Success);
        Assert.Equal(SetSmartFanModeResultCode.RejectedInvalidMode, invalidDuringCooldown.ResultCode);
        Assert.Single(writer.WriteCalls, 2u);
    }

    [Fact]
    public async Task SetSmartFanModeAsync_ExternalChangeAndWmiWriteThrow_StillArmCooldown()
    {
        var writer = new FakePowerModeWriter
        {
            CurrentSmartFanMode = 1,
            CurrentThermalMode = 1,
            PostWriteSmartFanMode = 1,
            PostWriteThermalMode = 1
        };
        var battery = new FakeBatteryPowerSource(true);
        var timeProvider = new FakeTimeProvider();
        var sut = new PowerModeWriteService(TestHardware.Supported(), writer, battery, () => true, TimeSpan.Zero, timeProvider);

        var external = await sut.SetSmartFanModeAsync(2);
        Assert.Equal(SetSmartFanModeResultCode.ExternalChangeDetected, external.ResultCode);

        var cooledDownAfterExternal = await sut.SetSmartFanModeAsync(1);
        Assert.Equal(SetSmartFanModeResultCode.RejectedCooldown, cooledDownAfterExternal.ResultCode);
        Assert.Single(writer.WriteCalls, 2u);

        timeProvider.Advance(TimeSpan.FromSeconds(2));
        writer.ExceptionOnWrite = new InvalidOperationException("Simulated write fault");
        var writeError = await sut.SetSmartFanModeAsync(2);
        Assert.Equal(SetSmartFanModeResultCode.WmiError, writeError.ResultCode);

        var cooledDownAfterError = await sut.SetSmartFanModeAsync(1);
        Assert.Equal(SetSmartFanModeResultCode.RejectedCooldown, cooledDownAfterError.ResultCode);
        Assert.Equal(new uint[] { 2u, 2u }, writer.WriteCalls);
    }
}
