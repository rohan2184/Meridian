using System.Management;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Non-elevated, read-only PnP health reader for Win32_VideoController.
/// Surfaces driver fault states such as Code 43 (CM_PROB_FAILED_POST_START).
/// </summary>
public sealed class DisplayPnpHealthProvider
{
    private const string CimNamespace = @"\\.\root\cimv2";
    private const string VideoControllerQuery = "SELECT Name, Status, ConfigManagerErrorCode FROM Win32_VideoController";

    public DisplayPnpReading ReadDiscreteGpuHealth()
    {
        try
        {
            var scope = new ManagementScope(CimNamespace);
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(VideoControllerQuery));
            using var collection = searcher.Get();

            foreach (var obj in collection.Cast<ManagementObject>())
            {
                using (obj)
                {
                    var name = obj["Name"]?.ToString();
                    if (!IsDiscreteNvidiaAdapter(name))
                    {
                        continue;
                    }

                    var status = obj["Status"]?.ToString();
                    uint? errorCode = obj["ConfigManagerErrorCode"] is null
                        ? null
                        : Convert.ToUInt32(obj["ConfigManagerErrorCode"]);

                    return new DisplayPnpReading(name, status, errorCode, null);
                }
            }

            return new DisplayPnpReading(null, null, null, "No discrete NVIDIA Win32_VideoController found.");
        }
        catch (Exception ex)
        {
            return new DisplayPnpReading(null, null, null, ex.Message);
        }
    }

    public static bool IsDiscreteNvidiaAdapter(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        (name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
         name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
         name.Contains("RTX", StringComparison.OrdinalIgnoreCase));
}

public sealed record DisplayPnpReading(
    string? AdapterName,
    string? Status,
    uint? ConfigManagerErrorCode,
    string? Error);
