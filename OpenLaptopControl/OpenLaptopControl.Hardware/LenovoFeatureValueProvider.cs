using System.Management;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Strictly allowlisted, read-only WMI reader for root\WMI\LENOVO_OTHER_METHOD.GetFeatureValue.
/// </summary>
public sealed class LenovoFeatureValueProvider
{
    public const uint SupportedPowerModesId = 0x00070000u;
    public const uint FanFullSpeedId = 0x04020000u;
    public const uint CpuFanRpmId = 0x04030001u;
    public const uint GpuFanRpmId = 0x04030002u;

    private const string WmiNamespace = @"\\.\root\WMI";
    private const string OtherMethodQuery = "SELECT * FROM LENOVO_OTHER_METHOD";

    private static readonly uint[] AllowlistedIds =
    [
        SupportedPowerModesId,
        FanFullSpeedId,
        CpuFanRpmId,
        GpuFanRpmId
    ];

    public static IReadOnlyList<uint> AllowedFeatureIds => AllowlistedIds;

    public static bool IsAllowedFeatureId(uint featureId) =>
        featureId is SupportedPowerModesId or FanFullSpeedId or CpuFanRpmId or GpuFanRpmId;

    public static void ValidateAllowedFeatureId(uint featureId)
    {
        if (!IsAllowedFeatureId(featureId))
        {
            throw new ArgumentOutOfRangeException(
                nameof(featureId),
                $"0x{featureId:X8}",
                $"Feature ID 0x{featureId:X8} is not in the Stage 7 static read-only allowlist.");
        }
    }

    public static SupportedPowerModesResult DecodeSupportedPowerModes(uint rawMask)
    {
        var modes = new List<PowerMode>();
        if ((rawMask & (1u << 0)) != 0) modes.Add(PowerMode.Quiet);
        if ((rawMask & (1u << 1)) != 0) modes.Add(PowerMode.Balance);
        if ((rawMask & (1u << 2)) != 0) modes.Add(PowerMode.Performance);
        if ((rawMask & (1u << 4)) != 0) modes.Add(PowerMode.Extreme);
        if ((rawMask & (1u << 16)) != 0) modes.Add(PowerMode.Custom);

        return new SupportedPowerModesResult(rawMask, modes);
    }

    /// <summary>
    /// Reads a single allowlisted GetFeatureValue ID with zero retries.
    /// Rejects any non-allowlisted ID with ArgumentOutOfRangeException before touching WMI.
    /// </summary>
    public FeatureValueResult GetFeatureValue(uint featureId)
    {
        ValidateAllowedFeatureId(featureId);

        try
        {
            var scope = new ManagementScope(WmiNamespace);
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(OtherMethodQuery));
            using var collection = searcher.Get();
            using var instance = collection.Cast<ManagementObject>().FirstOrDefault();

            if (instance is null)
            {
                return new FeatureValueResult(CapabilityStatus.NotSupported, null, "LENOVO_OTHER_METHOD instance not found.");
            }

            return InvokeGetFeatureValue(instance, featureId);
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            return new FeatureValueResult(CapabilityStatus.RequiresAdmin, null, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new FeatureValueResult(CapabilityStatus.RequiresAdmin, null, ex.Message);
        }
        catch (Exception ex)
        {
            return new FeatureValueResult(CapabilityStatus.Error, null, ex.Message);
        }
    }

    /// <summary>
    /// Reads all four allowlisted GetFeatureValue IDs in one pass with zero retries.
    /// </summary>
    public FeatureValuesReading ReadAll()
    {
        try
        {
            var scope = new ManagementScope(WmiNamespace);
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(OtherMethodQuery));
            using var collection = searcher.Get();
            using var instance = collection.Cast<ManagementObject>().FirstOrDefault();

            if (instance is null)
            {
                return FeatureValuesReading.NotFound();
            }

            var supportedModesRaw = InvokeGetFeatureValue(instance, SupportedPowerModesId);
            var fanFullSpeed = InvokeGetFeatureValue(instance, FanFullSpeedId);
            var cpuFanRpm = InvokeGetFeatureValue(instance, CpuFanRpmId);
            var gpuFanRpm = InvokeGetFeatureValue(instance, GpuFanRpmId);

            SupportedPowerModesResult? decoded = supportedModesRaw.Status == CapabilityStatus.Supported && supportedModesRaw.Value.HasValue
                ? DecodeSupportedPowerModes(supportedModesRaw.Value.Value)
                : null;

            return new FeatureValuesReading(
                SupportedPowerModesRaw: supportedModesRaw,
                DecodedSupportedPowerModes: decoded,
                FanFullSpeed: fanFullSpeed,
                CpuFanRpm: cpuFanRpm,
                GpuFanRpm: gpuFanRpm);
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            return FeatureValuesReading.Denied(ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return FeatureValuesReading.Denied(ex.Message);
        }
        catch (Exception ex)
        {
            return FeatureValuesReading.Failed(ex.Message);
        }
    }

    private static FeatureValueResult InvokeGetFeatureValue(ManagementObject instance, uint featureId)
    {
        ValidateAllowedFeatureId(featureId);

        try
        {
            using var inParams = instance.GetMethodParameters("GetFeatureValue");
            inParams["IDs"] = featureId;

            using var outParams = instance.InvokeMethod("GetFeatureValue", inParams, null);
            var rawOut = outParams?["value"];
            if (rawOut is null)
            {
                return new FeatureValueResult(CapabilityStatus.NotSupported, null, "No value output returned.");
            }

            return new FeatureValueResult(CapabilityStatus.Supported, Convert.ToUInt32(rawOut), null);
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            return new FeatureValueResult(CapabilityStatus.RequiresAdmin, null, ex.Message);
        }
        catch (ManagementException ex) when (ex.ErrorCode is ManagementStatus.InvalidObject or ManagementStatus.NotSupported or ManagementStatus.InvalidMethod)
        {
            return new FeatureValueResult(CapabilityStatus.NotSupported, null, ex.Message);
        }
        catch (Exception ex)
        {
            return new FeatureValueResult(CapabilityStatus.Error, null, ex.Message);
        }
    }

    private static bool IsAccessDenied(ManagementException ex) =>
        ex.ErrorCode == ManagementStatus.AccessDenied ||
        ex.Message.Contains("Access denied", StringComparison.OrdinalIgnoreCase);
}

public sealed record FeatureValueResult(CapabilityStatus Status, uint? Value, string? Error);

public sealed record SupportedPowerModesResult(uint RawSupportedPowerModes, IReadOnlyList<PowerMode> SupportedPowerModes);

public sealed record FeatureValuesReading(
    FeatureValueResult SupportedPowerModesRaw,
    SupportedPowerModesResult? DecodedSupportedPowerModes,
    FeatureValueResult FanFullSpeed,
    FeatureValueResult CpuFanRpm,
    FeatureValueResult GpuFanRpm)
{
    public static FeatureValuesReading Denied(string message)
    {
        var denied = new FeatureValueResult(CapabilityStatus.RequiresAdmin, null, message);
        return new FeatureValuesReading(denied, null, denied, denied, denied);
    }

    public static FeatureValuesReading NotFound()
    {
        var missing = new FeatureValueResult(CapabilityStatus.NotSupported, null, "LENOVO_OTHER_METHOD instance not found.");
        return new FeatureValuesReading(missing, null, missing, missing, missing);
    }

    public static FeatureValuesReading Failed(string message)
    {
        var err = new FeatureValueResult(CapabilityStatus.Error, null, message);
        return new FeatureValuesReading(err, null, err, err, err);
    }
}
