using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using OpenLaptopControl.Core.Ipc;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Strictly On/Off driver interface for Battery Conservation Mode.
/// Deliberately exposes no method that takes a raw uint from a caller (Safety Rule 1 &amp; 2).
/// </summary>
public interface IEnergyDrvConservationDriver
{
    EnergyDrvReading ReadFresh();
    Task EnableConservationAsync(CancellationToken ct = default);
    Task DisableConservationAsync(CancellationToken ct = default);
}

internal interface IEnergyDrvWriteChannel
{
    void SendCode(uint code);
}

public sealed class ConservationWriteStepException : Exception
{
    public int Step { get; }

    public ConservationWriteStepException(int step, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Step = step;
    }
}

/// <summary>
/// Live EnergyDrv writer implementing only Conservation ON (0x08, 0x03) and OFF (0x05, 0x08)
/// 50 ms apart via IOCTL 0x831020F8. Never sends 0x07 (Rapid Charge) and never touches the registry.
/// </summary>
public sealed class EnergyDrvConservationDriver : IEnergyDrvConservationDriver
{
    private const uint EnableStep1 = 0x08u;
    private const uint EnableStep2 = 0x03u;
    private const uint DisableStep1 = 0x05u;
    private const uint DisableStep2 = 0x08u;

    private static readonly TimeSpan DefaultStepDelay = TimeSpan.FromMilliseconds(50);

    private readonly EnergyDrvReadProvider _readProvider;
    private readonly IEnergyDrvWriteChannel _writeChannel;
    private readonly TimeSpan _stepDelay;

    public EnergyDrvConservationDriver(EnergyDrvReadProvider readProvider)
        : this(readProvider, new Win32EnergyDrvWriteChannel(), DefaultStepDelay)
    {
    }

    internal EnergyDrvConservationDriver(
        EnergyDrvReadProvider readProvider,
        IEnergyDrvWriteChannel writeChannel,
        TimeSpan? stepDelay = null)
    {
        _readProvider = readProvider;
        _writeChannel = writeChannel;
        _stepDelay = stepDelay ?? DefaultStepDelay;
    }

    public EnergyDrvReading ReadFresh() => _readProvider.ReadFresh();

    public Task EnableConservationAsync(CancellationToken ct = default) =>
        SendSequenceAsync(EnableStep1, EnableStep2, ct);

    public Task DisableConservationAsync(CancellationToken ct = default) =>
        SendSequenceAsync(DisableStep1, DisableStep2, ct);

    private async Task SendSequenceAsync(uint firstCode, uint secondCode, CancellationToken ct)
    {
        try
        {
            _writeChannel.SendCode(firstCode);
        }
        catch (Exception ex)
        {
            throw new ConservationWriteStepException(1, $"Write failed at step 1: {ex.Message}", ex);
        }

        if (_stepDelay > TimeSpan.Zero)
        {
            await Task.Delay(_stepDelay, ct);
        }

        try
        {
            _writeChannel.SendCode(secondCode);
        }
        catch (Exception ex)
        {
            throw new ConservationWriteStepException(2, $"Write failed at step 2: {ex.Message}", ex);
        }
    }

    private sealed class Win32EnergyDrvWriteChannel : IEnergyDrvWriteChannel
    {
        private const string DevicePath = @"\\.\EnergyDrv";
        private const uint IoctlEnergyBatteryChargeMode = 0x831020F8u;
        private const uint FileReadData = 0x0001u;
        private const uint FileWriteData = 0x0002u;
        private const uint FileShareRead = 0x0001u;
        private const uint FileShareWrite = 0x0002u;
        private const uint OpenExisting = 3u;
        private const uint FileAttributeNormal = 0x80u;

        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            ref uint lpInBuffer,
            uint nInBufferSize,
            out uint lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        public void SendCode(uint code)
        {
            if (code is not (EnableStep1 or EnableStep2 or DisableStep1))
            {
                throw new InvalidOperationException($"Refused unapproved EnergyDrv payload 0x{code:X2}.");
            }

            if (!OperatingSystem.IsWindows())
            {
                throw new PlatformNotSupportedException("EnergyDrv is only supported on Windows.");
            }

            using var handle = CreateFile(
                DevicePath,
                FileReadData | FileWriteData,
                FileShareRead | FileShareWrite,
                IntPtr.Zero,
                OpenExisting,
                FileAttributeNormal,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                var win32Error = Marshal.GetLastWin32Error();
                throw new Win32Exception(win32Error, $"CreateFile failed (Win32={win32Error}): {new Win32Exception(win32Error).Message}");
            }

            var inBuffer = code;
            var ok = DeviceIoControl(
                handle,
                IoctlEnergyBatteryChargeMode,
                ref inBuffer,
                sizeof(uint),
                out _,
                sizeof(uint),
                out _,
                IntPtr.Zero);

            if (!ok)
            {
                var win32Error = Marshal.GetLastWin32Error();
                throw new Win32Exception(win32Error, $"DeviceIoControl failed (Win32={win32Error}): {new Win32Exception(win32Error).Message}");
            }
        }
    }
}

