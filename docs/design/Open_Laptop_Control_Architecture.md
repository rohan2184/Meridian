# Open Laptop Control
## Open-source Lenovo Vantage alternative — project vision and technical architecture

**Document status:** Initial architecture proposal  
**Target device:** Lenovo LOQ  
**Target operating system:** Windows 11  
**Compatibility strategy:** Lenovo-first, expandable to other manufacturers  
**Functional ambition:** Full laptop management, monitoring, diagnostics, optimization and advanced hardware controls  
**Working project name:** Open Laptop Control

---

## 1. Executive summary

Open Laptop Control is a proposed fully open-source, self-hosted desktop application for managing, monitoring, diagnosing and optimizing laptops. Its first hardware target is the Lenovo LOQ family on Windows 11.

The long-term goal is to provide an integrated alternative to Lenovo Vantage and standalone laptop utilities. The application should expose as much of the laptop's real hardware capability as is safely and technically possible, while clearly identifying features that are unavailable on a particular model.

The project should be designed as a **manufacturer-independent platform with hardware-specific adapters**:

1. **Universal platform:** dashboard, telemetry, profiles, automation, diagnostics, update discovery, history and settings.
2. **Hardware integrations:** Lenovo-specific WMI/ACPI interfaces, supported embedded-controller operations, battery controls, thermal controls, GPU interfaces and other manufacturer-specific mechanisms.

The application must not assume that every Lenovo LOQ model supports the same features. Capabilities vary by machine type, motherboard, BIOS/firmware version, processor/GPU configuration and installed drivers.

### Core principles

- Open-source components and transparent licensing.
- Local-first operation; no cloud account required.
- No telemetry by default.
- Hardware capabilities are discovered rather than assumed.
- Unsupported controls are clearly identified.
- Privileged operations are isolated in a restricted Windows service.
- Firmware and embedded-controller operations are conservative, validated and model-specific.
- The UI and core application do not depend on Lenovo-specific APIs.
- Future manufacturer support should be added through adapters/plugins, not by rewriting the application.

---

## 2. Goals and scope

### 2.1 Main goals

- Provide a unified laptop dashboard.
- Monitor CPU, GPU, memory, storage, battery, temperatures, fans and power.
- Manage supported power and performance modes.
- Expose supported battery charging thresholds and conservation settings.
- Provide thermal and fan management where the hardware supports it.
- Show GPU and display information and supported graphics modes.
- Provide hardware diagnostics and health reports.
- Detect drivers and firmware versions and help users find safe updates.
- Automate profile changes based on power state, applications, temperature and other events.
- Build a plugin/adapter architecture for other Lenovo families and eventually other manufacturers.

### 2.2 Non-goals and boundaries

- Do not promise that every feature available in Lenovo Vantage can be controlled on every LOQ.
- Do not bypass firmware safeguards or disable thermal protections.
- Do not write undocumented EC registers merely to experiment.
- Do not silently flash BIOS or firmware.
- Do not execute arbitrary commands supplied by plugins.
- Do not require a cloud service for core functionality.
- Do not bundle proprietary drivers or firmware unless redistribution is explicitly permitted.

---

## 3. Feature map

Priority definitions:

- **P0:** Foundation required for a useful first release.
- **P1:** Deeper hardware integration and management.
- **P2:** Extended management and cross-device functionality.

| Module | Planned features | Priority |
|---|---|---:|
| System dashboard | CPU, GPU, RAM, storage, temperatures, power and battery overview | P0 |
| Hardware monitor | Sensors, clocks, utilization, fan RPM, voltage and power where exposed | P0 |
| Hardware discovery | Model, machine type, BIOS, devices, drivers and available capabilities | P0 |
| Performance manager | Quiet, Balanced, Performance and custom profiles where supported | P0 |
| Battery manager | Battery status, capacity, health estimates, cycles and supported charge limits | P0/P1 |
| Thermal manager | Temperature history, fan monitoring, thermal warnings and supported fan curves | P1 |
| GPU manager | GPU telemetry, hybrid/dGPU modes where firmware supports them | P1 |
| Display manager | Display information, refresh rate and supported brightness/display controls | P1 |
| Keyboard manager | Backlight and lighting controls where exposed | P1 |
| Diagnostics | Battery, CPU, GPU, RAM, SSD, fan and driver checks | P1 |
| Update manager | Driver/BIOS version detection and safe update guidance | P1 |
| Network manager | Wi-Fi/Ethernet adapter status and throughput | P2 |
| Automation engine | Automatic profile switching and configurable rules | P2 |
| Maintenance | Startup apps, cleanup and system maintenance helpers | P2 |
| Security center | TPM, Secure Boot and BitLocker status | P2 |
| Manufacturer expansion | Additional Lenovo families and other vendors | P2 |

### 3.1 Advanced features worth considering

