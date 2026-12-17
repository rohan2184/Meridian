using System.Security.Principal;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Combines LibreHardwareMonitor, Lenovo WMI, EnergyDrv (read-only), and Windows counters into a live TelemetrySnapshot and CapabilityEntry list.
/// </summary>
public sealed class CapabilityProbeService
{
    private readonly LhmTelemetryProvider _lhm;
    private readonly LenovoWmiProvider _wmi;
    private readonly WindowsBatteryProvider _batteryWmi;
    private readonly EnergyDrvReadProvider _energyDrv;
    private readonly CpuClockProvider _cpuClock;
    private readonly WindowsPowerPlanProvider _powerPlan;
    private readonly LenovoFeatureValueProvider _featureValues;
    private readonly DisplayPnpHealthProvider _displayPnp;
    private readonly IWmiModeEventStatusProvider? _wmiEventStatusProvider;

    public CapabilityProbeService(
        LhmTelemetryProvider lhm,
        LenovoWmiProvider wmi,
        WindowsBatteryProvider batteryWmi,
        EnergyDrvReadProvider energyDrv,
        CpuClockProvider cpuClock,
        WindowsPowerPlanProvider powerPlan,
        LenovoFeatureValueProvider featureValues,
        DisplayPnpHealthProvider displayPnp,
        IWmiModeEventStatusProvider? wmiEventStatusProvider = null)
    {
        _lhm = lhm;
        _wmi = wmi;
        _batteryWmi = batteryWmi;
        _energyDrv = energyDrv;
        _cpuClock = cpuClock;
        _powerPlan = powerPlan;
        _featureValues = featureValues;
        _displayPnp = displayPnp;
        _wmiEventStatusProvider = wmiEventStatusProvider;
    }

    public static bool IsProcessElevated() =>
        new WindowsPrincipal(WindowsIdentity.GetCurrent())
            .IsInRole(WindowsBuiltInRole.Administrator);

