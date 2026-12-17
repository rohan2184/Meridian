using System.ComponentModel;
using System.Runtime.InteropServices;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Read-only Windows power plan reader using powrprof.dll (non-elevated).
/// </summary>
public sealed class WindowsPowerPlanProvider
{
    private const uint ErrorSuccess = 0;

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadFriendlyName(
        IntPtr rootPowerKey,
        in Guid schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        IntPtr powerSettingGuid,
        IntPtr buffer,
        ref uint bufferSize);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public WindowsPowerPlanReading Read()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new WindowsPowerPlanReading(CapabilityStatus.NotSupported, null, null, "Windows only.");
        }

        IntPtr schemePtr = IntPtr.Zero;
        try
        {
            var err = PowerGetActiveScheme(IntPtr.Zero, out schemePtr);
            if (err != ErrorSuccess || schemePtr == IntPtr.Zero)
            {
                var msg = new Win32Exception((int)err).Message;
                return new WindowsPowerPlanReading(CapabilityStatus.Error, null, null, $"PowerGetActiveScheme failed ({err}): {msg}");
            }

            var schemeGuid = Marshal.PtrToStructure<Guid>(schemePtr);

            uint size = 0;
            _ = PowerReadFriendlyName(IntPtr.Zero, in schemeGuid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size);
            if (size == 0)
            {
                return new WindowsPowerPlanReading(CapabilityStatus.Supported, schemeGuid, schemeGuid.ToString("D"), null);
            }

            var namePtr = Marshal.AllocHGlobal((int)size);
            try
            {
                var nameErr = PowerReadFriendlyName(IntPtr.Zero, in schemeGuid, IntPtr.Zero, IntPtr.Zero, namePtr, ref size);
                if (nameErr != ErrorSuccess)
                {
                    var msg = new Win32Exception((int)nameErr).Message;
                    return new WindowsPowerPlanReading(CapabilityStatus.Error, schemeGuid, null, $"PowerReadFriendlyName failed ({nameErr}): {msg}");
                }

                var friendlyName = Marshal.PtrToStringUni(namePtr)?.TrimEnd('\0');
                return new WindowsPowerPlanReading(
                    CapabilityStatus.Supported,
                    schemeGuid,
                    string.IsNullOrWhiteSpace(friendlyName) ? schemeGuid.ToString("D") : friendlyName,
                    null);
            }
            finally
            {
                Marshal.FreeHGlobal(namePtr);
            }
        }
        catch (Exception ex)
        {
            return new WindowsPowerPlanReading(CapabilityStatus.Error, null, null, ex.Message);
        }
        finally
        {
            if (schemePtr != IntPtr.Zero)
            {
                LocalFree(schemePtr);
            }
        }
    }
}

public sealed record WindowsPowerPlanReading(
    CapabilityStatus Status,
    Guid? SchemeGuid,
    string? PlanName,
    string? Error);