- Live CPU package and per-core temperatures when sensors expose them.
- GPU hotspot and memory temperatures where available.
- CPU/GPU power consumption and clock monitoring.
- SSD/NVMe temperature and health information.
- Fan RPM and fan response monitoring.
- Custom fan curves on supported systems.
- Battery charging thresholds where firmware exposes them.
- Per-application performance profiles.
- Automatic AC/battery profile switching.
- Thermal throttling detection.
- Resource-heavy process identification.
- Historical charts and exportable diagnostics reports.
- Capability explanations: why a control is unavailable and what dependency is missing.

---

## 4. Existing open-source projects to investigate and reuse

The project should reuse mature libraries and study existing Lenovo implementations before building low-level hardware integrations.

### 4.1 Lenovo Legion Toolkit

- Repository: https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit
- Documentation: https://lenovolegiontoolkit-team.github.io/wiki/
- Primary value: Lenovo-specific Windows laptop integration.
- Areas to study: power modes, Fn+Q behavior, battery conservation/charging thresholds, GPU modes, fan behavior on supported devices, keyboard lighting, OSD and automation.
- Treat it as a reference implementation and investigate which components can legally and technically be reused.

### 4.2 LibreHardwareMonitor

- Repository: https://github.com/LibreHardwareMonitor/LibreHardwareMonitor
- Primary value: .NET hardware sensor monitoring.
- Areas to use or study: CPU/GPU temperatures, clocks, utilization, fan sensors, voltages, motherboard sensors and storage temperatures.
- Prefer its library/API over writing a complete sensor stack from scratch.
- Sensor availability depends on hardware, drivers, permissions and platform support.

### 4.3 LOQ Nova

- Repository to investigate: https://github.com/earnest-s/LoqNova
- Primary value: LOQ-oriented control utility and model-specific research.
- Review its current maintenance status, supported models, implementation details and license before relying on it.
- Use it as a source of clues for LOQ-specific functionality, not as proof that all LOQ generations behave identically.

### 4.4 Universal Device Toolkit

- Repository to investigate: https://github.com/SSC-STUDIO/UniversalDeviceToolkit
- Primary value: Lenovo laptop control ecosystem and related hardware integrations.
- Review project status, lineage, supported devices and license before adopting code.

### 4.5 Other useful projects and technologies

| Project/technology | Potential use | Link |
|---|---|---|
| PresentMon | Gaming performance and frame-time analysis | https://github.com/microsoft/PresentMon |
| Glances | System-monitoring concepts and metrics | https://github.com/nicolargo/glances |
| Windows Driver Samples | Learning Windows driver and device interfaces | https://github.com/microsoft/Windows-driver-samples |
| NVIDIA NVAPI | Supported NVIDIA GPU information and controls, subject to SDK terms | https://developer.nvidia.com/nvapi |
| Windows Management Instrumentation | Windows management and device information | https://learn.microsoft.com/windows/win32/wmisdk/wmi-start-page |
| Windows power management | Power state and power configuration integration | https://learn.microsoft.com/windows-hardware/design/device-experiences/power-management |

**Important:** Verify repository availability, maintenance, exact license, dependency versions and redistribution terms at implementation time. A project's existence does not automatically mean all of its dependencies or bundled components are permissively licensed.

---

## 5. Recommended technology stack

The first implementation should be Windows-focused and use the .NET ecosystem to reduce friction when studying and reusing existing Lenovo tooling.

| Layer | Recommendation | Reason |
|---|---|---|
| Desktop UI | Avalonia UI | Cross-platform .NET desktop UI; Windows first, Linux possible later |
| Main language | C# | Strong .NET ecosystem and compatibility with Lenovo-related projects |
| Runtime | .NET 10 LTS | Current long-term-support .NET line at the time of this proposal; confirm support lifecycle before release |
| Hardware engine | C#/.NET | Reuse .NET sensor libraries and existing implementations |
| Native integration | C++ and P/Invoke where needed | Windows APIs and low-level native interfaces |
| Background service | .NET Worker Service / Windows Service | Isolated privileged hardware operations |
| IPC | Windows Named Pipes | Local communication between UI and service |
| Database | SQLite | Local settings, profiles and history |
| Logging | Serilog | Structured logs and diagnostic traces |
| Charts | LiveCharts2 or another maintained Avalonia-compatible chart library | Live telemetry and history charts |
| Tests | xUnit | Unit and integration testing |
| Packaging | MSIX or signed installer, selected later | Windows installation and update experience |

### Why not begin with Electron or a multi-language UI stack?

A C#-first implementation keeps the UI, core logic, Windows integration and existing .NET hardware libraries in one ecosystem. Rust can still be introduced for isolated components if a measurable performance or safety benefit justifies the additional boundary.

---

## 6. High-level architecture

The architecture should be a **modular monolith initially**, with clean internal boundaries. Avoid premature microservices.