/// <summary>
/// Enforces Stage 9 guardrails around Battery Conservation On/Off writes:
/// argument check, elevation check, 2-second write cooldown, fresh pre-read,
/// refusal on failed or unexpected pre-read (0 or Rapid Charge bit 0x04),
/// NoChange short-circuit, two-step write (50 ms apart, cooldown armed in finally),
/// 300 ms wait + fresh read-back (cache updated), and zero retries.
/// </summary>
public sealed class BatteryConservationWriteService
{
    private const uint ConservationBitMask = 0x20u;
    private const uint RapidChargeBitMask = 0x04u;

    private static readonly TimeSpan DefaultReadBackDelay = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan DefaultCooldown = TimeSpan.FromSeconds(2);

    private readonly IEnergyDrvConservationDriver _driver;
    private readonly Func<bool> _isServiceElevatedProvider;
    private readonly TimeSpan _readBackDelay;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _cooldown;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private DateTimeOffset? _lastWriteUtc;

    public BatteryConservationWriteService(
        IEnergyDrvConservationDriver driver,
        Func<bool>? isServiceElevatedProvider = null,
        TimeSpan? readBackDelay = null,
        TimeProvider? timeProvider = null,
        TimeSpan? cooldown = null)
    {
        _driver = driver;
        _isServiceElevatedProvider = isServiceElevatedProvider ?? CapabilityProbeService.IsProcessElevated;
        _readBackDelay = readBackDelay ?? DefaultReadBackDelay;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _cooldown = cooldown ?? DefaultCooldown;
    }

