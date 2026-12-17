using Microsoft.Win32;

namespace OpenLaptopControl.Hardware;

public sealed record FirmwareIdentity(string? Manufacturer, string? Product, string? Bios)
{
    public static FirmwareIdentity Read()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return new(key?.GetValue("SystemManufacturer") as string,
            key?.GetValue("SystemProductName") as string, key?.GetValue("BIOSVersion") as string);
    }
}

// Both singleton writers hold this same lock from preflight through reconciliation.
public sealed class HardwareWriteGuard(Func<FirmwareIdentity?> readIdentity)
{
    internal SemaphoreSlim Gate { get; } = new(1, 1);
    private Func<bool>? _refresh;

    public bool IsSupported()
    {
        try
        {
            return readIdentity() is { Manufacturer: "LENOVO", Product: "83JE", Bios: "R3CN44WW" };
        }
        catch (Exception)
        {
            return false;
        }
    }

    public string? ReadOnlyReason()
    {
        if (!IsSupported()) return "Unverified model or BIOS";
        if (!Gate.Wait(0)) return "Hardware change in progress";
        try
        {
            return Reconcile() ? null : "Hardware state uncertain";
        }
        finally
        {
            Gate.Release();
        }
    }

    internal void Begin(Func<bool> refresh) => _refresh = refresh;
    internal void Verified() => _refresh = null;

    internal bool Reconcile()
    {
        if (_refresh is null) return true;
        try
        {
            if (!_refresh()) return false;
            Verified();
            return true;
        }
        catch (Exception)
        {
            // Keep the pending read across requests. Never replay the write.
            return false;
        }
    }
}
