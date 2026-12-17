using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Hardware;

namespace OpenLaptopControl.Tests;

public sealed class WmiModeEventWatcherTests
{
    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = new(2026, 12, 16, 12, 30, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class FakeEventSubscription : IWmiEventSubscription
    {
        public event Action<IReadOnlyDictionary<string, object?>>? EventReceived;
        public bool Started { get; private set; }
        public bool Stopped { get; private set; }
        public bool Disposed { get; private set; }

        public void Start() => Started = true;
        public void Stop() => Stopped = true;
        public void Dispose() => Disposed = true;

        public void Raise(IReadOnlyDictionary<string, object?> props) => EventReceived?.Invoke(props);
    }

    [Fact]
    public void Start_WhenNotElevated_DoesNotSubscribe_AndReportsRequiresAdminCapability()
    {
        var created = 0;
        using var watcher = new LenovoWmiModeEventWatcher(
            isServiceElevatedProvider: () => false,
            timeProvider: new FakeTimeProvider(),
            subscriptionFactory: _ =>
            {
                created++;
                return new FakeEventSubscription();
            });

        watcher.Start();
        var status = watcher.GetStatus();

        Assert.Equal(0, created);
        Assert.Empty(status.SubscribedClasses);
        Assert.Equal("RequiresAdmin", status.Error);
        Assert.All(status.Classes.Values, c =>
        {
            Assert.False(c.Subscribed);
            Assert.Equal("RequiresAdmin", c.Error);
        });

        var probe = new CapabilityProbeService(
            new LhmTelemetryProvider(),
            new LenovoWmiProvider(),
            new WindowsBatteryProvider(),
            new EnergyDrvReadProvider(),
            new CpuClockProvider(),
            new WindowsPowerPlanProvider(),
            new LenovoFeatureValueProvider(),
            new DisplayPnpHealthProvider(),
            watcher);

        var (snapshot, caps) = probe.Probe();
        Assert.Empty(snapshot.WmiEventStatus.SubscribedClasses);

        var cap = Assert.Single(caps, c => c.Key == "wmi.mode_events");
        Assert.Equal(CapabilityStatus.RequiresAdmin, cap.Status);
    }

    [Fact]
    public void EventDecoding_DecodesSmartFanAndThermalOnly_NeverDecodesPowerCharge()
    {
        Assert.Equal("Quiet", LenovoWmiModeEventWatcher.DecodeModeProperty(LenovoWmiModeEventWatcher.SmartFanModeEventClass, 1u));
        Assert.Equal("Balance", LenovoWmiModeEventWatcher.DecodeModeProperty(LenovoWmiModeEventWatcher.SmartFanModeEventClass, 2u));
        Assert.Equal("Performance", LenovoWmiModeEventWatcher.DecodeModeProperty(LenovoWmiModeEventWatcher.ThermalModeEventClass, 3u));
        Assert.Equal("Extreme", LenovoWmiModeEventWatcher.DecodeModeProperty(LenovoWmiModeEventWatcher.ThermalModeEventClass, 224u));
        Assert.Equal("Custom", LenovoWmiModeEventWatcher.DecodeModeProperty(LenovoWmiModeEventWatcher.ThermalModeEventClass, 255u));
        Assert.Null(LenovoWmiModeEventWatcher.DecodeModeProperty(LenovoWmiModeEventWatcher.PowerChargeModeEventClass, 1u));
        Assert.Null(LenovoWmiModeEventWatcher.DecodeModeProperty(LenovoWmiModeEventWatcher.PowerChargeModeEventClass, 2u));
    }

    [Fact]
    public void StartAndEvents_SubscribesEachClassInOwnTryCatch_RecordsRawPropertiesAndStopsOnDispose()
    {
        var subs = new Dictionary<string, FakeEventSubscription>(StringComparer.Ordinal);
        var records = new List<WmiModeEventRecord>();
        var subErrors = new List<string>();
        var timeProvider = new FakeTimeProvider();

        using var watcher = new LenovoWmiModeEventWatcher(
            isServiceElevatedProvider: () => true,
            timeProvider: timeProvider,
            subscriptionFactory: cls =>
            {
                if (cls == LenovoWmiModeEventWatcher.ThermalModeEventClass)
                {
                    throw new InvalidOperationException("Simulated thermal class subscribe failure");
                }

                var sub = new FakeEventSubscription();
                subs[cls] = sub;
                return sub;
            },
            onEvent: r => records.Add(r),
            onSubscriptionError: (cls, _) => subErrors.Add(cls));

        watcher.Start();
        var initialStatus = watcher.GetStatus();

        Assert.Equal(2, initialStatus.SubscribedClasses.Count);
        Assert.Contains(LenovoWmiModeEventWatcher.SmartFanModeEventClass, initialStatus.SubscribedClasses);
        Assert.Contains(LenovoWmiModeEventWatcher.PowerChargeModeEventClass, initialStatus.SubscribedClasses);
        Assert.DoesNotContain(LenovoWmiModeEventWatcher.ThermalModeEventClass, initialStatus.SubscribedClasses);
        Assert.Single(subErrors, LenovoWmiModeEventWatcher.ThermalModeEventClass);
        Assert.Contains("Simulated thermal class subscribe failure", initialStatus.Classes[LenovoWmiModeEventWatcher.ThermalModeEventClass].Error);

        subs[LenovoWmiModeEventWatcher.SmartFanModeEventClass].Raise(new Dictionary<string, object?>
        {
            ["Active"] = true,
            ["InstanceName"] = @"ACPI\PNP0C14\GMZN_0",
            ["mode"] = 2u,
            ["version"] = 8u,
            ["TIME_CREATED"] = 123456789UL
        });

        timeProvider.Advance(TimeSpan.FromSeconds(5));

        subs[LenovoWmiModeEventWatcher.PowerChargeModeEventClass].Raise(new Dictionary<string, object?>
        {
            ["Active"] = true,
            ["InstanceName"] = @"ACPI\PNP0C14\GMZN_0",
            ["mode"] = 1u,
            ["TIME_CREATED"] = 123456799UL
        });

        var afterStatus = watcher.GetStatus();
        Assert.Equal(1, afterStatus.Classes[LenovoWmiModeEventWatcher.SmartFanModeEventClass].EventCount);
        Assert.Equal(2u, afterStatus.Classes[LenovoWmiModeEventWatcher.SmartFanModeEventClass].LastRawValue);
        Assert.Equal("Balance", afterStatus.Classes[LenovoWmiModeEventWatcher.SmartFanModeEventClass].LastDecodedMode);

        Assert.Equal(1, afterStatus.Classes[LenovoWmiModeEventWatcher.PowerChargeModeEventClass].EventCount);
        Assert.Equal(1u, afterStatus.Classes[LenovoWmiModeEventWatcher.PowerChargeModeEventClass].LastRawValue);
        Assert.Null(afterStatus.Classes[LenovoWmiModeEventWatcher.PowerChargeModeEventClass].LastDecodedMode);

        Assert.Equal(1u, afterStatus.LastRawValue);
        Assert.Equal(2, records.Count);
        Assert.Equal("8", records[0].RawProperties["version"]);
        Assert.Null(records[1].DecodedMode);

        watcher.Stop();
        Assert.All(subs.Values, s =>
        {
            Assert.True(s.Stopped);
            Assert.True(s.Disposed);
        });
    }
}