```text
                 ┌─────────────────────────────┐
                 │       Desktop UI            │
                 │       Avalonia              │
                 │ Dashboard / Settings        │
                 │ Graphs / Profiles / Reports │
                 └──────────────┬──────────────┘
                                │
                     Authenticated local IPC
                         Windows Named Pipes
                                │
                 ┌──────────────▼──────────────┐
                 │    Hardware Broker Service  │
                 │  Restricted privileged ops  │
                 └──────────────┬──────────────┘
                                │
                 ┌──────────────▼──────────────┐
                 │      Application Core       │
                 │ Profiles / Automation       │
                 │ Telemetry / Diagnostics     │
                 │ Capability Registry         │
                 │ Plugin Manager / Updates    │
                 └──────────────┬──────────────┘
                                │
                 ┌──────────────▼──────────────┐
                 │ Hardware Abstraction Layer  │
                 │ Lenovo / Intel / AMD /      │
                 │ NVIDIA / Generic Windows    │
                 └──────────────┬──────────────┘
                                │
                 ┌──────────────▼──────────────┐
                 │ Windows & Vendor Interfaces │
                 │ WMI / ACPI / EC / DXGI /    │
                 │ Battery / Storage / GPU APIs│
                 └──────────────┬──────────────┘
                                │
                 ┌──────────────▼──────────────┐
                 │ Physical laptop hardware    │
                 │ CPU / GPU / Battery / Fans  │
                 │ SSD / Display / Keyboard    │
                 └─────────────────────────────┘
```

### 6.1 Architectural layers

**Desktop UI**
- Displays state and user controls.
- Does not access privileged hardware interfaces directly.
- Communicates with the local service through a defined IPC contract.

**Application Core**
- Owns profiles, automation, telemetry routing, diagnostics, notifications and capability discovery.
- Contains business logic independent of Lenovo.

**Hardware Abstraction Layer (HAL)**
- Defines standard interfaces for common capabilities.
- Routes requests to vendor-specific adapters.
- Reports unsupported, unavailable, blocked and failed operations explicitly.

**Vendor adapters**
- Lenovo adapter for LOQ and other Lenovo families.
- Intel and AMD providers for CPU/platform telemetry where appropriate.
- NVIDIA provider for NVIDIA GPU telemetry and supported operations.
- Generic Windows provider for common OS functionality.
- Future adapters for ASUS, HP, Dell and other manufacturers.

**Hardware Broker Service**
- Runs with only the privileges needed for supported operations.
- Validates requests and enforces an allowlist.
- Performs hardware operations and returns structured results.

---

## 7. Hardware abstraction and plugin design

The UI should not know how a particular vendor implements a capability.

For example, the application can define a common battery interface:

```csharp
public interface IBatteryController
{
    Task<BatteryStatus> GetStatusAsync(
        CancellationToken cancellationToken);

    Task<CapabilityResult<ChargeThresholds>>
        GetChargeThresholdsAsync(
            CancellationToken cancellationToken);

    Task<OperationResult> SetChargeThresholdsAsync(
        int startPercent,
        int stopPercent,
        CancellationToken cancellationToken);
}
```

The Lenovo adapter may implement this using a supported Lenovo firmware interface. Another manufacturer may use a different method. A device without support returns `NotSupported`.

### 7.1 Capability model

Every discovered device should publish capabilities, not just a model name.

Example:

```json
{
  "device": {
    "manufacturer": "Lenovo",
    "family": "LOQ",
    "model": "Discovered model identifier",
    "biosVersion": "Discovered BIOS version"
  },
  "capabilities": {
    "cpuTelemetry": "Supported",
    "gpuTelemetry": "Supported",
    "batteryHealth": "Supported",
    "chargeThresholdControl": "Unknown",
    "performanceModeControl": "Unknown",
    "fanRpmMonitoring": "Unknown",
    "fanSpeedControl": "Unknown",
    "gpuModeSwitching": "Unknown",
    "keyboardBacklightControl": "Unknown"
  }
}
```

The values above are illustrative, not a claim about a particular LOQ model. Use states such as:

- `Supported`
- `NotSupported`
- `Unknown`
- `Blocked`
- `RequiresDriver`
- `RequiresReboot`
- `TemporarilyUnavailable`
- `Error`

Do not show a control as functional until the adapter has verified the capability.

### 7.2 Plugin contract

A vendor plugin should provide:

- Manufacturer and supported model identifiers.
- Hardware discovery logic.
- Capability declarations.
- Telemetry providers.
- Control providers.
- Dependency checks.
- Version and compatibility metadata.
- Structured error reporting.
- Tests and safety constraints.

For the first release, compile adapters into the application or load only trusted, signed plugins. Avoid unrestricted third-party plugin execution in a privileged service.

---

## 8. Lenovo LOQ hardware integration research

This is the highest-risk and most model-dependent engineering area.

The first task is to discover the exact LOQ machine type, BIOS version, CPU and GPU. Lenovo LOQ models differ across generations and configurations.

