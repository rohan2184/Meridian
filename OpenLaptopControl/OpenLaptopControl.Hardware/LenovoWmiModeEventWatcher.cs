using System.Management;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

public interface IWmiModeEventStatusProvider
{
    WmiEventStatus GetStatus();
}

internal interface IWmiEventSubscription : IDisposable
{
    event Action<IReadOnlyDictionary<string, object?>>? EventReceived;
    void Start();
    void Stop();
}

public sealed record WmiModeEventRecord(
    string ClassName,
    DateTimeOffset TimestampUtc,
    uint? RawMode,
    string? DecodedMode,
    IReadOnlyDictionary<string, string> RawProperties);

/// <summary>
/// Read-only WMI event watcher for root\WMI Lenovo GameZone mode-change event classes.
/// Starts only when the hosting process is elevated; subscribes each class in its own try/catch;
/// logs all raw property values and decodes only SmartFanMode and ThermalMode (never PowerChargeMode).
/// </summary>
public sealed class LenovoWmiModeEventWatcher : IWmiModeEventStatusProvider, IDisposable
{
    public const string SmartFanModeEventClass = "LENOVO_GAMEZONE_SMART_FAN_MODE_EVENT";
    public const string ThermalModeEventClass = "LENOVO_GAMEZONE_THERMAL_MODE_EVENT";
    public const string PowerChargeModeEventClass = "LENOVO_GAMEZONE_POWER_CHARGE_MODE_EVENT";

    public static readonly IReadOnlyList<string> WatchedClasses =
    [
        SmartFanModeEventClass,
        ThermalModeEventClass,
        PowerChargeModeEventClass
    ];

    private const string WmiNamespace = @"\\.\root\WMI";

    private readonly Func<bool> _isServiceElevatedProvider;
    private readonly TimeProvider _timeProvider;
    private readonly Func<string, IWmiEventSubscription> _subscriptionFactory;
    private readonly Action<WmiModeEventRecord>? _onEvent;
    private readonly Action<string, Exception>? _onSubscriptionError;
    private readonly Lock _sync = new();
    private readonly Dictionary<string, IWmiEventSubscription> _subscriptions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WmiEventClassStatus> _classStates = new(StringComparer.Ordinal);
    private DateTimeOffset? _lastEventUtc;
    private uint? _lastRawValue;
    private string? _overallError;
    private bool _disposed;

    public LenovoWmiModeEventWatcher(
        Func<bool>? isServiceElevatedProvider = null,
        TimeProvider? timeProvider = null,
        Action<WmiModeEventRecord>? onEvent = null,
        Action<string, Exception>? onSubscriptionError = null)
        : this(
            isServiceElevatedProvider,
            timeProvider,
            subscriptionFactory: null,
            onEvent,
            onSubscriptionError)
    {
    }

    internal LenovoWmiModeEventWatcher(
        Func<bool>? isServiceElevatedProvider,
        TimeProvider? timeProvider,
        Func<string, IWmiEventSubscription>? subscriptionFactory,
        Action<WmiModeEventRecord>? onEvent = null,
        Action<string, Exception>? onSubscriptionError = null)
    {
        _isServiceElevatedProvider = isServiceElevatedProvider ?? CapabilityProbeService.IsProcessElevated;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _subscriptionFactory = subscriptionFactory ?? CreateRealSubscription;
        _onEvent = onEvent;
        _onSubscriptionError = onSubscriptionError;

        foreach (var className in WatchedClasses)
        {
            _classStates[className] = new WmiEventClassStatus();
        }
    }

    public void Start()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            if (!_isServiceElevatedProvider())
            {
                _overallError = "RequiresAdmin";
                foreach (var className in WatchedClasses)
                {
                    _classStates[className] = new WmiEventClassStatus
                    {
                        Subscribed = false,
                        Error = "RequiresAdmin"
                    };
                }

                return;
            }

            _overallError = null;
            var errors = new List<string>();

            foreach (var className in WatchedClasses)
            {
                if (_subscriptions.ContainsKey(className))
                {
                    continue;
                }

                IWmiEventSubscription? subscription = null;
                try
                {
                    subscription = _subscriptionFactory(className);
                    subscription.EventReceived += props => HandleEvent(className, props);
                    subscription.Start();

                    _subscriptions[className] = subscription;
                    _classStates[className] = _classStates[className] with
                    {
                        Subscribed = true,
                        Error = null
                    };
                }
                catch (Exception ex)
                {
                    try
                    {
                        subscription?.Dispose();
                    }
                    catch
                    {
                        // Best-effort cleanup on failed subscription.
                    }

                    _classStates[className] = _classStates[className] with
                    {
                        Subscribed = false,
                        Error = ex.Message
                    };
                    errors.Add($"{className}: {ex.Message}");
                    _onSubscriptionError?.Invoke(className, ex);
                }
            }

