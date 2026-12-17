# Meridian — product plan

## Purpose and scope

Help a laptop owner answer three questions locally. What is using power? Is the system running hot? Which settings can I safely change on this machine?

Target Windows 11 on the Lenovo LOQ 15IRX10, machine type 83JE, first. The reference BIOS is R3CN44WW. Treat other firmware revisions as unverified until tested. The first release should work offline without accounts, cloud telemetry or a subscription. Fleet administration, remote control, automatic BIOS flashing, raw embedded-controller writes and thermal protection overrides are outside scope.

## Current baseline

The solution includes an Avalonia desktop, hardware broker, sensor adapters, capability reporting, power-mode controls, WMI event watchers and a battery conservation toggle. The [Stage 9 review](STAGE9.md) summarizes verified changes and event delivery on the reference device.

## Feature inventory and priorities

The tables describe the target experience. Existing features still need to meet the release criteria.

### First release

| Area | User-facing requirements |
| --- | --- |
| Setup and compatibility | Identify model, BIOS, OS, CPU, GPUs and available providers. Explain unsupported features, missing drivers, broker disconnection and permission limits. |
| Dashboard | Show CPU/GPU load, temperatures, RAM, storage, fan RPM, AC state, charge and active mode. Show sensor source, units and last update. Mark missing and stale samples explicitly. |
| Hardware monitor | Inspect clocks, utilization, voltage and power where available. Plot recent values, pause sampling, reset extrema and export selected readings. |
| Performance | Show current mode and supported choices. Offer Quiet, Balance and Performance only when verified. Explain AC requirements. Refresh after Fn+Q, resume or external changes. |
| Battery | Show capacity, estimated health, cycles, charge rate and runtime when exposed. Explain the firmware-controlled conservation band of roughly 75–80%. Show cooldown and confirm the observed state. |
| Control feedback | Display requested and observed values, pending changes and recovery instructions. Prevent duplicate submissions. Refresh after timeouts before permitting another change. |
| Settings and support | Provide temperature units, theme, keyboard navigation, scaling, polling preferences, log retention and a preview of redacted diagnostics. |

### Follow-up releases

| Area | Planned features and constraints |
| --- | --- |
| Thermals | Temperature history, sustained heat warnings, fan trends and cooling diagnostics. Gate custom fan curves behind model-specific validation and restoration tests. |
| Profiles | Save named combinations of verified settings. Preview changes, detect conflicts and restore prior values after partial failure. |
| Graphics | Show active GPU, VRAM and hybrid state. Explain restart requirements before any verified GPU switch. |
| Display and input | Identify panels, supported refresh rates, brightness, keyboard backlight zones, Fn lock and touchpad state. Expose controls individually as support is proven. |
| Battery care | Capacity trends, wear reports, charging reminders and conflict checks for rapid charging. Offer custom limits only on compatible firmware. |
| Diagnostics | Guided CPU, GPU, memory, SSD health, battery, fan and driver checks. Distinguish failed checks from unavailable data. |
| Updates | Compare installed app, driver and BIOS versions with trusted releases. Show release notes and direct users to vendor instructions. |
| Automation | Trigger profiles on AC changes, app launch, schedule or battery level. Include dry runs, precedence, cooldowns, manual override and a global pause. |
| Network and system | Adapter status, throughput, storage pressure, startup app review and read-only TPM, Secure Boot and BitLocker status. |
| Expansion | Add vendor adapters, per-model compatibility records, localization and optional tray shortcuts after the reference model is stable. |

## Technology and boundaries

| Component | Current implementation | Direction |
| --- | --- | --- |
| Desktop | C#/.NET 10, Avalonia 12, AXAML and view models | Keep the UI unelevated and responsive during broker failures. |
| Core and Service | Shared models, named pipes, .NET Hosting, Windows service integration and Serilog file logging | Validate caller permissions and command arguments at the broker. Audit changes and limit log retention. |
| Hardware | LibreHardwareMonitor, Windows performance counters, System.Management/WMI and Lenovo EnergyDrv | Isolate each provider. Prefer read-only discovery and require fresh read-back for writes. |
| Data | In-memory samples and local logs | Introduce SQLite for persistent history and profiles when needed. Provide retention and deletion controls. |
| Quality | xUnit, Microsoft.NET.Test.Sdk and Coverlet | Run deterministic tests in Windows CI. Keep physical device validation separate. |

## Delivery sequence

1. **Stage 9 reviewed.** Follow the [roadmap](ROADMAP.md) for outstanding fixes and release gates.
2. **Stabilize the dashboard.** Test cold start, AC removal, suspend/resume, lost broker, denied access and missing sensors. Record idle CPU and memory use with monitoring enabled and disabled.
3. **Prepare a preview.** Validate install, broker permissions, upgrade and uninstall on a clean Windows machine. Check keyboard access, scaling, diagnostic redaction and recovery after interrupted writes.
4. **Expand by evidence.** Prioritize read-only diagnostics and history. Enable each additional write only after testing supported and unsupported conditions, read-back and rollback on the exact model.

For every release, record the device and firmware tested, automated results, known limitations and manual recovery steps. A missing sensor must never display as a healthy zero. A command succeeds only when the observed value matches the request.