    public (TelemetrySnapshot Snapshot, IReadOnlyList<CapabilityEntry> Capabilities) Probe()
    {
        var elevated = IsProcessElevated();
        var lhm = _lhm.Sample();
        var wmi = _wmi.ReadAll();
        var batteryWmi = _batteryWmi.Read();
        var energyDrv = _energyDrv.ReadCached();
        var cpuClock = _cpuClock.Sample();
        var powerPlan = _powerPlan.Read();
        var featureValues = _featureValues.ReadAll();
        var displayPnp = _displayPnp.ReadDiscreteGpuHealth();
        var wmiEventStatus = _wmiEventStatusProvider?.GetStatus() ?? new WmiEventStatus();

        var powerMode = wmi.SmartFanMode.Status == CapabilityStatus.Supported
            ? LenovoWmiProvider.MapSmartFanMode(wmi.SmartFanMode.Value)
            : PowerMode.Unknown;

        var healthPercent = BatteryTelemetry.ComputeHealthPercent(
            lhm.Battery.FullChargedCapacityMwh,
            lhm.Battery.DesignedCapacityMwh);

        bool? conservationEnabled = energyDrv.Decoded is not null
            ? energyDrv.Decoded.ChargeState == ChargeState.Conservation
            : null;

        int? cpuFanRpm = featureValues.CpuFanRpm.Status == CapabilityStatus.Supported && featureValues.CpuFanRpm.Value.HasValue
            ? checked((int)featureValues.CpuFanRpm.Value.Value)
            : null;
        int? gpuFanRpm = featureValues.GpuFanRpm.Status == CapabilityStatus.Supported && featureValues.GpuFanRpm.Value.HasValue
            ? checked((int)featureValues.GpuFanRpm.Value.Value)
            : null;
        bool? fanFullSpeedEnabled = featureValues.FanFullSpeed.Status == CapabilityStatus.Supported && featureValues.FanFullSpeed.Value.HasValue
            ? featureValues.FanFullSpeed.Value.Value != 0
            : null;

        var snapshot = new TelemetrySnapshot
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            IsServiceElevated = elevated,
            CurrentPowerMode = powerMode,
            RawSmartFanMode = wmi.SmartFanMode.Value,
            RawThermalMode = wmi.ThermalMode.Value,
            RawIgpuModeStatus = wmi.IgpuModeStatus.Value,
            RawPowerChargeMode = wmi.PowerChargeMode.Value,
            ActiveWindowsPowerPlan = powerPlan.PlanName,
            CpuFanRpm = cpuFanRpm,
            GpuFanRpm = gpuFanRpm,
            FanFullSpeedEnabled = fanFullSpeedEnabled,
            RawSupportedPowerModes = featureValues.DecodedSupportedPowerModes?.RawSupportedPowerModes,
            SupportedPowerModes = featureValues.DecodedSupportedPowerModes?.SupportedPowerModes ?? Array.Empty<PowerMode>(),
            WmiAccessDenied = wmi.AccessDenied,
            WmiEventStatus = wmiEventStatus,
            Cpu = lhm.Cpu with
            {
                WmiTempCelsius = wmi.CpuTemp.Value,
                EffectiveClockMhz = cpuClock.EffectiveClockMhz,
                BaseFrequencyMhz = cpuClock.BaseFrequencyMhz,
                ProcessorPerformancePercent = cpuClock.ProcessorPerformancePercent
            },
            Gpu = lhm.Gpu with
            {
                DiscreteName = !string.IsNullOrWhiteSpace(displayPnp.AdapterName) ? displayPnp.AdapterName : lhm.Gpu.DiscreteName,
                DiscretePnpStatus = displayPnp.Status,
                DiscreteConfigManagerErrorCode = displayPnp.ConfigManagerErrorCode,
                DiscreteWmiTempCelsius = wmi.GpuTemp.Value
            },
            Memory = lhm.Memory,
            Battery = lhm.Battery with
            {
                HealthPercent = healthPercent,
                CycleCount = batteryWmi.CycleCount,
                PowerOnline = batteryWmi.PowerOnline,
                Charging = batteryWmi.Charging,
                Discharging = batteryWmi.Discharging,
                WmiPowerChargeMode = wmi.PowerChargeMode.Value,
                EnergyDrvRawUint = energyDrv.Decoded?.RawUint,
                EnergyDrvByteReversedUint = energyDrv.Decoded?.ByteReversedUint,
                EnergyDrvChargeState = energyDrv.Decoded?.ChargeState ?? ChargeState.Unknown,
                ConservationModeEnabled = conservationEnabled,
                EnergyDrvError = energyDrv.Error
            },
            Storage = lhm.Storage
        };

        var capabilities = BuildCapabilities(
            elevated,
            lhm,
            wmi,
            batteryWmi,
            energyDrv,
            cpuClock,
            powerPlan,
            featureValues,
            displayPnp,
            healthPercent,
            powerMode,
            wmiEventStatus);