### 8.1 Hardware discovery

Collect at startup:

- Manufacturer and product model.
- Lenovo machine type/model identifier where available.
- BIOS version and release date.
- CPU model and architecture.
- GPU models.
- Battery and power-source information.
- Installed Lenovo drivers and relevant software components.
- Available WMI namespaces/classes.
- Relevant ACPI device/interface information.
- Sensor inventory.
- Available hardware capabilities.

Useful Windows discovery mechanisms include:

| Interface | Potential information |
|---|---|
| SMBIOS | Manufacturer, model and firmware identity |
| WMI/CIM | System, processor, BIOS and device information |
| Windows battery interfaces | Battery status and power information |
| ACPI | Firmware-exposed device and control interfaces |
| SetupAPI | Device and driver enumeration |
| DXGI | GPU and display adapter information |
| Storage APIs | Storage device and health information |
| NVIDIA APIs | NVIDIA GPU telemetry and supported controls |

Do not rely only on `Win32_Battery` for detailed battery data. Use the Windows battery interfaces and vendor-specific interfaces where available.

### 8.2 Lenovo-specific interfaces to investigate

| Interface | Potential role | Research notes |
|---|---|---|
| Lenovo WMI | Firmware settings and platform controls on supported models | Discover namespaces/classes and validate per machine type |
| Lenovo ACPI | Firmware-to-OS communication | Inspect exposed devices and methods; do not assume uniformity |
| Lenovo power-management components | Battery and power features | Identify exact driver/software dependency |
| Embedded Controller (EC) | Low-level platform and fan behavior | Treat as high risk; use only validated, model-specific operations |
| Lenovo hotkey interfaces | Fn+Q and special-key behavior | Determine whether OS or firmware owns each action |
| NVIDIA APIs | NVIDIA GPU telemetry and supported controls | Follow the applicable SDK/license terms |
| Windows power APIs | OS power plans and power-state integration | Separate Windows power settings from Lenovo firmware modes |

**Important distinctions:**
- WMI is a Windows management interface.
- ACPI is a firmware-defined interface between the OS and platform.
- The embedded controller is a low-level controller used for platform functions.
- These interfaces are related but are not interchangeable.

### 8.3 Performance modes

Investigate supported Quiet, Balanced and Performance mode switching.

Implementation approach:
1. Discover the relevant Lenovo interface on the exact machine.
2. Read the current state.
3. Validate available modes.
4. Change the mode through a known supported interface.
5. Read back the state to confirm the change.
6. Handle reboot-required or unavailable states.
7. Log the operation.

Do not assume a mode name maps to the same behavior across all LOQ generations.

### 8.4 Battery management

Planned features:
- Current charge percentage.
- Design capacity.
- Full-charge capacity.
- Voltage/current/rate where exposed.
- Cycle count where exposed.
- Battery health estimate.
- Charging state and power source.
- Supported conservation mode or charge thresholds.

Battery health estimate:

\[
\text{Estimated Battery Health (\%)} =
\frac{\text{Full Charge Capacity}}
{\text{Design Capacity}} \times 100
\]

Example: 54,000 mWh full-charge capacity divided by 60,000 mWh design capacity gives an estimated 90% health.

This is an estimate based on reported capacity, not a complete battery diagnostic.

Some Lenovo gaming laptops expose a fixed conservation threshold rather than arbitrary user-defined charge limits. The UI must reflect what firmware actually supports.

### 8.5 Thermal and fan management

Planned features:
- CPU/GPU temperature monitoring.
- Fan RPM monitoring where exposed.
- Thermal history.
- Supported fan profiles.
- Custom fan curves only on verified hardware.
- Thermal warning thresholds.
- Thermal throttling detection.

Safety rules:
- Never send unverified EC writes.
- Never exceed validated hardware limits.
- Preserve firmware thermal protections.
- Restore safe/default behavior when possible after service failure or exit.
- Treat fan RPM telemetry and fan control as separate capabilities.
- Provide a recovery path if a control operation fails.

### 8.6 GPU management

Planned features:
- GPU model, utilization, clocks, temperature and VRAM.
- GPU power telemetry where available.
- Hybrid graphics/dGPU modes where firmware supports them.
- GPU activity and application usage.
- External display detection.

Some graphics-mode changes may require a reboot or firmware-level transition. Do not promise a live switch unless the device supports it.

### 8.7 Display and keyboard

Display:
- Identify internal and external displays.
- Read supported refresh rates and resolutions.
- Read/change brightness through supported Windows interfaces.
- Expose color/display settings only when an appropriate API exists.

Keyboard:
- Detect backlight capability.
- Expose supported brightness levels.
- Support lighting effects only when a documented/validated interface exists.
- Do not assume RGB support from the presence of a keyboard backlight.

---

## 9. Detailed module design

### 9.1 Hardware Monitor

Initial metrics:

