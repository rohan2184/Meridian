using System.Management;
using OpenLaptopControl.Core.Ipc;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Abstraction for reading/writing LENOVO_GAMEZONE_DATA SmartFanMode so guardrails can be unit-tested without WMI.
/// </summary>
public interface ILenovoPowerModeWriter
{
    int? GetSmartFanMode();
    int? GetThermalMode();
    void SetSmartFanMode(uint mode);
}

/// <summary>
/// Abstraction for checking AC online status before allowing Performance (3) mode writes.
/// </summary>
public interface IBatteryPowerSource
{
    bool? IsPowerOnline();
}

/// <summary>
/// Live WMI writer for LENOVO_GAMEZONE_DATA.SetSmartFanMode (no retries).
/// </summary>
public sealed class LenovoPowerModeWriter : ILenovoPowerModeWriter
{
    private const string WmiNamespace = @"\\.\root\WMI";
    private const string GameZoneQuery = "SELECT * FROM LENOVO_GAMEZONE_DATA";

    public int? GetSmartFanMode() => InvokeOutUInt32("GetSmartFanMode");

    public int? GetThermalMode() => InvokeOutUInt32("GetThermalMode");

    public void SetSmartFanMode(uint mode)
    {
        var scope = new ManagementScope(WmiNamespace);
        scope.Connect();

        using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(GameZoneQuery));
        using var collection = searcher.Get();
        using var instance = collection.Cast<ManagementObject>().FirstOrDefault()
            ?? throw new InvalidOperationException("LENOVO_GAMEZONE_DATA instance not found.");

        using var inParams = instance.GetMethodParameters("SetSmartFanMode");
        inParams["Data"] = mode;
        using var _ = instance.InvokeMethod("SetSmartFanMode", inParams, null);
    }

    private static int? InvokeOutUInt32(string methodName)
    {
        var scope = new ManagementScope(WmiNamespace);
        scope.Connect();

        using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(GameZoneQuery));
        using var collection = searcher.Get();
        using var instance = collection.Cast<ManagementObject>().FirstOrDefault()
            ?? throw new InvalidOperationException("LENOVO_GAMEZONE_DATA instance not found.");

        using var outParams = instance.InvokeMethod(methodName, null, null);
        return outParams?["Data"] is null ? null : Convert.ToInt32(outParams["Data"]);
    }
}

/// <summary>
/// Enforces Stage 7/8 guardrails around SetSmartFanMode:
/// allowlisted targets {1, 2, 3}, elevation check, AC check for Performance (3),
/// minimum 2-second write cooldown (Decision D15), SemaphoreSlim serialization,
/// verified initial mode, single WMI write and mandatory 300 ms read-back.
/// Stage 10 reports a mismatch as failure without retrying.
/// </summary>
public sealed class PowerModeWriteService
{
    public const string ResultOk = SetSmartFanModeResultCode.Ok;
    public const string ResultExternalChangeDetected = SetSmartFanModeResultCode.ExternalChangeDetected;
    public const string ResultRequiresAdmin = SetSmartFanModeResultCode.RequiresAdmin;
    public const string ResultRejectedInvalidMode = SetSmartFanModeResultCode.RejectedInvalidMode;
    public const string ResultRejectedAcRequired = SetSmartFanModeResultCode.RejectedAcRequired;
    public const string ResultRejectedCooldown = SetSmartFanModeResultCode.RejectedCooldown;
    public const string ResultWmiError = SetSmartFanModeResultCode.WmiError;

    private static readonly TimeSpan DefaultReadBackDelay = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan DefaultCooldown = TimeSpan.FromSeconds(2);

    private readonly ILenovoPowerModeWriter _writer;
    private readonly IBatteryPowerSource _batteryPowerSource;
    private readonly Func<bool> _isServiceElevatedProvider;
    private readonly TimeSpan _readBackDelay;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _cooldown;
    private readonly HardwareWriteGuard _guard;
    private DateTimeOffset? _lastWriteUtc;

    public PowerModeWriteService(
        HardwareWriteGuard guard,
        ILenovoPowerModeWriter writer,
        IBatteryPowerSource batteryPowerSource,
        Func<bool>? isServiceElevatedProvider = null,
        TimeSpan? readBackDelay = null,
        TimeProvider? timeProvider = null,
        TimeSpan? cooldown = null)
    {
        _writer = writer;
        _batteryPowerSource = batteryPowerSource;
        _guard = guard;
        _isServiceElevatedProvider = isServiceElevatedProvider ?? CapabilityProbeService.IsProcessElevated;
        _readBackDelay = readBackDelay ?? DefaultReadBackDelay;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _cooldown = cooldown ?? DefaultCooldown;
    }

    public static bool IsAllowedTargetMode(int? targetMode) => targetMode is 1 or 2 or 3;

