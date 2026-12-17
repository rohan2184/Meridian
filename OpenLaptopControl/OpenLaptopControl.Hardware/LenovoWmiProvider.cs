using System.Management;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Read-only WMI reader for root\WMI\LENOVO_GAMEZONE_DATA.
/// Never invokes Set* methods. Gracefully reports RequiresAdmin on AccessDenied.
/// </summary>
public sealed class LenovoWmiProvider
{
    private const string WmiNamespace = @"\\.\root\WMI";
    private const string GameZoneQuery = "SELECT * FROM LENOVO_GAMEZONE_DATA";

    public GameZoneReading ReadAll()
    {
        try
        {
            var scope = new ManagementScope(WmiNamespace);
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(GameZoneQuery));
            using var collection = searcher.Get();
            using var instance = collection.Cast<ManagementObject>().FirstOrDefault();

            if (instance is null)
            {
                return GameZoneReading.NotFound();
            }

            return new GameZoneReading(
                AccessDenied: false,
                InstancePresent: true,
                SmartFanMode: InvokeOutUInt32(instance, "GetSmartFanMode"),
                ThermalMode: InvokeOutUInt32(instance, "GetThermalMode"),
                CpuTemp: InvokeOutUInt32(instance, "GetCPUTemp"),
                GpuTemp: InvokeOutUInt32(instance, "GetGPUTemp"),
                IgpuModeStatus: InvokeOutUInt32(instance, "GetIGPUModeStatus"),
                PowerChargeMode: InvokeOutUInt32(instance, "GetPowerChargeMode"),
                IsSupportSmartFan: InvokeOutUInt32(instance, "IsSupportSmartFan"),
                IsSupportFanCooling: InvokeOutUInt32(instance, "IsSupportFanCooling"),
                IsSupportIgpuMode: InvokeOutUInt32(instance, "IsSupportIGPUMode"));
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            return GameZoneReading.Denied(ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return GameZoneReading.Denied(ex.Message);
        }
        catch (Exception ex)
        {
            return GameZoneReading.Failed(ex.Message);
        }
    }

    private static WmiMethodResult InvokeOutUInt32(ManagementObject instance, string methodName)
    {
        try
        {
            using var outParams = instance.InvokeMethod(methodName, null, null);
            if (outParams is null || outParams["Data"] is null)
            {
                return new WmiMethodResult(CapabilityStatus.NotSupported, null, "No Data output returned.");
            }

            var value = Convert.ToInt32(outParams["Data"]);
            return new WmiMethodResult(CapabilityStatus.Supported, value, null);
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            return new WmiMethodResult(CapabilityStatus.RequiresAdmin, null, ex.Message);
        }
        catch (ManagementException ex) when (ex.ErrorCode is ManagementStatus.InvalidObject or ManagementStatus.NotSupported or ManagementStatus.InvalidMethod)
        {
            return new WmiMethodResult(CapabilityStatus.NotSupported, null, ex.Message);
        }
        catch (Exception ex)
        {
            return new WmiMethodResult(CapabilityStatus.Error, null, ex.Message);
        }
    }

    private static bool IsAccessDenied(ManagementException ex) =>
        ex.ErrorCode == ManagementStatus.AccessDenied ||
        ex.Message.Contains("Access denied", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Maps raw SmartFanMode values (1=Quiet, 2=Balance, 3=Performance, 224=Extreme, 255=Custom).
    /// Any other raw value maps to PowerMode.Unknown while the raw integer is kept in the DTO.
    /// </summary>
    public static PowerMode MapSmartFanMode(int? rawValue) => rawValue switch
    {
        1 => PowerMode.Quiet,
        2 => PowerMode.Balance,
        3 => PowerMode.Performance,
        224 => PowerMode.Extreme,
        255 => PowerMode.Custom,
        _ => PowerMode.Unknown
    };
}

public sealed record WmiMethodResult(CapabilityStatus Status, int? Value, string? Error);

public sealed record GameZoneReading(
    bool AccessDenied,
    bool InstancePresent,
    WmiMethodResult SmartFanMode,
    WmiMethodResult ThermalMode,
    WmiMethodResult CpuTemp,
    WmiMethodResult GpuTemp,
    WmiMethodResult IgpuModeStatus,
    WmiMethodResult PowerChargeMode,
    WmiMethodResult IsSupportSmartFan,
    WmiMethodResult IsSupportFanCooling,
    WmiMethodResult IsSupportIgpuMode,
    string? Error = null)
{
    public static GameZoneReading Denied(string message)
    {
        var denied = new WmiMethodResult(CapabilityStatus.RequiresAdmin, null, message);
        return new GameZoneReading(true, false, denied, denied, denied, denied, denied, denied, denied, denied, denied, message);
    }

    public static GameZoneReading NotFound()
    {
        var missing = new WmiMethodResult(CapabilityStatus.NotSupported, null, "LENOVO_GAMEZONE_DATA instance not found.");
        return new GameZoneReading(false, false, missing, missing, missing, missing, missing, missing, missing, missing, missing, "Instance not found");
    }

    public static GameZoneReading Failed(string message)
    {
        var err = new WmiMethodResult(CapabilityStatus.Error, null, message);
        return new GameZoneReading(false, false, err, err, err, err, err, err, err, err, err, message);
    }
}