| Component | Metrics |
|---|---|
| CPU | Temperature, utilization, clock, package power where exposed |
| GPU | Temperature, utilization, clock, VRAM, power where exposed |
| RAM | Used, available and committed memory |
| Battery | Charge, health estimate, cycles, voltage/current where exposed |
| SSD/NVMe | Temperature, health and read/write activity |
| Fans | RPM and status where exposed |
| Network | Throughput, adapter state and link information |

Use LibreHardwareMonitor initially, supplemented by Windows and vendor-specific providers when a sensor is missing.

### 9.2 Performance Manager

Provide built-in profiles:
- Quiet
- Balanced
- Performance
- Gaming
- Battery Saver
- Custom

Profiles should contain only settings supported by the detected hardware.

Illustrative profile:

```json
{
  "name": "Gaming",
  "powerMode": "Performance",
  "gpuMode": "Dedicated",
  "fanProfile": "Aggressive",
  "batteryMode": "Conservation",
  "trigger": {
    "acPower": true
  }
}
```

The profile format is an example. Actual settings and valid values must come from the capability registry.

### 9.3 Thermal Manager

Features:
- Live CPU/GPU temperature graph.
- Temperature history.
- Fan RPM graph.
- Supported fan curve editor.
- Thermal thresholds and alerts.
- Thermal throttling indicators.

Fan-curve safety:
- Enforce validated minimum and maximum values.
- Preserve firmware thermal safeguards.
- Avoid disabling automatic firmware control unless a verified manual mode exists.
- Provide a safe reset/recovery action.
- Test on the exact machine before release.

### 9.4 Battery Manager

Track:
- Design capacity.
- Full-charge capacity.
- Current charge.
- Estimated degradation.
- Cycle count, if available.
- Charging/discharging rate, if available.
- AC/battery state.
- Supported charge thresholds.

Store periodic readings so users can see trends over time.

### 9.5 Diagnostics Engine

| Diagnostic | Scope |
|---|---|
| Battery | Capacity, charging state and reported battery errors |
| CPU | Load, stability indicators and thermal throttling |
| GPU | Utilization, temperature and driver errors |
| RAM | Windows Memory Diagnostic integration or user-guided test |
| SSD | SMART/health status and temperature |
| Fan | Reported RPM and response to supported changes |
| Driver | Missing, problematic or older driver detection |
| Firmware | BIOS version and update availability |

Do not run intensive stress tests automatically in the background. Require explicit user initiation and show expected load, duration and temperature considerations.

### 9.6 Automation Engine

Example rules:

```text
WHEN charger is connected:
    Apply Performance profile

WHEN charger is disconnected:
    Apply Battery profile

WHEN temperature exceeds configured threshold:
    Show thermal warning

WHEN a configured game starts:
    Apply Gaming profile

WHEN system becomes idle:
    Reduce telemetry sampling frequency
```

The rule engine should support:
- Conditions and actions.
- Priorities.
- Cooldowns.
- Conflict resolution.
- User confirmation for sensitive actions.
- Audit history.
- Enable/disable controls.

### 9.7 Update Manager

Separate update discovery from update installation.

Features:
- Detect installed driver versions.
- Identify device hardware IDs.
- Show current BIOS version.
- Link to official vendor update pages/packages.
- Verify package signatures and authenticity.
- Check power/battery prerequisites.
- Require explicit confirmation for firmware installation.
- Never silently flash BIOS.

Initially, prefer official Lenovo update sources and user-guided installation over building a custom firmware flasher.

---

## 10. Telemetry pipeline

The UI should not poll every hardware source independently. Use a central telemetry pipeline.

```text
Hardware Providers
  ├── LibreHardwareMonitor
  ├── Windows APIs
  ├── Lenovo Adapter
  ├── NVIDIA Provider
  └── Storage Provider
          |
          v
Telemetry Normalizer
  ├── Standard units
  ├── Sensor identity
  ├── Timestamps
  ├── Source metadata
  └── Quality/status
          |
          v
Telemetry Event Stream
  ├── Live Dashboard
  ├── History Store
  ├── Automation Engine
  └── Notifications
```

### 10.1 Initial sampling intervals

These are suggested starting values, not hardware requirements:

| Data | Initial interval |
|---|---:|
| CPU/GPU utilization | 1 second |
| Temperatures | 1–2 seconds |
| Fan RPM | 2 seconds |
| Battery information | 5–10 seconds |
| SSD health | 30–60 seconds |
| Hardware discovery | Startup and device-change events |

Make intervals configurable. Reduce sampling when the application is minimized or the system is idle, while preserving user-selected monitoring behavior.

### 10.2 Sensor data model

A normalized sensor record could contain:

```json
{
  "sensorId": "cpu.package.temperature",
  "displayName": "CPU Package Temperature",
  "category": "Temperature",
  "value": 62.5,
  "unit": "C",
  "timestampUtc": "2026-01-01T12:00:00Z",
  "source": "LibreHardwareMonitor",
  "status": "Available"
}
```