    public async Task<SetSmartFanModeResult> SetSmartFanModeAsync(int? targetMode, CancellationToken ct = default)
    {
        var requested = targetMode ?? 0;

        await _guard.Gate.WaitAsync(ct);
        var attempted = false;
        int? previousSmartFanMode = null;
        try
        {
            if (!IsAllowedTargetMode(targetMode))
            {
                return new SetSmartFanModeResult
                {
                    Success = false,
                    ResultCode = ResultRejectedInvalidMode,
                    RequestedMode = requested,
                    Error = $"TargetMode '{targetMode?.ToString() ?? "null"}' is invalid. Only Quiet (1), Balance (2), and Performance (3) are allowed."
                };
            }

            if (!_isServiceElevatedProvider())
            {
                return new SetSmartFanModeResult
                {
                    Success = false,
                    ResultCode = ResultRequiresAdmin,
                    RequestedMode = requested,
                    Error = "SetSmartFanMode requires an elevated (Administrator) OpenLaptopControl.Service process."
                };
            }

            if (!_guard.IsSupported())
            {
                return new SetSmartFanModeResult
                {
                    RequestedMode = requested,
                    ResultCode = WriteSafetyCode.UnsupportedHardware,
                    Error = "Read-only. Writes require a verified Lenovo 83JE with BIOS R3CN44WW."
                };
            }

            if (!_guard.Reconcile())
            {
                return new SetSmartFanModeResult
                {
                    RequestedMode = requested,
                    ResultCode = WriteSafetyCode.StateUncertain,
                    Error = "Previous hardware state is uncertain. Writes are blocked until a fresh reading succeeds."
                };
            }

            if (targetMode == 3)
            {
                bool? powerOnline;
                try
                {
                    powerOnline = _batteryPowerSource.IsPowerOnline();
                }
                catch (Exception ex)
                {
                    return new SetSmartFanModeResult
                    {
                        Success = false,
                        ResultCode = ResultRejectedAcRequired,
                        RequestedMode = requested,
                        Error = $"Performance mode requires AC power (failed to verify AC status: {ex.Message})."
                    };
                }

                if (powerOnline != true)
                {
                    return new SetSmartFanModeResult
                    {
                        Success = false,
                        ResultCode = ResultRejectedAcRequired,
                        RequestedMode = requested,
                        Error = "Performance mode (3) requires AC power online."
                    };
                }
            }

            if (_cooldown > TimeSpan.Zero && _lastWriteUtc is { } lastWriteUtc)
            {
                var elapsed = _timeProvider.GetUtcNow() - lastWriteUtc;
                if (elapsed < _cooldown)
                {
                    return new SetSmartFanModeResult
                    {
                        Success = false,
                        ResultCode = ResultRejectedCooldown,
                        PreviousMode = null,
                        RequestedMode = requested,
                        ObservedSmartFanMode = null,
                        ObservedThermalMode = null,
                        Error = $"Mode switching is cooling down. Wait at least {_cooldown.TotalSeconds:0.##} seconds between writes."
                    };
                }
            }

            previousSmartFanMode = _writer.GetSmartFanMode();
            if (!IsAllowedTargetMode(previousSmartFanMode))
            {
                return new SetSmartFanModeResult
                {
                    RequestedMode = requested,
                    ResultCode = WriteSafetyCode.StateUncertain,
                    Error = "Cannot verify a restorable power mode."
                };
            }

            ct.ThrowIfCancellationRequested();
            _guard.Begin(() => IsAllowedTargetMode(_writer.GetSmartFanMode()));
            attempted = true;
            try
            {
                _writer.SetSmartFanMode((uint)targetMode!.Value);
            }
            finally
            {
                _lastWriteUtc = _timeProvider.GetUtcNow();
            }

            if (_readBackDelay > TimeSpan.Zero)
            {
                await Task.Delay(_readBackDelay, CancellationToken.None);
            }

            var observedSmartFanMode = _writer.GetSmartFanMode();
            var observedThermalMode = _writer.GetThermalMode();
            if (!IsAllowedTargetMode(observedSmartFanMode))
            {
                return new SetSmartFanModeResult
                {
                    ResultCode = WriteSafetyCode.StateUncertain,
                    PreviousMode = previousSmartFanMode,
                    RequestedMode = requested,
                    Error = "Unknown power mode after write. Check the device before continuing."
                };
            }
            _guard.Verified();

            if (observedSmartFanMode == targetMode.Value)
            {
                return new SetSmartFanModeResult
                {
                    Success = true,
                    ResultCode = ResultOk,
                    PreviousMode = previousSmartFanMode,
                    RequestedMode = targetMode.Value,
                    ObservedSmartFanMode = observedSmartFanMode,
                    ObservedThermalMode = observedThermalMode,
                    Error = null
                };
            }

            return new SetSmartFanModeResult
            {
                Success = false,
                ResultCode = ResultExternalChangeDetected,
                PreviousMode = previousSmartFanMode,
                RequestedMode = targetMode.Value,
                ObservedSmartFanMode = observedSmartFanMode,
                ObservedThermalMode = observedThermalMode,
                Error = $"External change detected: requested mode {targetMode.Value}, observed SmartFanMode={observedSmartFanMode?.ToString() ?? "null"} (Vantage/GAService/Fn+Q may have overridden it)."
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new SetSmartFanModeResult
            {
                Success = false,
                ResultCode = ResultWmiError,
                PreviousMode = previousSmartFanMode,
                RequestedMode = requested,
                Error = ex.Message
            };
        }
        finally
        {
            if (attempted) _guard.Reconcile();
            _guard.Gate.Release();
        }
    }
}
