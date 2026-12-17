using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using OpenLaptopControl.Core.Ipc;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Desktop;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private static readonly IBrush ActiveModeBrush = Brush.Parse("#0284C7");
    private static readonly IBrush InactiveModeBrush = Brush.Parse("#334155");

    private readonly IIpcClient _client;
    private readonly TimeProvider _clock;
    private long _generation;
    private DateTimeOffset? _lastSample;
    private bool Changing => _isModeSwitchInProgress || _isConservationSwitchInProgress;
    private bool CanWrite => _isConnected && _writesAllowed && !Changing && IsFresh(_lastSample);

    public MainViewModel(IIpcClient? client = null, TimeProvider? clock = null)
    {
        _client = client ?? new IpcClient();
        _clock = clock ?? TimeProvider.System;
    }

    private bool IsFresh(DateTimeOffset? time) =>
        time.HasValue && (_clock.GetUtcNow() - time.Value).TotalSeconds is >= -1 and <= 6;

    public void CheckFreshness()
    {
        if (_isConnected && !IsFresh(_lastSample))
        {
            ++_generation;
            SetDisconnected("Sample expired. Reconnecting...");
        }
    }

    private string _eventHealth = "Waiting for broker";
    public string EventHealth
    {
        get => _eventHealth;
        private set => SetField(ref _eventHealth, value);
    }

    private static string DescribeEvents(WmiEventStatus status)
    {
        string Channel(string key, string label)
        {
            if (!status.Classes.TryGetValue($"LENOVO_GAMEZONE_{key}_EVENT", out var item))
                return $"{label}: unavailable";
            if (!string.IsNullOrEmpty(item.Error)) return $"{label}: error";
            if (!item.Subscribed) return $"{label}: offline";
            if (item.EventCount == 0) return $"{label}: listening, no events";
            return $"{label}: {item.EventCount} received" +
                (item.LastEventUtc is { } last ? $" at {last.ToLocalTime():HH:mm:ss}" : "");
        }
        return string.Join("   /   ", Channel("SMART_FAN_MODE", "Smart Fan"),
            Channel("THERMAL_MODE", "Thermal"), Channel("POWER_CHARGE_MODE", "Charge"));
    }
    private bool _isPolling;
    private bool _isConnected;
    private bool _writesAllowed;
    private bool _isModeSwitchInProgress;
    private bool _isConservationSwitchInProgress;
    private bool? _powerOnline;
    private bool? _conservationModeEnabled;
    private PowerMode _currentPowerMode = PowerMode.Unknown;

    private string _connectionText = "Disconnected";
    private IBrush _connectionBrush = Brush.Parse("#B91C1C");
    private string _elevationText = "Unknown";
    private IBrush _elevationBrush = Brush.Parse("#475569");
    private string _lastUpdatedText = "Never";

    private string _powerModeTitle = "Unknown";
    private string _powerModeDetail = "Waiting for service...";
    private string _windowsPowerPlanText = "Windows Power Plan: Waiting for service...";
    private string _fanRpmText = "Fans: Waiting for service...";
    private string _powerModeFeedback = string.Empty;

    private string _cpuPrimary = "-- %";
    private string _cpuDetail = "Waiting for telemetry...";

    private string _gpuPrimary = "Waiting";
    private string _gpuDetail = "Waiting for telemetry...";

    private string _memoryPrimary = "-- %";
    private string _memoryDetail = "Waiting for telemetry...";

    private string _batteryPrimary = "-- %";
    private string _batteryDetail = "Waiting for telemetry...";
    private string _conservationFeedback = string.Empty;

    private string _storageSummary = "Storage: waiting for service...";

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<CapabilityRow> Capabilities { get; } = [];

    public string ConnectionText
    {
        get => _connectionText;
        private set => SetField(ref _connectionText, value);
    }

    public IBrush ConnectionBrush
    {
        get => _connectionBrush;
        private set => SetField(ref _connectionBrush, value);
    }

    public string ElevationText
    {
        get => _elevationText;
        private set => SetField(ref _elevationText, value);
    }

    public IBrush ElevationBrush
    {
        get => _elevationBrush;
        private set => SetField(ref _elevationBrush, value);
    }

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetField(ref _lastUpdatedText, value);
    }

    public string PowerModeTitle
    {
        get => _powerModeTitle;
        private set => SetField(ref _powerModeTitle, value);
    }

    public string PowerModeDetail
    {
        get => _powerModeDetail;
        private set => SetField(ref _powerModeDetail, value);
    }

    public string WindowsPowerPlanText
    {
        get => _windowsPowerPlanText;
        private set => SetField(ref _windowsPowerPlanText, value);
    }

    public string FanRpmText
    {
        get => _fanRpmText;
        private set => SetField(ref _fanRpmText, value);
    }

    public string PowerModeFeedback
    {
        get => _powerModeFeedback;
        private set
        {
            if (SetField(ref _powerModeFeedback, value))
            {
                OnPropertyChanged(nameof(HasPowerModeFeedback));
            }
        }
    }

    public bool HasPowerModeFeedback => !string.IsNullOrWhiteSpace(_powerModeFeedback);

    private bool CanChangeMode => CanWrite &&
        _currentPowerMode is PowerMode.Quiet or PowerMode.Balance or PowerMode.Performance;

    public bool IsQuietEnabled => CanChangeMode;

    public bool IsBalanceEnabled => CanChangeMode;

    public bool IsPerformanceEnabled => CanChangeMode && _powerOnline == true;

    public bool IsPerformanceHintVisible => _powerOnline != true;

    public IBrush QuietButtonBrush => _currentPowerMode == PowerMode.Quiet ? ActiveModeBrush : InactiveModeBrush;

    public IBrush BalanceButtonBrush => _currentPowerMode == PowerMode.Balance ? ActiveModeBrush : InactiveModeBrush;

    public IBrush PerformanceButtonBrush => _currentPowerMode == PowerMode.Performance ? ActiveModeBrush : InactiveModeBrush;

    public string CpuPrimary
    {
        get => _cpuPrimary;
        private set => SetField(ref _cpuPrimary, value);
    }

    public string CpuDetail
    {
        get => _cpuDetail;
        private set => SetField(ref _cpuDetail, value);
    }

    public string GpuPrimary
    {
        get => _gpuPrimary;
        private set => SetField(ref _gpuPrimary, value);
    }

    public string GpuDetail
    {
        get => _gpuDetail;
        private set => SetField(ref _gpuDetail, value);
    }

    public string MemoryPrimary
    {
        get => _memoryPrimary;
        private set => SetField(ref _memoryPrimary, value);
    }

    public string MemoryDetail
    {
        get => _memoryDetail;
        private set => SetField(ref _memoryDetail, value);
    }

    public string BatteryPrimary
    {
        get => _batteryPrimary;
        private set => SetField(ref _batteryPrimary, value);
    }

    public string BatteryDetail
    {
        get => _batteryDetail;
        private set => SetField(ref _batteryDetail, value);
    }

    public string ConservationFeedback
    {
        get => _conservationFeedback;
        private set
        {
            if (SetField(ref _conservationFeedback, value))
            {
                OnPropertyChanged(nameof(HasConservationFeedback));
            }
        }
    }

    public bool HasConservationFeedback => !string.IsNullOrWhiteSpace(_conservationFeedback);

    public bool IsConservationButtonsEnabled => CanWrite && _conservationModeEnabled.HasValue;

    public IBrush ConservationOnButtonBrush => _conservationModeEnabled == true ? ActiveModeBrush : InactiveModeBrush;

    public IBrush ConservationOffButtonBrush => _conservationModeEnabled == false ? ActiveModeBrush : InactiveModeBrush;

    public string StorageSummary
    {
        get => _storageSummary;
        private set => SetField(ref _storageSummary, value);
    }

    public async Task PollAsync()
    {
        CheckFreshness();
        if (_isPolling || Changing)
        {
            return;
        }

        _isPolling = true;
        try
        {
            await RefreshTelemetryAsync();
        }
        catch (Exception ex)
        {
            SetDisconnected($"Service unreachable ({ex.Message})");
        }
        finally
        {
            _isPolling = false;
        }
    }

    public async Task SetPowerModeAsync(int targetMode)
    {
        if (!(targetMode switch { 1 => IsQuietEnabled, 2 => IsBalanceEnabled, 3 => IsPerformanceEnabled, _ => false }))
        {
            return;
        }

        ++_generation;
        _isModeSwitchInProgress = true;
        RaiseConservationControlProperties();
        PowerModeFeedback = $"Switching to {FormatModeName(targetMode)}...";
        RaiseModeControlProperties();

        try
        {
            var response = await Task.Run(() => _client.SetSmartFanModeAsync(targetMode));
            if (response is null)
            {
                PowerModeFeedback = "Empty response from service.";
            }
            else if (response.SetSmartFanModeResult is { } res)
            {
                PowerModeFeedback = res.ResultCode switch
                {
                    SetSmartFanModeResultCode.Ok => $"Switched {FormatModeName(res.PreviousMode)} -> {FormatModeName(res.ObservedSmartFanMode ?? res.RequestedMode)}",
                    SetSmartFanModeResultCode.ExternalChangeDetected => "External change detected",
                    SetSmartFanModeResultCode.RejectedCooldown => res.Error ?? "Mode switching is cooling down. Wait at least 2 seconds between writes.",
                    _ => res.Error ?? res.ResultCode
                };
            }
            else
            {
                PowerModeFeedback = response.Error ?? "Mode switch failed.";
            }
        }
        catch (Exception ex)
        {
            PowerModeFeedback = ex.Message;
        }
        finally
        {
            await RefreshTelemetryAsync();
            _isModeSwitchInProgress = false;
            RaiseModeControlProperties();
            RaiseConservationControlProperties();
        }
    }

    public async Task SetConservationModeAsync(bool enableConservation)
    {
        if (!IsConservationButtonsEnabled)
        {
            return;
        }

        ++_generation;
        _isConservationSwitchInProgress = true;
        RaiseModeControlProperties();
        ConservationFeedback = enableConservation
            ? "Turning Battery Conservation On..."
            : "Turning Battery Conservation Off...";
        RaiseConservationControlProperties();

        try
        {
            var response = await Task.Run(() => _client.SetConservationModeAsync(enableConservation));
            if (response is null)
            {
                ConservationFeedback = "Empty response from service.";
            }
            else if (response.SetConservationModeResult is { } res)
            {
                ConservationFeedback = FormatConservationResult(res);
            }
            else
            {
                ConservationFeedback = response.Error ?? "Conservation update failed.";
            }
        }
        catch (Exception ex)
        {
            ConservationFeedback = ex.Message;
        }
        finally
        {
            await RefreshTelemetryAsync();
            _isConservationSwitchInProgress = false;
            RaiseModeControlProperties();
            RaiseConservationControlProperties();
        }
    }

    private async Task RefreshTelemetryAsync()
    {
        var generation = _generation;
        IpcResponse? response;
        try
        {
            response = await _client.QueryAllAsync();
        }
        catch (Exception ex)
        {
            if (generation == _generation) SetDisconnected($"Broker unavailable ({ex.Message})");
            return;
        }
        if (generation != _generation) return;
        if (response is null || !response.Success || response.Telemetry is null)
        {
            SetDisconnected(response?.Error ?? "Empty response from service.");
            return;
        }

        if (!IsFresh(response.Telemetry.TimestampUtc))
        {
            SetDisconnected("Expired sample. Waiting for a fresh reading.");
            return;
        }
        try
        {
            _lastSample = response.Telemetry.TimestampUtc;
            EventHealth = DescribeEvents(response.Telemetry.WmiEventStatus);
            ApplyResponse(response.Telemetry, response.Capabilities, response.WritesAllowed, response.ReadOnlyReason);
        }
        catch (Exception)
        {
            SetDisconnected("Invalid snapshot. Waiting for a complete reading.");
        }
    }

    private void SetDisconnected(string reason)
    {
        _isConnected = false;
        _writesAllowed = false;
        _powerOnline = null;
        _conservationModeEnabled = null;
        _currentPowerMode = PowerMode.Unknown;
        _lastSample = null;
        Capabilities.Clear();
        EventHealth = "Waiting for broker";
        LastUpdatedText = "No current sample";
        PowerModeTitle = "Unavailable";
        CpuPrimary = GpuPrimary = MemoryPrimary = BatteryPrimary = "Unavailable";
        CpuDetail = GpuDetail = MemoryDetail = BatteryDetail = "Waiting for fresh readings";
        WindowsPowerPlanText = StorageSummary = "Unavailable";
        PowerModeFeedback = ConservationFeedback = string.Empty;
        ConnectionText = "Disconnected";
        ConnectionBrush = Brush.Parse("#B91C1C");
        ElevationText = "Elevation: Unknown";
        ElevationBrush = Brush.Parse("#475569");
        PowerModeDetail = reason;
        FanRpmText = "Fans: Service disconnected";
        RaiseModeControlProperties();
        RaiseConservationControlProperties();
    }

    private void ApplyResponse(TelemetrySnapshot t, IReadOnlyList<CapabilityEntry>? caps, bool writesAllowed, string? reason)
    {
        _isConnected = true;
        _writesAllowed = t.IsServiceElevated && writesAllowed;
        _powerOnline = t.Battery.PowerOnline;
        if (!Changing && _conservationModeEnabled != t.Battery.ConservationModeEnabled)
            ConservationFeedback = string.Empty;
        _conservationModeEnabled = t.Battery.ConservationModeEnabled;
        if (!Changing && _currentPowerMode != t.CurrentPowerMode) PowerModeFeedback = string.Empty;
        _currentPowerMode = t.CurrentPowerMode;

        ConnectionText = "Connected";
        ConnectionBrush = Brush.Parse("#15803D");

        ElevationText = _writesAllowed ? "Elevated (Admin)" : $"Read-only: {reason ?? "unverified broker"}";
        ElevationBrush = _writesAllowed ? Brush.Parse("#1D4ED8") : Brush.Parse("#B45309");

        LastUpdatedText = $"Updated {t.TimestampUtc.ToLocalTime():HH:mm:ss}";

        PowerModeTitle = t.CurrentPowerMode == PowerMode.Extreme
            ? "Extreme (availability of switching not verified)"
            : t.CurrentPowerMode.ToString();
        PowerModeDetail = t.WmiAccessDenied
            ? "WMI Access Denied (start Service as Admin for SmartFan/WMI temps)"
            : $"SmartFanMode={FmtInt(t.RawSmartFanMode)} | ThermalMode={FmtInt(t.RawThermalMode)} | iGPUMode={FmtInt(t.RawIgpuModeStatus)} | ChargeMode={FmtInt(t.RawPowerChargeMode)}";
        WindowsPowerPlanText = $"Windows Active Power Plan: {t.ActiveWindowsPowerPlan ?? "Unavailable"} (independent from Lenovo mode)";

        if (t.CpuFanRpm.HasValue || t.GpuFanRpm.HasValue)
        {
            var cpuRpm = t.CpuFanRpm.HasValue ? $"{t.CpuFanRpm.Value} RPM" : "N/A";
            var gpuRpm = t.GpuFanRpm.HasValue ? $"{t.GpuFanRpm.Value} RPM" : "N/A";
            FanRpmText = $"CPU: {cpuRpm} | GPU: {gpuRpm}";
        }
        else
        {
            FanRpmText = t.IsServiceElevated ? "Fans: N/A" : "Fans: Requires Admin";
        }

        RaiseModeControlProperties();

        var cpuTemp = t.Cpu.WmiTempCelsius ?? t.Cpu.PackageTempCelsius;
        var tempSource = t.Cpu.WmiTempCelsius.HasValue ? "WMI" : (t.Cpu.PackageTempCelsius.HasValue ? "LHM" : "Unavailable");
        CpuPrimary = $"{Fmt(t.Cpu.TotalLoadPercent, "%")} load  |  {Fmt(cpuTemp, " °C")}";
        var cpuClockStr = t.Cpu.EffectiveClockMhz.HasValue
            ? $"{t.Cpu.EffectiveClockMhz:F0} MHz"
            : "Unavailable";
        CpuDetail = $"{t.Cpu.Name}\nCPU clock (Windows counters): {cpuClockStr} | Max Core: {Fmt(t.Cpu.MaxCoreLoadPercent, "%")} | Temp Source: {tempSource} | LHM Power: {Fmt(t.Cpu.PackagePowerWatts, " W")}";

        var dgpuTempStr = t.Gpu.DiscreteWmiTempCelsius.HasValue
            ? $"{t.Gpu.DiscreteWmiTempCelsius:F0} °C (WMI)"
            : (t.Gpu.DiscreteTempCelsius.HasValue ? $"{t.Gpu.DiscreteTempCelsius:F0} °C (LHM)" : "Unavailable");
        GpuPrimary = $"iGPU {Fmt(t.Gpu.IntegratedLoadPercent, "%")}  |  GPU sensor (EC/WMI) {dgpuTempStr}";

        var discreteStatusLine = t.Gpu.DiscreteConfigManagerErrorCode is > 0
            ? $"{GpuTelemetry.FormatDiscreteShortName(t.Gpu.DiscreteName)}: Driver Error (Code {t.Gpu.DiscreteConfigManagerErrorCode.Value})"
            : $"{t.Gpu.DiscreteName}: {(t.Gpu.DiscretePresentInLhm ? "Visible in LHM" : "Not visible to LHM")}";

        GpuDetail = $"{t.Gpu.IntegratedName}: {Fmt(t.Gpu.IntegratedCoreClockMhz, " MHz")}, {Fmt(t.Gpu.IntegratedCoreVoltageVolts, " V")}\n" +
                    discreteStatusLine;

        var physTotal = (t.Memory.PhysicalUsedGb.HasValue && t.Memory.PhysicalAvailableGb.HasValue)
            ? t.Memory.PhysicalUsedGb + t.Memory.PhysicalAvailableGb
            : null;
        MemoryPrimary = $"{Fmt(t.Memory.PhysicalLoadPercent, "%")} used";
        MemoryDetail = $"Physical: {Fmt(t.Memory.PhysicalUsedGb, " GB")} / {Fmt(physTotal, " GB")}\n" +
                       $"Virtual: {Fmt(t.Memory.VirtualUsedGb, " GB")} ({Fmt(t.Memory.VirtualLoadPercent, "%")})";

        var conservationText = t.Battery.ConservationModeEnabled.HasValue
            ? (t.Battery.ConservationModeEnabled.Value ? "On" : "Off")
            : "Unavailable";
        BatteryPrimary = $"{Fmt(t.Battery.ChargeLevelPercent, "%")}";
        BatteryDetail = $"{t.Battery.Name} | {Fmt(t.Battery.RemainingCapacityMwh, " mWh")} / {Fmt(t.Battery.FullChargedCapacityMwh, " mWh")} (Health {Fmt(t.Battery.HealthPercent, "%")})\n" +
                        $"Conservation: {conservationText} | Cycles: {FmtInt(t.Battery.CycleCount)} | AC: {(t.Battery.PowerOnline.HasValue ? (t.Battery.PowerOnline.Value ? "On" : "Off") : "--")} | Voltage: {Fmt(t.Battery.VoltageVolts, " V")} | Rate: {Fmt(t.Battery.RateWatts, " W")}";
        RaiseConservationControlProperties();

        StorageSummary = t.Storage.CompositeTempCelsius.HasValue
            ? $"Storage ({t.Storage.Name}): {Fmt(t.Storage.CompositeTempCelsius, " °C")} | Health {Fmt(t.Storage.LifePercent, "%")} | Free {Fmt(t.Storage.FreeSpaceGb, " GB")} / {Fmt(t.Storage.TotalSpaceGb, " GB")}"
            : "Storage: Requires elevated Service for NVMe SMART telemetry";

        Capabilities.Clear();
        if (caps is not null)
        {
            foreach (var cap in caps)
            {
                Capabilities.Add(new CapabilityRow(cap));
            }
        }
    }

    private static string Fmt(double? value, string suffix) =>
        value.HasValue ? $"{value.Value:F1}{suffix}" : $"--{suffix}";

    private static string FmtInt(int? value) =>
        value.HasValue ? value.Value.ToString() : "--";

    private static string FormatModeName(int? mode) => mode switch
    {
        1 => "Quiet",
        2 => "Balance",
        3 => "Performance",
        224 => "Extreme",
        255 => "Custom",
        null => "Unknown",
        _ => $"Mode {mode.Value}"
    };

    private static string FormatConservationResult(SetConservationModeResult res) => res.ResultCode switch
    {
        SetConservationModeResultCode.Ok => res.ObservedEnabled == true
            ? "Conservation turned On."
            : "Conservation turned Off.",
        SetConservationModeResultCode.NoChange => res.ObservedEnabled == true
            ? "Already On (no change)."
            : "Already Off (no change).",
        SetConservationModeResultCode.ExternalChangeDetected =>
            "External change detected: read-back did not match requested state.",
        SetConservationModeResultCode.RequiresAdmin =>
            "Requires elevated Service (Administrator) to change Conservation Mode.",
        SetConservationModeResultCode.RejectedInvalidArgument =>
            "Invalid request: missing Conservation On/Off choice.",
        SetConservationModeResultCode.RejectedCooldown =>
            res.Error ?? "Cooling down: wait at least 2 seconds between Conservation writes.",
        SetConservationModeResultCode.RejectedUnexpectedState =>
            res.Error ?? "Refused write: unexpected EnergyDrv state (Rapid Charge active or zero raw value).",
        SetConservationModeResultCode.DriverError =>
            $"Driver error: {res.Error ?? "unknown EnergyDrv failure."}",
        _ => res.Error ?? res.ResultCode
    };

    private void RaiseModeControlProperties()
    {
        OnPropertyChanged(nameof(IsQuietEnabled));
        OnPropertyChanged(nameof(IsBalanceEnabled));
        OnPropertyChanged(nameof(IsPerformanceEnabled));
        OnPropertyChanged(nameof(IsPerformanceHintVisible));
        OnPropertyChanged(nameof(QuietButtonBrush));
        OnPropertyChanged(nameof(BalanceButtonBrush));
        OnPropertyChanged(nameof(PerformanceButtonBrush));
    }

    private void RaiseConservationControlProperties()
    {
        OnPropertyChanged(nameof(IsConservationButtonsEnabled));
        OnPropertyChanged(nameof(ConservationOnButtonBrush));
        OnPropertyChanged(nameof(ConservationOffButtonBrush));
    }

    private void OnPropertyChanged(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}

public sealed class CapabilityRow
{
    public CapabilityRow(CapabilityEntry entry)
    {
        Name = entry.Name;
        Category = entry.Category;
        StatusText = entry.Status.ToString();
        Source = entry.Source;
        RawValue = entry.RawValue ?? "-";
        Notes = entry.Notes ?? string.Empty;
        StatusBrush = entry.Status switch
        {
            CapabilityStatus.Supported => Brush.Parse("#15803D"),
            CapabilityStatus.RequiresAdmin => Brush.Parse("#B45309"),
            CapabilityStatus.NotSupported => Brush.Parse("#475569"),
            CapabilityStatus.Error => Brush.Parse("#B91C1C"),
            _ => Brush.Parse("#334155")
        };
    }

    public string Name { get; }
    public string Category { get; }
    public string StatusText { get; }
    public IBrush StatusBrush { get; }
    public string Source { get; }
    public string RawValue { get; }
    public string Notes { get; }
}
