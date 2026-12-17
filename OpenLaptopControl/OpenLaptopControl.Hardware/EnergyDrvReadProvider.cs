using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Strictly read-only provider for \\.\EnergyDrv IOCTL 0x831020F8 (fixed input 0xFF, 4B in / 4B out).
/// Caches each probe for 30 seconds (Decision D9) and never retries in a loop.
/// </summary>
public sealed class EnergyDrvReadProvider
{
    private const string DevicePath = @"\\.\EnergyDrv";
    private const uint IoctlEnergyBatteryChargeMode = 0x831020F8u;
    private const uint ReadInputBuffer = 0xFFu;
    private const uint FileReadData = 0x0001u;
    private const uint FileWriteData = 0x0002u;
    private const uint FileShareRead = 0x0001u;
    private const uint FileShareWrite = 0x0002u;
    private const uint OpenExisting = 3u;
    private const uint FileAttributeNormal = 0x80u;
    private const int ErrorAccessDenied = 5;

    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    private readonly Lock _sync = new();
    private readonly TimeProvider _timeProvider;
    private DateTimeOffset? _lastReadUtc;
    private EnergyDrvReading? _cached;

    public EnergyDrvReadProvider(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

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

    public EnergyDrvReading ReadCached()
    {
        lock (_sync)
        {
            var now = _timeProvider.GetUtcNow();
            if (_cached is not null && _lastReadUtc.HasValue && (now - _lastReadUtc.Value) < CacheDuration)
            {
                return _cached;
            }

            var fresh = ReadOnceInternal();
            _cached = fresh;
            _lastReadUtc = now;
            return fresh;
        }
    }

    /// <summary>
    /// Performs a single fresh EnergyDrv read (bypassing the 30 s cache) and updates the cache.
    /// Used once before and once after an approved Conservation write (Decision D18).
    /// </summary>
    public EnergyDrvReading ReadFresh()
    {
        lock (_sync)
        {
            var now = _timeProvider.GetUtcNow();
            var fresh = ReadOnceInternal();
            _cached = fresh;
            _lastReadUtc = now;
            return fresh;
        }
    }

    private static EnergyDrvReading ReadOnceInternal()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new EnergyDrvReading(CapabilityStatus.NotSupported, null, "EnergyDrv is only supported on Windows.");
        }

        try
        {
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
                var message = new Win32Exception(win32Error).Message;
                var status = win32Error == ErrorAccessDenied
                    ? CapabilityStatus.RequiresAdmin
                    : CapabilityStatus.Error;
                return new EnergyDrvReading(status, null, $"CreateFile failed (Win32={win32Error}): {message}");
            }

            var inBuffer = ReadInputBuffer;
            var ok = DeviceIoControl(
                handle,
                IoctlEnergyBatteryChargeMode,
                ref inBuffer,
                sizeof(uint),
                out var outBuffer,
                sizeof(uint),
                out var bytesReturned,
                IntPtr.Zero);

            if (!ok)
            {
                var win32Error = Marshal.GetLastWin32Error();
                var message = new Win32Exception(win32Error).Message;
                var status = win32Error == ErrorAccessDenied
                    ? CapabilityStatus.RequiresAdmin
                    : CapabilityStatus.Error;
                return new EnergyDrvReading(status, null, $"DeviceIoControl failed (Win32={win32Error}): {message}");
            }

            if (bytesReturned != sizeof(uint))
            {
                return new EnergyDrvReading(
                    CapabilityStatus.Error,
                    null,
                    $"Unexpected EnergyDrv output size: {bytesReturned} bytes (expected {sizeof(uint)}).");
            }

            return new EnergyDrvReading(CapabilityStatus.Supported, Decode(outBuffer), null);
        }
        catch (Exception ex)
        {
            return new EnergyDrvReading(CapabilityStatus.Error, null, ex.Message);
        }
    }

    /// <summary>
    /// Decodes the 4-byte EnergyDrv output (byte-reversed uint; bit 29 = Conservation,
    /// bits 17/26 = Normal vs RapidCharge). Unknown bits (e.g. bit 25 on 83JE) are preserved in RawUint/ByteReversedUint.
    /// </summary>
    public static EnergyDrvDecoded Decode(uint rawUint)
    {
        var byteReversed = BinaryPrimitives.ReverseEndianness(rawUint);
        var bit17 = (byteReversed & (1u << 17)) != 0;
        var bit26 = (byteReversed & (1u << 26)) != 0;
        var bit29 = (byteReversed & (1u << 29)) != 0;

        ChargeState chargeState;
        if (bit29)
        {
            chargeState = ChargeState.Conservation;
        }
        else if (bit17)
        {
            chargeState = bit26 ? ChargeState.RapidCharge : ChargeState.Normal;
        }
        else if (bit26)
        {
            chargeState = ChargeState.RapidCharge;
        }
        else
        {
            chargeState = ChargeState.Normal;
        }

        return new EnergyDrvDecoded(
            RawUint: rawUint,
            ByteReversedUint: byteReversed,
            Bit17: bit17,
            Bit26: bit26,
            Bit29: bit29,
            ChargeState: chargeState);
    }
}

public sealed record EnergyDrvDecoded(
    uint RawUint,
    uint ByteReversedUint,
    bool Bit17,
    bool Bit26,
    bool Bit29,
    ChargeState ChargeState);

public sealed record EnergyDrvReading(
    CapabilityStatus Status,
    EnergyDrvDecoded? Decoded,
    string? Error);
