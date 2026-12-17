using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32.SafeHandles;

// Strictly read-only hardware sensor probe (Task 2.7) + single EnergyDrv read command (Stage 5).
var isAdmin = OperatingSystem.IsWindows() &&
    new WindowsPrincipal(WindowsIdentity.GetCurrent())
        .IsInRole(WindowsBuiltInRole.Administrator);

if (args.Length > 0 && args[0].Equals("energydrv-read", StringComparison.OrdinalIgnoreCase))
{
    Environment.ExitCode = EnergyDrvReader.RunOnce(isAdmin);
    return;
}

Console.WriteLine($"IsAdmin: {isAdmin}");
Console.WriteLine($"TimestampUtc: {DateTime.UtcNow:O}");
Console.WriteLine();

var computer = new Computer
{
    IsCpuEnabled = true,
    IsGpuEnabled = true,
    IsMemoryEnabled = true,
    IsMotherboardEnabled = true,
    IsControllerEnabled = true,
    IsBatteryEnabled = true,
    IsStorageEnabled = true,
    IsNetworkEnabled = false,
    IsPsuEnabled = false
};

try
{
    computer.Open();

    // Update twice with a short pause so differential sensors (power, load) can populate.
    var visitor = new UpdateVisitor();
    computer.Accept(visitor);
    Thread.Sleep(250);
    computer.Accept(visitor);

    Console.WriteLine("HardwareType\tHardwareName\tSensorName\tSensorType\tValue");
    foreach (var hardware in computer.Hardware)
    {
        DumpHardware(hardware, parentName: null);
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"ERROR: {ex}");
    Environment.ExitCode = 1;
}
finally
{
    computer.Close();
}

static void DumpHardware(IHardware hardware, string? parentName)
{
    var hwLabel = parentName is null
        ? hardware.Name
        : $"{parentName} / {hardware.Name}";

    if (hardware.Sensors.Length == 0)
    {
        Console.WriteLine($"{hardware.HardwareType}\t{hwLabel}\t<no sensors>\t-\tnull");
    }
    else
    {
        foreach (var sensor in hardware.Sensors)
        {
            var valueStr = sensor.Value.HasValue
                ? sensor.Value.Value.ToString("G", CultureInfo.InvariantCulture)
                : "null";

            Console.WriteLine($"{hardware.HardwareType}\t{hwLabel}\t{sensor.Name}\t{sensor.SensorType}\t{valueStr}");
        }
    }

    foreach (var sub in hardware.SubHardware)
    {
        DumpHardware(sub, hwLabel);
    }
}

/// <summary>
/// Read-only visitor that refreshes every hardware and sub-hardware node.
/// </summary>
internal sealed class UpdateVisitor : IVisitor
{
    public void VisitComputer(IComputer computer)
    {
        computer.Traverse(this);
    }

    public void VisitHardware(IHardware hardware)
    {
        hardware.Update();
        foreach (var subHardware in hardware.SubHardware)
        {
            subHardware.Accept(this);
        }
    }

    public void VisitSensor(ISensor sensor) { }

    public void VisitParameter(IParameter parameter) { }
}

internal static partial class EnergyDrvReader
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

    public static int RunOnce(bool isAdmin)
    {
        Console.WriteLine($"IsAdmin: {isAdmin}");
        Console.WriteLine($"TimestampUtc: {DateTime.UtcNow:O}");
        Console.WriteLine($"Device: {DevicePath}");
        Console.WriteLine($"IOCTL: 0x{IoctlEnergyBatteryChargeMode:X8}");
        Console.WriteLine($"InBuffer: 0x{ReadInputBuffer:X8} (size={sizeof(uint)} bytes)");

        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("ERROR: EnergyDrv is only supported on Windows.");
            return 1;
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
            var err = Marshal.GetLastWin32Error();
            Console.Error.WriteLine($"ERROR: CreateFile({DevicePath}) failed with Win32 error {err}.");
            return 1;
        }

        var inValue = ReadInputBuffer;
        var ok = DeviceIoControl(
            handle,
            IoctlEnergyBatteryChargeMode,
            ref inValue,
            sizeof(uint),
            out var rawOut,
            sizeof(uint),
            out var bytesReturned,
            IntPtr.Zero);

        if (!ok)
        {
            var err = Marshal.GetLastWin32Error();
            Console.Error.WriteLine($"ERROR: DeviceIoControl(0x{IoctlEnergyBatteryChargeMode:X8}) failed with Win32 error {err}.");
            return 1;
        }

        var reversed = BinaryPrimitives.ReverseEndianness(rawOut);
        var bit17 = (reversed & (1u << 17)) != 0;
        var bit26 = (reversed & (1u << 26)) != 0;
        var bit29 = (reversed & (1u << 29)) != 0;

        Console.WriteLine($"BytesReturned: {bytesReturned}");
        Console.WriteLine($"RawUint: 0x{rawOut:X8} ({rawOut})");
        Console.WriteLine($"ByteReversedUint: 0x{reversed:X8} ({reversed})");
        Console.WriteLine($"Bit17: {bit17}");
        Console.WriteLine($"Bit26: {bit26}");
        Console.WriteLine($"Bit29: {bit29}");
        return 0;
    }
}