This is an illustrative schema. Use stable sensor IDs and preserve source metadata.

---

## 11. Security and hardware safety

The application will eventually have privileged hardware operations. Security must be designed from the start.

### 11.1 Separate user application and privileged service

**User process — no administrator privileges**
- UI and dashboard.
- User preferences.
- Graphs and reports.
- Profile editing.
- Non-privileged monitoring.

**Hardware Broker Windows Service — restricted privileges**
- Validated hardware commands.
- Firmware interface access where required.
- Battery controls.
- Fan controls.
- Hardware configuration.

Communicate through authenticated and access-controlled local IPC.

### 11.2 Security requirements

1. Never allow arbitrary WMI queries or EC writes from the UI.
2. Use an allowlist of validated hardware commands.
3. Authenticate and authorize IPC clients.
4. Validate all numeric values and command parameters.
5. Maintain an audit log for privileged operations.
6. Do not expose arbitrary command execution through plugins.
7. Provide rollback or safe recovery for configurable settings.
8. Never disable manufacturer thermal protections.
9. Verify firmware package signatures and authenticity.
10. Keep hardware access disabled when compatibility is uncertain.
11. Use least-privilege service permissions.
12. Handle service crashes and interrupted operations safely.
13. Avoid storing secrets; the core application should not need user credentials.
14. Make logs useful without collecting unnecessary personal information.

An unsupported or failed operation must return an explicit result. The application must never display success merely because a command was sent.

---

## 12. Proposed repository structure

```text
OpenLaptopControl/
│
├── src/
│   ├── Desktop/
│   │   ├── Views/
│   │   ├── ViewModels/
│   │   ├── Components/
│   │   ├── Themes/
│   │   └── Navigation/
│   │
│   ├── Application/
│   │   ├── Dashboard/
│   │   ├── Profiles/
│   │   ├── Automation/
│   │   ├── Notifications/
│   │   ├── Diagnostics/
│   │   └── Updates/
│   │
│   ├── Core/
│   │   ├── Hardware/
│   │   ├── Capabilities/
│   │   ├── Telemetry/
│   │   ├── Commands/
│   │   ├── Events/
│   │   └── Interfaces/
│   │
│   ├── Hardware/
│   │   ├── Lenovo/
│   │   │   ├── Detection/
│   │   │   ├── WMI/
│   │   │   ├── ACPI/
│   │   │   ├── Battery/
│   │   │   ├── Thermal/
│   │   │   ├── GPU/
│   │   │   ├── Keyboard/
│   │   │   └── Power/
│   │   ├── Intel/
│   │   ├── AMD/
│   │   ├── NVIDIA/
│   │   └── Generic/
│   │
│   ├── Infrastructure/
│   │   ├── Database/
│   │   ├── Logging/
│   │   ├── IPC/
│   │   ├── Windows/
│   │   └── Security/
│   │
│   └── Service/
│       ├── HardwareBroker/
│       ├── Monitoring/
│       └── CommandValidation/
│
├── plugins/
│   ├── lenovo-loq/
│   ├── lenovo-legion/
│   ├── lenovo-thinkpad/
│   └── generic-windows/
│
├── tests/
│   ├── UnitTests/
│   ├── IntegrationTests/
│   ├── HardwareSimulation/
│   └── CompatibilityTests/
│
├── docs/
│   ├── Architecture/
│   ├── HardwareResearch/
│   ├── API/
│   └── SupportedDevices/
│
├── packaging/
├── scripts/
├── LICENSE
├── THIRD-PARTY-NOTICES.md
├── SECURITY.md
└── README.md
```

The directory structure is a proposal and can be adjusted once the solution/project boundaries are defined.

---

## 13. Proposed application navigation and UI

Use a modern desktop interface with a dark-first theme and optional light mode. Keep the navigation consistent and make unavailable features discoverable without presenting them as functional controls.

Suggested sidebar:

1. Dashboard
2. Hardware Monitor
3. Performance
4. Battery
5. Thermal
6. GPU & Display
7. Keyboard
8. Diagnostics
9. Updates
10. Automation
11. Settings

### 13.1 Dashboard

Show:
- Device identity and model.
- Current power source.
- Active performance profile.
- CPU/GPU utilization and temperatures.
- RAM usage.
- Battery charge and health estimate.
- Storage temperature/health where available.
- Fan RPM where available.
- Recent warnings and events.

### 13.2 Hardware Monitor

Provide:
- Sensor list with current values.
- Historical graphs.
- Sensor grouping by component.
- Source and availability indicators.
- Configurable refresh intervals.
- Exportable sensor logs.

### 13.3 Performance

Provide:
- Supported Lenovo power modes.
- Windows power mode information.
- Custom profiles.
- AC/battery profile association.
- Read-back confirmation after a mode change.

### 13.4 Battery