            if (errors.Count > 0)
            {
                _overallError = string.Join(" | ", errors);
            }
        }
    }

    public void Stop()
    {
        List<IWmiEventSubscription> toStop;
        lock (_sync)
        {
            toStop = [.. _subscriptions.Values];
            _subscriptions.Clear();

            foreach (var className in WatchedClasses)
            {
                _classStates[className] = _classStates[className] with { Subscribed = false };
            }
        }

        foreach (var sub in toStop)
        {
            try
            {
                sub.Stop();
            }
            catch
            {
                // Ignore stop errors during shutdown.
            }

            try
            {
                sub.Dispose();
            }
            catch
            {
                // Ignore dispose errors during shutdown.
            }
        }
    }

    public WmiEventStatus GetStatus()
    {
        lock (_sync)
        {
            var subscribed = WatchedClasses
                .Where(c => _classStates.TryGetValue(c, out var s) && s.Subscribed)
                .ToArray();

            var classesCopy = new Dictionary<string, WmiEventClassStatus>(StringComparer.Ordinal);
            foreach (var className in WatchedClasses)
            {
                classesCopy[className] = _classStates[className];
            }

            return new WmiEventStatus
            {
                SubscribedClasses = subscribed,
                Classes = classesCopy,
                LastEventUtc = _lastEventUtc,
                LastRawValue = _lastRawValue,
                Error = _overallError
            };
        }
    }

    /// <summary>
    /// Decodes only SmartFanMode and ThermalMode event values.
    /// PowerChargeMode event values are deliberately NOT decoded (meaning UNVERIFIED per D17).
    /// </summary>
    public static string? DecodeModeProperty(string className, uint? rawMode)
    {
        if (!rawMode.HasValue)
        {
            return null;
        }

        if (string.Equals(className, SmartFanModeEventClass, StringComparison.Ordinal) ||
            string.Equals(className, ThermalModeEventClass, StringComparison.Ordinal))
        {
            return LenovoWmiProvider.MapSmartFanMode(unchecked((int)rawMode.Value)).ToString();
        }

        return null;
    }

    internal void HandleEvent(string className, IReadOnlyDictionary<string, object?> rawProperties)
    {
        var now = _timeProvider.GetUtcNow();
        uint? rawMode = null;

        if (rawProperties.TryGetValue("mode", out var modeObj) && modeObj is not null)
        {
            try
            {
                rawMode = Convert.ToUInt32(modeObj);
            }
            catch
            {
                rawMode = null;
            }
        }

        var decoded = DecodeModeProperty(className, rawMode);

        var formattedProps = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kvp in rawProperties)
        {
            formattedProps[kvp.Key] = FormatPropertyValue(kvp.Value);
        }

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            var prev = _classStates.TryGetValue(className, out var existing)
                ? existing
                : new WmiEventClassStatus();

            _classStates[className] = prev with
            {
                EventCount = prev.EventCount + 1,
                LastEventUtc = now,
                LastRawValue = rawMode,
                LastDecodedMode = decoded
            };

            _lastEventUtc = now;
            _lastRawValue = rawMode;
        }

        _onEvent?.Invoke(new WmiModeEventRecord(
            ClassName: className,
            TimestampUtc: now,
            RawMode: rawMode,
            DecodedMode: decoded,
            RawProperties: formattedProps));
    }

    private static string FormatPropertyValue(object? value) => value switch
    {
        null => "null",
        byte[] bytes => bytes.Length <= 16
            ? $"byte[{bytes.Length}]:0x{Convert.ToHexString(bytes)}"
            : $"byte[{bytes.Length}]",
        Array arr => $"[{string.Join(",", arr.Cast<object?>().Select(FormatPropertyValue))}]",
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "null"
    };

    private static IWmiEventSubscription CreateRealSubscription(string className) =>
        new ManagementWmiEventSubscription(WmiNamespace, $"SELECT * FROM {className}");

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Stop();
    }

    private sealed class ManagementWmiEventSubscription : IWmiEventSubscription
    {
        private readonly ManagementEventWatcher _watcher;

        public ManagementWmiEventSubscription(string wmiNamespace, string wqlQuery)
        {
            var scope = new ManagementScope(wmiNamespace);
            scope.Connect();
            _watcher = new ManagementEventWatcher(scope, new WqlEventQuery(wqlQuery));
            _watcher.EventArrived += OnEventArrived;
        }

        public event Action<IReadOnlyDictionary<string, object?>>? EventReceived;

        public void Start() => _watcher.Start();

        public void Stop() => _watcher.Stop();

        private void OnEventArrived(object sender, EventArrivedEventArgs e)
        {
            var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (PropertyData prop in e.NewEvent.Properties)
            {
                dict[prop.Name] = prop.Value;
            }

            EventReceived?.Invoke(dict);
        }

        public void Dispose()
        {
            _watcher.EventArrived -= OnEventArrived;
            _watcher.Dispose();
        }
    }
}