        return (snapshot, capabilities);
    }

    private static IReadOnlyList<CapabilityEntry> BuildCapabilities(
        bool elevated,
        LhmReading lhm,
        GameZoneReading wmi,
        WindowsBatteryReading batteryWmi,
        EnergyDrvReading energyDrv,
        CpuClockReading cpuClock,
        WindowsPowerPlanReading powerPlan,
        FeatureValuesReading featureValues,
        DisplayPnpReading displayPnp,
        double? healthPercent,
        PowerMode powerMode,
        WmiEventStatus wmiEventStatus)
    {
        var list = new List<CapabilityEntry>
        {
            new(
                Key: "service.elevation",
                Name: "Service Elevation",
                Category: "Runtime",
                Status: elevated ? CapabilityStatus.Supported : CapabilityStatus.RequiresAdmin,
                Source: "WindowsPrincipal",
                RawValue: elevated.ToString(),
                Notes: elevated ? "Running as Administrator." : "Non-elevated; WMI GameZone and NVMe SMART require Admin."),

            new(
                Key: "wmi.power_mode",
                Name: "Power / SmartFan Mode (Read)",
                Category: "Power",
                Status: wmi.SmartFanMode.Status,
                Source: "LENOVO_GAMEZONE_DATA.GetSmartFanMode",
                RawValue: wmi.SmartFanMode.Value?.ToString(),
                Notes: wmi.SmartFanMode.Status == CapabilityStatus.Supported
                    ? $"Active mode: {powerMode} (SmartFan version {wmi.IsSupportSmartFan.Value?.ToString() ?? "?"})."
                    : wmi.SmartFanMode.Error),

            BuildSupportedPowerModesEntry(elevated, featureValues),
            BuildWmiModeEventsEntry(elevated, wmiEventStatus),

            new(
                Key: "windows.power_plan",
                Name: "Windows Active Power Plan",
                Category: "Power",
                Status: powerPlan.Status,
                Source: "powrprof.dll (PowerGetActiveScheme)",
                RawValue: powerPlan.PlanName,
                Notes: powerPlan.Error ?? "Independent from Lenovo SmartFan mode."),

            new(
                Key: "telemetry.cpu_load",
                Name: "CPU Load",
                Category: "CPU",
                Status: lhm.Cpu.TotalLoadPercent.HasValue ? CapabilityStatus.Supported : CapabilityStatus.Error,
                Source: "LibreHardwareMonitorLib",
                RawValue: lhm.Cpu.TotalLoadPercent?.ToString("F1") + "%",
                Notes: lhm.Cpu.Name),

            new(
                Key: "telemetry.cpu_clock_counters",
                Name: "CPU clock (Windows counters)",
                Category: "CPU",
                Status: cpuClock.Status,
                Source: @"Windows PerfCounters (\Processor Information(_Total))",
                RawValue: cpuClock.EffectiveClockMhz.HasValue ? $"{cpuClock.EffectiveClockMhz:F0} MHz" : null,
                Notes: cpuClock.Error ?? $"Freq={cpuClock.BaseFrequencyMhz:F0} MHz * Perf={cpuClock.ProcessorPerformancePercent:F1}% (true core clock UNVERIFIED)."),

            new(
                Key: "telemetry.cpu_temp_wmi",
                Name: "CPU Temperature (WMI)",
                Category: "CPU",
                Status: wmi.CpuTemp.Status,
                Source: "LENOVO_GAMEZONE_DATA.GetCPUTemp",
                RawValue: wmi.CpuTemp.Value?.ToString(),
                Notes: wmi.CpuTemp.Error),

            new(
                Key: "telemetry.cpu_temp_lhm",
                Name: "CPU Package Temp & Power (LHM MSR)",
                Category: "CPU",
                Status: lhm.Cpu.PackageTempCelsius.HasValue ? CapabilityStatus.Supported : CapabilityStatus.NotSupported,
                Source: "LibreHardwareMonitorLib",
                RawValue: lhm.Cpu.PackageTempCelsius?.ToString("F1") ?? "null",
                Notes: lhm.Cpu.PackageTempCelsius.HasValue
                    ? null
                    : "LHM v0.9.6 PawnIO driver not installed (source-derived cause, UNVERIFIED by experiment); using WMI GetCPUTemp."),

            new(
                Key: "telemetry.gpu_igpu",
                Name: "Intel UHD iGPU Telemetry",
                Category: "GPU",
                Status: lhm.Gpu.IntegratedCoreClockMhz.HasValue ? CapabilityStatus.Supported : CapabilityStatus.NotSupported,
                Source: "LibreHardwareMonitorLib",
                RawValue: lhm.Gpu.IntegratedCoreClockMhz.HasValue ? $"{lhm.Gpu.IntegratedCoreClockMhz:F0} MHz" : null,
                Notes: lhm.Gpu.IntegratedName),

            new(
                Key: "telemetry.gpu_dgpu_wmi",
                Name: "GPU Temperature Sensor (EC/WMI)",
                Category: "GPU",
                Status: wmi.GpuTemp.Status,
                Source: "LENOVO_GAMEZONE_DATA.GetGPUTemp + Win32_VideoController",
                RawValue: wmi.GpuTemp.Value?.ToString(),
                Notes: BuildDiscreteGpuNote(lhm, wmi, displayPnp)),

            new(
                Key: "wmi.igpu_mode",
                Name: "GPU Hybrid / iGPU Mode (Read)",
                Category: "GPU",
                Status: wmi.IgpuModeStatus.Status,
                Source: "LENOVO_GAMEZONE_DATA.GetIGPUModeStatus",
                RawValue: wmi.IgpuModeStatus.Value?.ToString(),
                Notes: wmi.IgpuModeStatus.Status == CapabilityStatus.Supported
                    ? $"IsSupportIGPUMode={wmi.IsSupportIgpuMode.Value?.ToString() ?? "?"}."
                    : wmi.IgpuModeStatus.Error),

            new(
                Key: "telemetry.memory",
                Name: "RAM Telemetry",
                Category: "Memory",
                Status: lhm.Memory.PhysicalLoadPercent.HasValue ? CapabilityStatus.Supported : CapabilityStatus.Error,
                Source: "LibreHardwareMonitorLib",
                RawValue: lhm.Memory.PhysicalUsedGb.HasValue
                    ? $"{lhm.Memory.PhysicalUsedGb:F1} / {lhm.Memory.PhysicalUsedGb + lhm.Memory.PhysicalAvailableGb:F1} GB"
                    : null),

            new(
                Key: "telemetry.battery",
                Name: "Battery Telemetry",
                Category: "Battery",
                Status: lhm.BatteryPresent ? CapabilityStatus.Supported : CapabilityStatus.NotSupported,
                Source: "LibreHardwareMonitorLib + root\\WMI BatteryStatus/BatteryCycleCount",
                RawValue: lhm.Battery.ChargeLevelPercent.HasValue ? $"{lhm.Battery.ChargeLevelPercent:F1}%" : null,
                Notes: $"{lhm.Battery.Name} | Health={healthPercent?.ToString("F1") ?? "--"}% | Cycles={batteryWmi.CycleCount?.ToString() ?? "--"} | AC={batteryWmi.PowerOnline?.ToString() ?? "--"}"),

            new(
                Key: "energydrv.conservation",
                Name: "Battery Conservation Mode (EnergyDrv read)",
                Category: "Battery",
                Status: energyDrv.Status,
                Source: @"\\.\EnergyDrv IOCTL 0x831020F8 (in 0xFF)",
                RawValue: energyDrv.Decoded is not null
                    ? $"{energyDrv.Decoded.ChargeState} (raw=0x{energyDrv.Decoded.RawUint:X8}, rev=0x{energyDrv.Decoded.ByteReversedUint:X8})"
                    : null,
                Notes: energyDrv.Error ?? $"Bit29(Conservation)={energyDrv.Decoded!.Bit29} | Bit17={energyDrv.Decoded.Bit17} | Bit26={energyDrv.Decoded.Bit26} (unknown bits kept raw)."),

            new(
                Key: "wmi.power_charge_mode",
                Name: "Battery Power Charge Mode (WMI Read)",
                Category: "Battery",
                Status: wmi.PowerChargeMode.Status,
                Source: "LENOVO_GAMEZONE_DATA.GetPowerChargeMode",
                RawValue: wmi.PowerChargeMode.Value?.ToString(),
                Notes: wmi.PowerChargeMode.Error ?? "GetPowerChargeMode=1 meaning UNVERIFIED (single data point); conservation state read via EnergyDrv."),

            new(
                Key: "telemetry.storage",
                Name: "NVMe Storage Telemetry",
                Category: "Storage",
                Status: lhm.StoragePresent
                    ? CapabilityStatus.Supported
                    : (elevated ? CapabilityStatus.NotSupported : CapabilityStatus.RequiresAdmin),
                Source: "LibreHardwareMonitorLib",
                RawValue: lhm.StoragePresent && lhm.Storage.CompositeTempCelsius.HasValue
                    ? $"{lhm.Storage.CompositeTempCelsius:F0} C"
                    : null,
                Notes: lhm.StoragePresent ? lhm.Storage.Name : "Requires Administrator privileges."),

            new(
                Key: "telemetry.fan_rpm",
                Name: "Fan RPM (LibreHardwareMonitor)",
                Category: "Thermal",
                Status: lhm.HasFanRpmSensors ? CapabilityStatus.Supported : CapabilityStatus.NotSupported,
                Source: "LibreHardwareMonitorLib",
                Notes: lhm.HasFanRpmSensors
                    ? null
                    : "Motherboard Lenovo LNVNB161216 exposes no SuperIO/EC fan RPM sensors in LHM."),

            BuildFanRpmFeatureEntry(elevated, featureValues),

            new(
                Key: "wmi.fan_cooling",
                Name: "Fan Full Speed (legacy API)",
                Category: "Thermal",
                Status: wmi.AccessDenied
                    ? CapabilityStatus.RequiresAdmin
                    : (wmi.IsSupportFanCooling.Value > 0 ? CapabilityStatus.Supported : CapabilityStatus.NotSupported),
                Source: "LENOVO_GAMEZONE_DATA.IsSupportFanCooling",
                RawValue: wmi.IsSupportFanCooling.Value?.ToString(),
                Notes: wmi.AccessDenied ? wmi.IsSupportFanCooling.Error : "BIOS reports IsSupportFanCooling = 0 on LOQ 15IRX10."),

            BuildFanFullSpeedFeatureEntry(elevated, featureValues)
        };

        return list;
    }

    private static CapabilityEntry BuildWmiModeEventsEntry(bool elevated, WmiEventStatus status)
    {
        const string key = "wmi.mode_events";
        const string name = "WMI Mode-Change Events";
        const string category = "Power";
        const string source = @"root\WMI LENOVO_GAMEZONE_{SMART_FAN_MODE,THERMAL_MODE,POWER_CHARGE_MODE}_EVENT";

        if (!elevated)
        {
            return new CapabilityEntry(
                key,
                name,
                category,
                CapabilityStatus.RequiresAdmin,
                source,
                null,
                "Requires Administrator privileges to subscribe to root\\WMI mode events.");
        }

        if (status.SubscribedClasses.Count > 0)
        {
            var totalEvents = status.Classes.Values.Sum(c => c.EventCount);
            var perClass = string.Join(", ", status.Classes.Select(kvp => $"{kvp.Key}={kvp.Value.EventCount}"));
            var notes = string.IsNullOrWhiteSpace(status.Error)
                ? $"Subscribed: {perClass}."
                : $"Subscribed: {perClass} | Errors: {status.Error}";
            return new CapabilityEntry(
                key,
                name,
                category,
                CapabilityStatus.Supported,
                source,
                RawValue: $"{status.SubscribedClasses.Count}/3 subscribed ({totalEvents} events)",
                Notes: notes);
        }

        return new CapabilityEntry(
            key,
            name,
            category,
            CapabilityStatus.Error,
            source,
            null,
            status.Error ?? "No WMI mode event classes subscribed.");
    }

    private static CapabilityEntry BuildSupportedPowerModesEntry(bool elevated, FeatureValuesReading featureValues)
    {
        const string key = "wmi.supported_power_modes";
        const string name = "Supported Power Modes";
        const string category = "Power";
        const string source = "LENOVO_OTHER_METHOD.GetFeatureValue (0x00070000)";

        var res = featureValues.SupportedPowerModesRaw;
        if (!elevated || res.Status == CapabilityStatus.RequiresAdmin)
        {
            return new CapabilityEntry(key, name, category, CapabilityStatus.RequiresAdmin, source, null, res.Error ?? "Requires Administrator privileges.");
        }

        if (res.Status == CapabilityStatus.Supported && featureValues.DecodedSupportedPowerModes is { } decoded)
        {
            var rawHex = $"0x{decoded.RawSupportedPowerModes:X8}";
            var modeList = string.Join(", ", decoded.SupportedPowerModes);
            return new CapabilityEntry(
                key,
                name,
                category,
                CapabilityStatus.Supported,
                source,
                RawValue: $"{rawHex} ({modeList})",
                Notes: $"Decoded: {modeList}; raw={rawHex} preserved (unknown bits retained).");
        }

        return new CapabilityEntry(key, name, category, res.Status, source, null, res.Error);
    }

    private static CapabilityEntry BuildFanRpmFeatureEntry(bool elevated, FeatureValuesReading featureValues)
    {
        const string key = "wmi.fan_rpm_feature";
        const string name = "Fan RPM (Lenovo feature value)";
        const string category = "Thermal";
        const string source = "LENOVO_OTHER_METHOD.GetFeatureValue (0x04030001 / 0x04030002)";

        if (!elevated ||
            featureValues.CpuFanRpm.Status == CapabilityStatus.RequiresAdmin ||
            featureValues.GpuFanRpm.Status == CapabilityStatus.RequiresAdmin)
        {
            return new CapabilityEntry(
                key,
                name,
                category,
                CapabilityStatus.RequiresAdmin,
                source,
                null,
                featureValues.CpuFanRpm.Error ?? "Requires Administrator privileges.");
        }

        if (featureValues.CpuFanRpm.Status == CapabilityStatus.Supported &&
            featureValues.GpuFanRpm.Status == CapabilityStatus.Supported)
        {
            return new CapabilityEntry(
                key,
                name,
                category,
                CapabilityStatus.Supported,
                source,
                RawValue: $"CPU {featureValues.CpuFanRpm.Value} RPM / GPU {featureValues.GpuFanRpm.Value} RPM",
                Notes: "Unscaled RPM from LENOVO_OTHER_METHOD.GetFeatureValue.");
        }

        var failed = featureValues.CpuFanRpm.Status != CapabilityStatus.Supported
            ? featureValues.CpuFanRpm
            : featureValues.GpuFanRpm;
        return new CapabilityEntry(key, name, category, failed.Status, source, null, failed.Error);
    }

    private static CapabilityEntry BuildFanFullSpeedFeatureEntry(bool elevated, FeatureValuesReading featureValues)
    {
        const string key = "wmi.fan_full_speed_cap";
        const string name = "Fan Full Speed (feature value)";
        const string category = "Thermal";
        const string source = "LENOVO_OTHER_METHOD.GetFeatureValue (0x04020000)";

        var res = featureValues.FanFullSpeed;
        if (!elevated || res.Status == CapabilityStatus.RequiresAdmin)
        {
            return new CapabilityEntry(key, name, category, CapabilityStatus.RequiresAdmin, source, null, res.Error ?? "Requires Administrator privileges.");
        }

        if (res.Status == CapabilityStatus.Supported && res.Value.HasValue)
        {
            var rawVal = res.Value.Value;
            var formatted = rawVal == 0 ? "Off (0)" : (rawVal == 1 ? "On (1)" : $"On ({rawVal})");
            return new CapabilityEntry(
                key,
                name,
                category,
                CapabilityStatus.Supported,
                source,
                RawValue: formatted,
                Notes: "Read via GetFeatureValue(0x04020000); write remains untested.");
        }

        return new CapabilityEntry(key, name, category, res.Status, source, null, res.Error);
    }

    private static string BuildDiscreteGpuNote(LhmReading lhm, GameZoneReading wmi, DisplayPnpReading displayPnp)
    {
        if (displayPnp.ConfigManagerErrorCode is > 0)
        {
            var shortName = GpuTelemetry.FormatDiscreteShortName(displayPnp.AdapterName ?? lhm.Gpu.DiscreteName);
            var pnpStatus = displayPnp.Status ?? "Error";
            var pnpPart = $"{shortName} PnP Status={pnpStatus} (Code {displayPnp.ConfigManagerErrorCode.Value})";
            return wmi.GpuTemp.Status == CapabilityStatus.Supported
                ? $"{pnpPart}; EC sensor via GetGPUTemp (dGPU die identity UNVERIFIED)."
                : $"{pnpPart}; {wmi.GpuTemp.Error ?? "RequiresAdmin for GetGPUTemp."}";
        }

        if (lhm.Gpu.DiscretePresentInLhm)
        {
            return "Also exposed in LibreHardwareMonitor.";
        }

        return wmi.GpuTemp.Error ?? "EC-reported via GetGPUTemp (dGPU die identity UNVERIFIED).";
    }
}