    public async Task<SetConservationModeResult> SetConservationModeAsync(
        bool? enableConservation,
        CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            // 1. No argument -> Rejected_InvalidArgument
            if (!enableConservation.HasValue)
            {
                return new SetConservationModeResult
                {
                    Success = false,
                    ResultCode = SetConservationModeResultCode.RejectedInvalidArgument,
                    RequestedEnabled = null,
                    Error = "Missing required boolean field 'enableConservation'."
                };
            }

            var requested = enableConservation.Value;

            // 2. Not elevated -> RequiresAdmin
            if (!_isServiceElevatedProvider())
            {
                return new SetConservationModeResult
                {
                    Success = false,
                    ResultCode = SetConservationModeResultCode.RequiresAdmin,
                    RequestedEnabled = requested,
                    Error = "SetConservationMode requires an elevated (Administrator) OpenLaptopControl.Service process."
                };
            }

            // 3. Within 2 s of last write -> Rejected_Cooldown
            if (_cooldown > TimeSpan.Zero && _lastWriteUtc is { } lastWriteUtc)
            {
                var elapsed = _timeProvider.GetUtcNow() - lastWriteUtc;
                if (elapsed < _cooldown)
                {
                    return new SetConservationModeResult
                    {
                        Success = false,
                        ResultCode = SetConservationModeResultCode.RejectedCooldown,
                        RequestedEnabled = requested,
                        Error = $"Conservation switching is cooling down. Wait at least {_cooldown.TotalSeconds:0.##} seconds between writes."
                    };
                }
            }

            // 4. Fresh read. If it fails -> DriverError. No write.
            EnergyDrvReading preRead;
            try
            {
                preRead = _driver.ReadFresh();
            }
            catch (Exception ex)
            {
                return new SetConservationModeResult
                {
                    Success = false,
                    ResultCode = SetConservationModeResultCode.DriverError,
                    RequestedEnabled = requested,
                    Error = $"Pre-write read failed (step: pre-read): {ex.Message}"
                };
            }

            if (preRead.Status != CapabilityStatus.Supported || preRead.Decoded is null)
            {
                return new SetConservationModeResult
                {
                    Success = false,
                    ResultCode = SetConservationModeResultCode.DriverError,
                    RequestedEnabled = requested,
                    Error = $"Pre-write read failed (step: pre-read): {preRead.Error ?? preRead.Status.ToString()}"
                };
            }

            var preRaw = preRead.Decoded.RawUint;
            var preEnabled = (preRaw & ConservationBitMask) != 0;

            // 5. If value is 0 or bit 0x04 (Rapid Charge) is set -> Rejected_UnexpectedState. No write.
            if (preRaw == 0u || (preRaw & RapidChargeBitMask) != 0)
            {
                return new SetConservationModeResult
                {
                    Success = false,
                    ResultCode = SetConservationModeResultCode.RejectedUnexpectedState,
                    PreviousEnabled = preEnabled,
                    RequestedEnabled = requested,
                    ObservedEnabled = null,
                    PreviousRawUint = preRaw,
                    ObservedRawUint = null,
                    Error = preRaw == 0u
                        ? "EnergyDrv pre-read returned unexpected raw value 0x00000000."
                        : $"EnergyDrv pre-read has Rapid Charge bit (0x04) set (raw=0x{preRaw:X8}); refusing write."
                };
            }

            // 6. Already in requested state -> NoChange. No write.
            if (preEnabled == requested)
            {
                return new SetConservationModeResult
                {
                    Success = true,
                    ResultCode = SetConservationModeResultCode.NoChange,
                    PreviousEnabled = preEnabled,
                    RequestedEnabled = requested,
                    ObservedEnabled = preEnabled,
                    PreviousRawUint = preRaw,
                    ObservedRawUint = preRaw,
                    Error = null
                };
            }

            // 7. Send the two codes in order, 50 ms apart. Start the cooldown in a finally block.
            try
            {
                if (requested)
                {
                    await _driver.EnableConservationAsync(ct);
                }
                else
                {
                    await _driver.DisableConservationAsync(ct);
                }
            }
            catch (ConservationWriteStepException ex)
            {
                return new SetConservationModeResult
                {
                    Success = false,
                    ResultCode = SetConservationModeResultCode.DriverError,
                    PreviousEnabled = preEnabled,
                    RequestedEnabled = requested,
                    ObservedEnabled = null,
                    PreviousRawUint = preRaw,
                    ObservedRawUint = null,
                    Error = ex.Message
                };
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new SetConservationModeResult
                {
                    Success = false,
                    ResultCode = SetConservationModeResultCode.DriverError,
                    PreviousEnabled = preEnabled,
                    RequestedEnabled = requested,
                    ObservedEnabled = null,
                    PreviousRawUint = preRaw,
                    ObservedRawUint = null,
                    Error = $"Write failed: {ex.Message}"
                };
            }
            finally
            {
                _lastWriteUtc = _timeProvider.GetUtcNow();
            }

            // 8. Wait 300 ms, fresh read, update the cache. Match -> OK. Mismatch -> ExternalChangeDetected (success=false).
            if (_readBackDelay > TimeSpan.Zero)
            {
                await Task.Delay(_readBackDelay, ct);
            }

            EnergyDrvReading postRead;
            try
            {
                postRead = _driver.ReadFresh();
            }
            catch (Exception ex)
            {
                return new SetConservationModeResult
                {
                    Success = false,
                    ResultCode = SetConservationModeResultCode.DriverError,
                    PreviousEnabled = preEnabled,
                    RequestedEnabled = requested,
                    ObservedEnabled = null,
                    PreviousRawUint = preRaw,
                    ObservedRawUint = null,
                    Error = $"Post-write read-back failed (step: read-back): {ex.Message}"
                };
            }

            if (postRead.Status != CapabilityStatus.Supported || postRead.Decoded is null)
            {
                return new SetConservationModeResult
                {
                    Success = false,
                    ResultCode = SetConservationModeResultCode.DriverError,
                    PreviousEnabled = preEnabled,
                    RequestedEnabled = requested,
                    ObservedEnabled = null,
                    PreviousRawUint = preRaw,
                    ObservedRawUint = null,
                    Error = $"Post-write read-back failed (step: read-back): {postRead.Error ?? postRead.Status.ToString()}"
                };
            }

            var obsRaw = postRead.Decoded.RawUint;
            var obsEnabled = (obsRaw & ConservationBitMask) != 0;

            if (obsRaw != 0u && (obsRaw & RapidChargeBitMask) == 0 && obsEnabled == requested)
            {
                return new SetConservationModeResult
                {
                    Success = true,
                    ResultCode = SetConservationModeResultCode.Ok,
                    PreviousEnabled = preEnabled,
                    RequestedEnabled = requested,
                    ObservedEnabled = obsEnabled,
                    PreviousRawUint = preRaw,
                    ObservedRawUint = obsRaw,
                    Error = null
                };
            }

            return new SetConservationModeResult
            {
                Success = false,
                ResultCode = SetConservationModeResultCode.ExternalChangeDetected,
                PreviousEnabled = preEnabled,
                RequestedEnabled = requested,
                ObservedEnabled = obsEnabled,
                PreviousRawUint = preRaw,
                ObservedRawUint = obsRaw,
                Error = $"External change detected: requested Conservation={(requested ? "On" : "Off")}, observed={(obsEnabled ? "On" : "Off")} (raw=0x{obsRaw:X8})."
            };
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
