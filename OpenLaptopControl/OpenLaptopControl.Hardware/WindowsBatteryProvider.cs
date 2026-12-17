using System.Management;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Read-only Windows WMI reader for root\WMI\BatteryCycleCount and root\WMI\BatteryStatus.
/// Verified readable non-elevated on LOQ 15IRX10 (83JE).
/// </summary>
public sealed class WindowsBatteryProvider : IBatteryPowerSource
{
    private const string WmiNamespace = @"\\.\root\WMI";

    public bool? IsPowerOnline() => Read().PowerOnline;

    public WindowsBatteryReading Read()
    {
        try
        {
            var scope = new ManagementScope(WmiNamespace);
            scope.Connect();

            int? cycleCount = ReadFirstProperty<uint>(scope, "SELECT CycleCount FROM BatteryCycleCount", "CycleCount") is { } c
                ? checked((int)c)
                : null;

            bool? powerOnline = null;
            bool? charging = null;
            bool? discharging = null;

            using var statusSearcher = new ManagementObjectSearcher(
                scope,
                new ObjectQuery("SELECT PowerOnline, Charging, Discharging FROM BatteryStatus"));
            using var statusCollection = statusSearcher.Get();
            using var statusObj = statusCollection.Cast<ManagementObject>().FirstOrDefault();

            if (statusObj is not null)
            {
                powerOnline = TryReadBool(statusObj, "PowerOnline");
                charging = TryReadBool(statusObj, "Charging");
                discharging = TryReadBool(statusObj, "Discharging");
            }

            return new WindowsBatteryReading(cycleCount, powerOnline, charging, discharging, null);
        }
        catch (Exception ex)
        {
            return new WindowsBatteryReading(null, null, null, null, ex.Message);
        }
    }

    private static T? ReadFirstProperty<T>(ManagementScope scope, string query, string propertyName)
        where T : struct
    {
        using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(query));
        using var collection = searcher.Get();
        using var obj = collection.Cast<ManagementObject>().FirstOrDefault();
        if (obj?[propertyName] is null)
        {
            return null;
        }

        return (T)Convert.ChangeType(obj[propertyName], typeof(T));
    }

    private static bool? TryReadBool(ManagementObject obj, string propertyName) =>
        obj[propertyName] is null ? null : Convert.ToBoolean(obj[propertyName]);
}

public sealed record WindowsBatteryReading(
    int? CycleCount,
    bool? PowerOnline,
    bool? Charging,
    bool? Discharging,
    string? Error);