Provide:
- Charge level.
- Design and full-charge capacity.
- Estimated health.
- Cycle count if available.
- Charging state.
- Supported conservation/charge-threshold controls.

### 13.5 Thermal

Provide:
- CPU/GPU temperatures.
- Fan RPM.
- Thermal history.
- Supported thermal modes.
- Custom fan curve UI only when verified.

### 13.6 Settings

Provide:
- Startup behavior.
- Monitoring intervals.
- Theme.
- Notifications.
- Service status.
- Plugin and hardware capability information.
- Privacy and logging controls.
- Export diagnostics.

---

## 14. Licensing and open-source strategy

The project should be open source, but third-party license obligations must be reviewed carefully.

| Component | License to verify |
|---|---|
| Lenovo Legion Toolkit | GPL-3.0 |
| LibreHardwareMonitor | MPL-2.0 |
| Avalonia | MIT |
| .NET | MIT |
| SQLite | Public domain |
| LiveCharts2 | MIT |
| Serilog | Apache-2.0 |

### Recommendations

- Consider GPL-3.0 for the main project if substantial GPL-licensed Lenovo Toolkit code is incorporated into a distributed combined work.
- Do not assume that using a library automatically imposes the same license on the entire application; assess linking, modification, distribution and license-specific requirements.
- Keep third-party license notices.
- Maintain a software bill of materials (SBOM).
- Review all transitive dependencies.
- Publish build scripts and release instructions.
- Avoid proprietary cloud dependencies for core features.
- Make telemetry opt-in or omit it.
- Do not redistribute Lenovo firmware, drivers or proprietary SDKs unless their terms permit it.

The final license decision should be made after the dependency and code-reuse plan is known.

---

## 15. Development roadmap

### Phase 1 — Foundation

Tasks:
- Create the Avalonia desktop solution.
- Establish project boundaries and coding conventions.
- Implement device discovery.
- Integrate LibreHardwareMonitor.
- Build the first dashboard.
- Add sensor graphs.
- Add SQLite settings/history.
- Add structured logging.
- Define the hardware capability registry.

**Deliverable:** A working Windows 11 laptop monitoring application.

### Phase 2 — Lenovo integration

Tasks:
- Study Lenovo Legion Toolkit implementation and documentation.
- Research LOQ-specific WMI/ACPI interfaces.
- Identify driver/software dependencies.
- Implement model and BIOS detection.
- Implement supported performance mode switching.
- Implement supported battery functionality.
- Detect available GPU modes.
- Add read-back verification.

**Deliverable:** A Lenovo LOQ control application with verified supported features.

### Phase 3 — Advanced hardware controls

Tasks:
- Investigate fan monitoring and control interfaces.
- Implement validated fan control only where supported.
- Add GPU telemetry.
- Add keyboard backlight controls where exposed.
- Add thermal profiles.
- Test recovery and service-failure behavior.

**Deliverable:** Advanced hardware management on explicitly supported models.

### Phase 4 — Diagnostics and maintenance

Tasks:
- Battery health reporting.
- CPU/GPU diagnostics.
- SSD health.
- RAM diagnostic integration.
- Fan status checks.
- Driver detection.
- BIOS version and update discovery.

**Deliverable:** Laptop health and maintenance center.

### Phase 5 — Automation

Tasks:
- Automatic AC/battery profile switching.
- Application-based profiles.
- Temperature alerts.
- Idle behavior.
- Rule priorities and conflict resolution.
- Notifications and event history.

**Deliverable:** Configurable laptop automation.

### Phase 6 — Universal expansion

Tasks:
- Add other Lenovo families.
- Stabilize the manufacturer plugin contract.
- Add generic Windows support.
- Investigate ASUS, HP and Dell integrations.
- Evaluate Linux hardware providers and UI portability.

**Deliverable:** A multi-manufacturer laptop management platform.

---

## 16. Testing strategy

Hardware-control software needs more than ordinary UI tests.

### 16.1 Test categories

**Unit tests**
- Capability detection logic.
- Profile validation.
- Automation rules.
- Command validation.
- Telemetry normalization.
- Battery health calculations.

**Integration tests**
- WMI discovery.
- Windows battery interfaces.
- IPC authorization.
- Database migrations.
- Provider lifecycle and error handling.

**Hardware simulation**
- Mock sensor providers.
- Simulated missing sensors.
- Unsupported capabilities.
- Device/BIOS combinations.
- Failed or delayed hardware responses.

**Physical-device tests**
- Verify each control on the exact supported model.
- Confirm state changes by reading state back.
- Test reboot-required behavior.
- Test service termination and restart.
- Test suspend/resume and AC/battery transitions.
- Test recovery after failed operations.

### 16.2 Compatibility matrix

Maintain a public table for every tested machine type:

