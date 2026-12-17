namespace OpenLaptopControl.Core.Models;

public enum ChargeState
{
    Unknown = 0,
    Normal = 1,
    Conservation = 2,
    RapidCharge = 3
}

/// <summary>
/// Aggregated read-only hardware telemetry snapshot returned by the service.
/// </summary>
public sealed record TelemetrySnapshot
{
    public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;
    public bool IsServiceElevated { get; init; }
    public PowerMode CurrentPowerMode { get; init; } = PowerMode.Unknown;
    public int? RawSmartFanMode { get; init; }
    public int? RawThermalMode { get; init; }
    public int? RawIgpuModeStatus { get; init; }
    public int? RawPowerChargeMode { get; init; }
    public string? ActiveWindowsPowerPlan { get; init; }
    public int? CpuFanRpm { get; init; }
    public int? GpuFanRpm { get; init; }
    public bool? FanFullSpeedEnabled { get; init; }
    public uint? RawSupportedPowerModes { get; init; }
    public IReadOnlyList<PowerMode> SupportedPowerModes { get; init; } = Array.Empty<PowerMode>();
    public bool WmiAccessDenied { get; init; }
    public WmiEventStatus WmiEventStatus { get; init; } = new();
    public CpuTelemetry Cpu { get; init; } = new();
    public GpuTelemetry Gpu { get; init; } = new();
    public MemoryTelemetry Memory { get; init; } = new();
    public BatteryTelemetry Battery { get; init; } = new();
    public StorageTelemetry Storage { get; init; } = new();
}

public sealed record WmiEventStatus
{
    public IReadOnlyList<string> SubscribedClasses { get; init; } = Array.Empty<string>();
    public IReadOnlyDictionary<string, WmiEventClassStatus> Classes { get; init; } =
        new Dictionary<string, WmiEventClassStatus>(StringComparer.Ordinal);
    public DateTimeOffset? LastEventUtc { get; init; }
    public uint? LastRawValue { get; init; }
    public string? Error { get; init; }
}

public sealed record WmiEventClassStatus
{
    public bool Subscribed { get; init; }
    public long EventCount { get; init; }
    public DateTimeOffset? LastEventUtc { get; init; }
    public uint? LastRawValue { get; init; }
    public string? LastDecodedMode { get; init; }
    public string? Error { get; init; }
}

public sealed record CpuTelemetry
{
    public string Name { get; init; } = "Unknown CPU";
    public double? TotalLoadPercent { get; init; }
    public double? MaxCoreLoadPercent { get; init; }
    public double? PackageTempCelsius { get; init; }
    public double? WmiTempCelsius { get; init; }
    public double? PackagePowerWatts { get; init; }
    public double? EffectiveClockMhz { get; init; }
    public double? BaseFrequencyMhz { get; init; }
    public double? ProcessorPerformancePercent { get; init; }
}

public sealed record GpuTelemetry
{
    public string IntegratedName { get; init; } = "Unavailable";
    public double? IntegratedCoreClockMhz { get; init; }
    public double? IntegratedCoreVoltageVolts { get; init; }
    public double? IntegratedLoadPercent { get; init; }
    public double? IntegratedSharedMemUsedMb { get; init; }
    public double? IntegratedSharedMemTotalMb { get; init; }

    public string DiscreteName { get; init; } = "NVIDIA GeForce RTX 5050 Laptop GPU";
    public bool DiscretePresentInLhm { get; init; }
    public string? DiscretePnpStatus { get; init; }
    public uint? DiscreteConfigManagerErrorCode { get; init; }
    public double? DiscreteTempCelsius { get; init; }
    public double? DiscreteWmiTempCelsius { get; init; }
    public double? DiscreteLoadPercent { get; init; }
    public double? DiscretePowerWatts { get; init; }

    public static string FormatDiscreteShortName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Discrete GPU";
        }

        if (name.Contains("RTX 5050", StringComparison.OrdinalIgnoreCase))
        {
            return "RTX 5050";
        }

        return name;
    }
}

public sealed record MemoryTelemetry
{
    public double? PhysicalUsedGb { get; init; }
    public double? PhysicalAvailableGb { get; init; }
    public double? PhysicalLoadPercent { get; init; }
    public double? VirtualUsedGb { get; init; }
    public double? VirtualAvailableGb { get; init; }
    public double? VirtualLoadPercent { get; init; }
}

public sealed record BatteryTelemetry
{
    public string Name { get; init; } = "Unknown Battery";
    public double? ChargeLevelPercent { get; init; }
    public double? RemainingCapacityMwh { get; init; }
    public double? FullChargedCapacityMwh { get; init; }
    public double? DesignedCapacityMwh { get; init; }
    public double? HealthPercent { get; init; }
    public double? VoltageVolts { get; init; }
    public double? RateWatts { get; init; }
    public int? CycleCount { get; init; }
    public bool? PowerOnline { get; init; }
    public bool? Charging { get; init; }
    public bool? Discharging { get; init; }
    public int? WmiPowerChargeMode { get; init; }
    public uint? EnergyDrvRawUint { get; init; }
    public uint? EnergyDrvByteReversedUint { get; init; }
    public ChargeState EnergyDrvChargeState { get; init; } = ChargeState.Unknown;
    public bool? ConservationModeEnabled { get; init; }
    public string? EnergyDrvError { get; init; }

    /// <summary>
    /// Computes battery health percentage clamped to [0, 100] when full charge exceeds design capacity.
    /// </summary>
    public static double? ComputeHealthPercent(double? fullChargedMwh, double? designedMwh)
    {
        if (!fullChargedMwh.HasValue || !designedMwh.HasValue || fullChargedMwh.Value < 0 || designedMwh.Value <= 0)
        {
            return null;
        }

        var pct = (fullChargedMwh.Value / designedMwh.Value) * 100.0;
        return Math.Round(Math.Clamp(pct, 0.0, 100.0), 2);
    }
}

public sealed record StorageTelemetry
{
    public string Name { get; init; } = "Unavailable";
    public double? CompositeTempCelsius { get; init; }
    public double? LifePercent { get; init; }
    public double? FreeSpaceGb { get; init; }
    public double? TotalSpaceGb { get; init; }
    public double? UsedPercent { get; init; }
}
