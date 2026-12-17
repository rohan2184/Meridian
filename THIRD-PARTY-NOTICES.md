# Third-Party Notices

This document tracks third-party libraries, tools, and reference-only projects used by **Meridian**.

---

## 1. Runtime & Build Dependencies

| Component | Version | License | Usage in Meridian | Source / Project URL |
|---|---|---|---|---|
| **LibreHardwareMonitorLib** | `0.9.6` | `MPL-2.0` (Mozilla Public License 2.0) | NuGet package in `OpenLaptopControl.Hardware` and `HardwareProbe` for read-only sensor enumeration | https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| **Avalonia UI** (`Avalonia`, `Avalonia.Desktop`, `Avalonia.Fonts.Inter`, `Avalonia.Themes.Fluent`) | `12.2.1` | `MIT` | NuGet packages in `OpenLaptopControl.Desktop` for cross-platform Fluent UI | https://github.com/AvaloniaUI/Avalonia |
| **Avalonia.Headless** | `12.2.1` | `MIT` | Test-only rendering, keyboard navigation and display scaling | https://github.com/AvaloniaUI/Avalonia |
| **.NET & Microsoft Extensions** (`Microsoft.Extensions.Hosting`, `Microsoft.Extensions.Hosting.WindowsServices`) | `10.0.16` | `MIT` | .NET 10 runtime and Windows Service host in `OpenLaptopControl.Service` | https://github.com/dotnet/runtime |
| **System.Management** | `11.0.1` | `MIT` | WMI/CIM query wrapper in `OpenLaptopControl.Hardware` | https://github.com/dotnet/runtime |
| **System.Diagnostics.PerformanceCounter** | `11.0.1` | `MIT` | Read-only Windows performance counters in `OpenLaptopControl.Hardware` (`CpuClockProvider`) | https://github.com/dotnet/runtime |
| **Serilog** (`Serilog`, `Serilog.Extensions.Hosting`, `Serilog.Extensions.Logging`, `Serilog.Sinks.File`) | `4.4.2` / `11.0.1` / `11.0.1` / `8.0.0` | `Apache-2.0` | Rolling file audit logging (`logs/service-audit-.log`) in `OpenLaptopControl.Service` | https://github.com/serilog/serilog |
| **xUnit** (`xunit`, `xunit.runner.visualstudio`) | `2.9.3` / `3.1.4` | `Apache-2.0` | Unit testing framework in `OpenLaptopControl.Tests` | https://github.com/xunit/xunit |
| **Microsoft.NET.Test.Sdk** | `17.14.1` | `MIT` | .NET test host in `OpenLaptopControl.Tests` | https://github.com/microsoft/vstest |
| **coverlet.collector** | `6.0.4` | `MIT` | Code coverage collector in `OpenLaptopControl.Tests` | https://github.com/coverlet-coverage/coverlet |

---

## 2. Reference-Only Projects (No Code Copied — Decision D5)

Per Decision D5, Meridian is an independent clean-room re-implementation. The following open-source repositories were consulted solely for hardware/WMI identifier and protocol behavior verification:

| Project | License | Role | Repository URL |
|---|---|---|---|
| **LenovoLegionToolkit** (`LenovoLegionToolkit-Team`) | `GPL-3.0` | Reference only: verified `GetIGPUModeStatus` enum values, `SmartFanVersion` 8 / `ThermalModeState.Extreme` (`224`), `CapabilityID` table, `EnergyDrv` IOCTL `0x831020F8` buffer sizes, `SupportedPowerModes` (`0x00070000`), `CpuCurrentFanSpeed`/`GpuCurrentFanSpeed`, `FanFullSpeed` (`0x04020000`), `PowerModeFeature` / WMI mode-change listeners, and NVAPI hybrid dGPU sleep handling | https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit |
| **LenovoLegionToolkit** (`BartoszCichecki`) | `GPL-3.0` | Reference only: initial Stage 3 WMI & `EnergyDrv` identifier verification | https://github.com/BartoszCichecki/LenovoLegionToolkit |
| **LOQ Nova** (`earnest-s/LoqNova`) | `GPL-3.0` | Reference only: reviewed model support matrix and license | https://github.com/earnest-s/LoqNova |
| **Universal Device Toolkit** (`SSC-STUDIO/UniversalDeviceToolkit`) | `GPL-3.0` | Reference only: reviewed model support matrix and license | https://github.com/SSC-STUDIO/UniversalDeviceToolkit |
| **LibreHardwareMonitor** (`LibreHardwareMonitor/LibreHardwareMonitor`) | `MPL-2.0` | Upstream reference for `v0.9.6` release notes, PawnIO driver usage (`PawnIo.cs`, `IntelCpu.cs`), and HVCI compatibility notes | https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