| Machine type | BIOS | Feature | Status | Notes |
|---|---|---|---|---|
| To be identified | To be identified | CPU telemetry | Not tested | Awaiting hardware research |
| To be identified | To be identified | Battery threshold | Not tested | Awaiting hardware research |
| To be identified | To be identified | Performance modes | Not tested | Awaiting hardware research |
| To be identified | To be identified | Fan monitoring | Not tested | Awaiting hardware research |
| To be identified | To be identified | Fan control | Not tested | Awaiting hardware research |
| To be identified | To be identified | GPU mode switching | Not tested | Awaiting hardware research |

Never convert an untested feature into a supported claim.

---

## 17. Immediate next step: identify the exact Lenovo LOQ

The exact model is required before writing model-specific hardware code.

Run these commands in PowerShell:

```powershell
Get-CimInstance Win32_ComputerSystem |
    Select-Object Manufacturer, Model

Get-CimInstance Win32_BIOS |
    Select-Object SMBIOSBIOSVersion, ReleaseDate

Get-CimInstance Win32_Processor |
    Select-Object Name

Get-CimInstance Win32_VideoController |
    Select-Object Name
```

Alternatively:
1. Press `Win + R`.
2. Enter `msinfo32`.
3. Check **System Model**, **System SKU** and **BIOS Version/Date**.

Record the following:

| Required information | Value |
|---|---|
| LOQ model / machine type | Not yet provided |
| CPU | Not yet provided |
| GPU | Not yet provided |
| BIOS version | Not yet provided |
| Windows version/build | Windows 11; exact build not yet provided |

Once identified, prepare a model-specific hardware compatibility matrix showing:
- What can be read.
- What can be controlled.
- Which interfaces are involved.
- Which Lenovo drivers or services are required.
- Which operations require a reboot.
- Which features are unsupported or still need research.
- Which operations are considered too risky to implement.

---

## 18. Initial project decisions

| Decision | Current proposal |
|---|---|
| Project name | Open Laptop Control |
| First device family | Lenovo LOQ |
| Operating system | Windows 11 |
| Expansion strategy | Lenovo first, then other manufacturers |
| Main language | C# |
| Framework | .NET 10 LTS |
| UI | Avalonia |
| Database | SQLite |
| Architecture | Modular monolith initially |
| Hardware integration | Hardware abstraction layer and vendor adapters |
| Privileged operations | Separate restricted Windows service |
| IPC | Authenticated Windows Named Pipes |
| Monitoring library | LibreHardwareMonitor |
| Initial Lenovo reference | Lenovo Legion Toolkit |
| Source license | To be finalized after dependency/license review; GPL-3.0 is a candidate |
| Telemetry | Disabled by default |
| Cloud dependency | None required for core functionality |

---

## 19. Project success criteria

The first meaningful release should meet these criteria:

1. Correctly identify the tested Lenovo LOQ model and BIOS.
2. Show reliable CPU, GPU, memory, storage and battery information.
3. Display sensor availability and source information.
4. Provide a stable dashboard without requiring administrator privileges.
5. Implement at least one verified Lenovo-specific control with read-back confirmation.
6. Clearly explain unsupported features.
7. Keep privileged operations isolated and validated.
8. Recover safely from service restarts and failed commands.
9. Store settings and optional history locally.
10. Include tests, documentation, license notices and a published hardware compatibility matrix.

The long-term success criterion is not merely matching the Lenovo Vantage feature list. It is providing a transparent, extensible platform that exposes supported hardware capabilities, explains limitations and allows safe user control.

---

## 20. Reference links

### Lenovo and laptop control
- Lenovo Legion Toolkit: https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit
- Lenovo Legion Toolkit documentation: https://lenovolegiontoolkit-team.github.io/wiki/
- LOQ Nova: https://github.com/earnest-s/LoqNova
- Universal Device Toolkit: https://github.com/SSC-STUDIO/UniversalDeviceToolkit

### Hardware monitoring and Windows development
- LibreHardwareMonitor: https://github.com/LibreHardwareMonitor/LibreHardwareMonitor
- PresentMon: https://github.com/microsoft/PresentMon
- Glances: https://github.com/nicolargo/glances
- Windows Driver Samples: https://github.com/microsoft/Windows-driver-samples
- WMI documentation: https://learn.microsoft.com/windows/win32/wmisdk/wmi-start-page
- Windows power management: https://learn.microsoft.com/windows-hardware/design/device-experiences/power-management
- NVIDIA developer resources: https://developer.nvidia.com/

### Application framework
- Avalonia: https://avaloniaui.net/
- .NET: https://dotnet.microsoft.com/
- SQLite: https://www.sqlite.org/
- LiveCharts2: https://github.com/beto-rodriguez/LiveCharts2
- Serilog: https://serilog.net/
- xUnit: https://xunit.net/

---

**Document note:** This is an initial architecture and research plan, not a verified hardware compatibility report. Repository status, project licenses, current framework support and Lenovo LOQ feature availability must be checked before implementation. No specific LOQ model or BIOS version has yet been supplied, so model-dependent controls remain unverified.
