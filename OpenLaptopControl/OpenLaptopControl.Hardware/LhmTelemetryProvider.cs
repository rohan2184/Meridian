using LibreHardwareMonitor.Hardware;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Read-only wrapper around LibreHardwareMonitorLib.
/// Gracefully handles non-elevated execution where kernel/MSR/NVMe/NVAPI sensors may be null or missing.
/// </summary>
public sealed class LhmTelemetryProvider : IDisposable
{
    private readonly Lock _sync = new();
    private readonly Computer _computer;
    private readonly UpdateVisitor _visitor = new();
    private bool _opened;
    private bool _disposed;

    public LhmTelemetryProvider()
    {
        _computer = new Computer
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
    }

    public LhmReading Sample()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!_opened)
            {
                _computer.Open();
                _opened = true;
                // First pass primes differential sensors.
                _computer.Accept(_visitor);
                Thread.Sleep(100);
            }

            _computer.Accept(_visitor);
            return ExtractReading();
        }
    }

    private LhmReading ExtractReading()
    {
        string cpuName = "Unknown CPU";
        double? cpuTotalLoad = null;
        double? cpuMaxCoreLoad = null;
        double? cpuPackageTemp = null;
        double? cpuPackagePower = null;

        string igpuName = "Unavailable";
        double? igpuClock = null;
        double? igpuVoltage = null;
        double? igpuLoad = null;
        double? igpuMemUsed = null;
        double? igpuMemTotal = null;

        string dgpuName = "NVIDIA GeForce RTX 5050 Laptop GPU";
        bool dgpuPresent = false;
        double? dgpuTemp = null;
        double? dgpuLoad = null;
        double? dgpuPower = null;

        double? physUsed = null;
        double? physAvail = null;
        double? physLoad = null;
        double? virtUsed = null;
        double? virtAvail = null;
        double? virtLoad = null;

        string batteryName = "Unknown Battery";
        bool batteryPresent = false;
        double? batLevel = null;
        double? batRem = null;
        double? batFull = null;
        double? batDesign = null;
        double? batVolt = null;
        double? batRate = null;

        string storageName = "Unavailable";
        bool storagePresent = false;
        double? storageTemp = null;
        double? storageLife = null;
        double? storageFree = null;
        double? storageTotal = null;
        double? storageUsedPct = null;

        bool hasFanRpmSensors = false;

        foreach (var hw in _computer.Hardware)
        {
            if (HasAnyFanSensor(hw))
            {
                hasFanRpmSensors = true;
            }

            switch (hw.HardwareType)
            {
                case HardwareType.Cpu:
                    cpuName = hw.Name;
                    cpuTotalLoad = GetSensorValue(hw, "CPU Total", SensorType.Load);
                    cpuMaxCoreLoad = GetSensorValue(hw, "CPU Core Max", SensorType.Load);
                    cpuPackageTemp = GetSensorValue(hw, "CPU Package", SensorType.Temperature);
                    cpuPackagePower = GetSensorValue(hw, "CPU Package", SensorType.Power);
                    break;

                case HardwareType.GpuIntel:
                    igpuName = hw.Name;
                    igpuClock = GetSensorValue(hw, "GPU Core", SensorType.Clock);
                    igpuVoltage = GetSensorValue(hw, "GPU Core", SensorType.Voltage);
                    igpuLoad = GetSensorValue(hw, "D3D 3D", SensorType.Load);
                    igpuMemUsed = GetSensorValue(hw, "D3D Shared Memory Used", SensorType.SmallData);
                    igpuMemTotal = GetSensorValue(hw, "D3D Shared Memory Total", SensorType.SmallData);
                    break;

                case HardwareType.GpuNvidia:
                    dgpuPresent = true;
                    dgpuName = hw.Name;
                    dgpuTemp = GetSensorValue(hw, "GPU Core", SensorType.Temperature);
                    dgpuLoad = GetSensorValue(hw, "GPU Core", SensorType.Load);
                    dgpuPower = GetSensorValue(hw, "GPU Package", SensorType.Power);
                    break;

                case HardwareType.Memory:
                    if (hw.Name.Equals("Total Memory", StringComparison.OrdinalIgnoreCase))
                    {
                        physUsed = GetSensorValue(hw, "Memory Used", SensorType.Data);
                        physAvail = GetSensorValue(hw, "Memory Available", SensorType.Data);
                        physLoad = GetSensorValue(hw, "Memory", SensorType.Load);
                    }
                    else if (hw.Name.Equals("Virtual Memory", StringComparison.OrdinalIgnoreCase))
                    {
                        virtUsed = GetSensorValue(hw, "Memory Used", SensorType.Data);
                        virtAvail = GetSensorValue(hw, "Memory Available", SensorType.Data);
                        virtLoad = GetSensorValue(hw, "Memory", SensorType.Load);
                    }
                    break;

                case HardwareType.Battery:
                    batteryPresent = true;
                    batteryName = hw.Name;
                    batDesign = GetSensorValue(hw, "Designed Capacity", SensorType.Energy);
                    batFull = GetSensorValue(hw, "Fully-Charged Capacity", SensorType.Energy);
                    batRem = GetSensorValue(hw, "Remaining Capacity", SensorType.Energy);
                    batLevel = GetSensorValue(hw, "Charge Level", SensorType.Level);
                    batVolt = GetSensorValue(hw, "Voltage", SensorType.Voltage);
                    batRate = GetSensorValue(hw, "Charge/Discharge Rate", SensorType.Power);
                    break;

                case HardwareType.Storage when !storagePresent:
                    storagePresent = true;
                    storageName = hw.Name;
                    storageTemp = GetSensorValue(hw, "Composite Temperature", SensorType.Temperature)
                        ?? GetSensorValue(hw, "Temperature", SensorType.Temperature);
                    storageLife = GetSensorValue(hw, "Life", SensorType.Level);
                    storageFree = GetSensorValue(hw, "Free Space", SensorType.Data);
                    storageTotal = GetSensorValue(hw, "Total Space", SensorType.Data);
                    storageUsedPct = GetSensorValue(hw, "Used Space", SensorType.Load);
                    break;
            }
        }

        return new LhmReading(
            Cpu: new CpuTelemetry
            {
                Name = cpuName,
                TotalLoadPercent = cpuTotalLoad,
                MaxCoreLoadPercent = cpuMaxCoreLoad,
                PackageTempCelsius = cpuPackageTemp,
                PackagePowerWatts = cpuPackagePower
            },
            Gpu: new GpuTelemetry
            {
                IntegratedName = igpuName,
                IntegratedCoreClockMhz = igpuClock,
                IntegratedCoreVoltageVolts = igpuVoltage,
                IntegratedLoadPercent = igpuLoad,
                IntegratedSharedMemUsedMb = igpuMemUsed,
                IntegratedSharedMemTotalMb = igpuMemTotal,
                DiscreteName = dgpuName,
                DiscretePresentInLhm = dgpuPresent,
                DiscreteTempCelsius = dgpuTemp,
                DiscreteLoadPercent = dgpuLoad,
                DiscretePowerWatts = dgpuPower
            },
            Memory: new MemoryTelemetry
            {
                PhysicalUsedGb = physUsed,
                PhysicalAvailableGb = physAvail,
                PhysicalLoadPercent = physLoad,
                VirtualUsedGb = virtUsed,
                VirtualAvailableGb = virtAvail,
                VirtualLoadPercent = virtLoad
            },
            Battery: new BatteryTelemetry
            {
                Name = batteryName,
                DesignedCapacityMwh = batDesign,
                FullChargedCapacityMwh = batFull,
                RemainingCapacityMwh = batRem,
                ChargeLevelPercent = batLevel,
                VoltageVolts = batVolt,
                RateWatts = batRate
            },
            Storage: new StorageTelemetry
            {
                Name = storageName,
                CompositeTempCelsius = storageTemp,
                LifePercent = storageLife,
                FreeSpaceGb = storageFree,
                TotalSpaceGb = storageTotal,
                UsedPercent = storageUsedPct
            },
            BatteryPresent: batteryPresent,
            StoragePresent: storagePresent,
            HasFanRpmSensors: hasFanRpmSensors);
    }

    private static double? GetSensorValue(IHardware hardware, string name, SensorType type)
    {
        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType == type &&
                sensor.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return sensor.Value.HasValue ? Math.Round(sensor.Value.Value, 2) : null;
            }
        }

        return null;
    }

    private static bool HasAnyFanSensor(IHardware hardware)
    {
        if (hardware.Sensors.Any(s => s.SensorType == SensorType.Fan && s.Value.HasValue))
        {
            return true;
        }

        return hardware.SubHardware.Any(HasAnyFanSensor);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_opened)
            {
                _computer.Close();
                _opened = false;
            }
        }
    }

    private sealed class UpdateVisitor : IVisitor
    {
        public void VisitComputer(IComputer computer) => computer.Traverse(this);

        public void VisitHardware(IHardware hardware)
        {
            hardware.Update();
            foreach (var sub in hardware.SubHardware)
            {
                sub.Accept(this);
            }
        }

        public void VisitSensor(ISensor sensor) { }
        public void VisitParameter(IParameter parameter) { }
    }
}

public sealed record LhmReading(
    CpuTelemetry Cpu,
    GpuTelemetry Gpu,
    MemoryTelemetry Memory,
    BatteryTelemetry Battery,
    StorageTelemetry Storage,
    bool BatteryPresent,
    bool StoragePresent,
    bool HasFanRpmSensors);
