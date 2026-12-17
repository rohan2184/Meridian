# Compatibility Matrix — Lenovo LOQ 15IRX10 (`83JE`) / BIOS `R3CN44WW`

**Device:** `LENOVO_MT_83JE_BU_idea_FM_LOQ 15IRX10`  
**BIOS:** `R3CN44WW` (2025-01-15)  
**OS:** Windows 11 Build `26300` (`10.0.26300.0`)

States reflect only verified evidence to date; untested items are marked **Not tested**.

| Feature | Status | Evidence file |
|---|---|---|
| Hardware identity / BIOS (`Win32_*`) | Supported | `OLC_AGENT_CONTEXT.md` (Section 2, Stage 1) |
| Lenovo WMI namespace (`root\WMI` `LENOVO_*`, 46 classes) | Supported | `OLC_AGENT_CONTEXT.md` (Section 2, Stage 1) |
| CPU load telemetry (LHM `0.9.6`, 26 sensors) | Supported (non-elevated) | `STAGE3_PROBE_REPORT.md` (Section 1 & 3) |
| CPU package/core temps & clocks (LHM `0.9.6`) | `null` (non-elevated & elevated; Q6 partially verified: zero PawnIO drivers and zero `CodeIntegrity` blocks; missing PawnIO attribution and whether HVCI would block PawnIO are source-derived, `UNVERIFIED` by experiment) | `STAGE3_PROBE_REPORT.md`, `STAGE6_RESEARCH.md` (Section 3.2), `STAGE6_ELEVATED_ALL.md` (Section 5), `STAGE8_SCAFFOLD_UPDATE.md` |
| CPU package power (LHM `0.9.6`) | `0` (non-elevated & elevated; PawnIO absent) | `STAGE3_PROBE_REPORT.md`, `STAGE6_ELEVATED_ALL.md` (Section 5) |
| CPU temperature (`LENOVO_GAMEZONE_DATA.GetCPUTemp` / `GetFeatureValue(0x05040000)`) | Supported (RequiresAdmin; `GetCPUTemp` `63–82`, `GetFeatureValue(0x05040000)=83`) | `OLC_AGENT_CONTEXT.md`, `STAGE5_ELEVATED_ALL.md`, `STAGE6_ELEVATED_ALL.md` (Section 2 & 3) |
| CPU clock (`\Processor Information(_Total)` Windows counters) | Supported (non-elevated, ~4.8–4.9 GHz; true core clock UNVERIFIED) | `STAGE5_ELEVATED_ALL.md` (Section 7), `STAGE6_SCAFFOLD_UPDATE.md` (Section 2), `STAGE7_SCAFFOLD_UPDATE.md` |
| Intel UHD Graphics iGPU telemetry (LHM `0.9.6`) | Supported (non-elevated) | `STAGE3_PROBE_REPORT.md` (Section 1 & 3) |
| NVIDIA RTX 5050 dGPU telemetry (LHM `0.9.6` & `Win32_VideoController`) | Driver Error, Code 43 (`Status=Error`, `Problem=CM_PROB_FAILED_POST_START` on driver `32.0.16.1074`; Q9 resolved — explains LHM absence) | `STAGE3_PROBE_REPORT.md`, `STAGE6_ELEVATED_ALL.md` (Section 4), `STAGE7_SCAFFOLD_UPDATE.md` (Section 2.2) |
| GPU temperature sensor (`LENOVO_GAMEZONE_DATA.GetGPUTemp`) | Partial / RequiresAdmin (`57–66`, EC-reported; dGPU die identity UNVERIFIED) | `OLC_AGENT_CONTEXT.md`, `STAGE5_ELEVATED_ALL.md`, `STAGE6_ELEVATED_ALL.md` (Section 3 & 6) |
| `nvidia-smi -q` / `nvidia-smi -L` | Error (elevated: `"couldn't communicate with the NVIDIA driver"`, caused by RTX 5050 Code 43 `CM_PROB_FAILED_POST_START`; Q9 resolved) | `STAGE5_ELEVATED_ALL.md` (Section 2), `STAGE6_ELEVATED_ALL.md` (Section 4) |
| RAM / Memory telemetry (LHM `0.9.6`, 6 sensors) | Supported (non-elevated) | `STAGE3_PROBE_REPORT.md` (Section 1 & 3) |
| NVMe Storage telemetry (`Micron MTFDKCD1T0QGN-1BN1AABLA`, LHM `0.9.6`) | RequiresAdmin (20 sensors elevated) | `STAGE3_PROBE_REPORT.md` (Section 1 & 3) |
| Battery telemetry (LHM `L24B4PK4` + `BatteryStatus` / `BatteryCycleCount`) | Supported (non-elevated) | `STAGE3_PROBE_REPORT.md`, `OLC_AGENT_CONTEXT.md` (Task 2.6) |
| `BatteryStaticData` (`root\WMI`) | Error (`Generic failure` non-elevated & elevated) | `OLC_AGENT_CONTEXT.md` (Task 2.6), `STAGE5_ELEVATED_ALL.md` (Section 3) |
| Battery conservation read (`\\.\EnergyDrv` IOCTL `0x831020F8`, input `0xFF`) | Supported (verified `0x00860022` / `0x22008600` bit29=1 `Conservation`; also works non-elevated in Stage 6 smoke test) | `STAGE5_ELEVATED_ALL.md` (Section 8), `STAGE6_SCAFFOLD_UPDATE.md` (Section 2) |
| Battery power charge mode (`GetPowerChargeMode`) | RequiresAdmin (`1`; meaning UNVERIFIED) | `OLC_AGENT_CONTEXT.md` (`stage2_probe_admin.json`), `STAGE5_ELEVATED_ALL.md` |
| Battery conservation set (`\\.\EnergyDrv` IOCTL `0x831020F8`) | Verified on reference device. On to off, normal after 31 s, rollback to on verified. Fixed thresholds were not measured. | [Stage 9 review](../STAGE9.md) |
| Performance mode read (`GetSmartFanMode` / `GetThermalMode` / Fn+Q LED) | Supported (RequiresAdmin; `IsSupportSmartFan=8`, `1=Quiet`, `2=Balance`, `3=Performance`, `224=Extreme`, `255=Custom`). Power-button LED colours (owner-observed): Blue=Quiet, White=Balance, Red=Performance. | `OLC_AGENT_CONTEXT.md` (Section 7 Stage 6 & Stage 8 owner observations), `STAGE6_ELEVATED_ALL.md` (Section 3) |
| Supported power modes (`GetFeatureValue(0x00070000)`) | Supported (RequiresAdmin; `65567 / 0x0001001F` -> Quiet, Balance, Performance, Extreme, Custom; bit 3 `0x0008` preserved raw) | `STAGE6_ELEVATED_ALL.md` (Section 2), `STAGE7_SCAFFOLD_UPDATE.md` (Section 2.1) |
| Performance mode write (`SetSmartFanMode`) | `Supported (RequiresAdmin)` — Allowed targets: `{1=Quiet, 2=Balance, 3=Performance}`. All six transitions (`1→2`, `2→3`, `3→1`, `2→1`, direct `1→3`, `3→2`) and the 2-second `Rejected_Cooldown` verified by WMI read-back (`STAGE7_ELEVATED_TEST.md`, `STAGE8_ELEVATED_TEST.md`). Fn+Q external-change handling and LED colours (`Blue=Quiet`, `White=Balance`, `Red=Performance`) are owner-observed. Extreme (`224`) and Custom (`255`) remain deferred. | `OLC_AGENT_CONTEXT.md` (D13, D15, Section 7), `STAGE7_ELEVATED_TEST.md`, `STAGE8_ELEVATED_TEST.md` |
| Windows active power plan (`powrprof.dll` / `powercfg`) | Supported (non-elevated; `"High performance"`) | `OLC_AGENT_CONTEXT.md` (Task 2.6), `STAGE6_SCAFFOLD_UPDATE.md` (Section 2) |
| GPU mode read (`IsSupportIGPUMode=3`, `GetIGPUModeStatus=2` -> `Auto`) | Supported (RequiresAdmin) | `OLC_AGENT_CONTEXT.md` (`stage2_probe_admin.json`), `STAGE5_RESEARCH.md` |
| GPU mode write (`SetIGPUModeStatus`) | Not tested | `OLC_AGENT_CONTEXT.md` (Section 4) |
| Fan RPM sensors (LHM `Motherboard Lenovo LNVNB161216`) | NotSupported (no SuperIO/EC fan sensors in LHM) | `STAGE3_PROBE_REPORT.md`, `STAGE5_ELEVATED_ALL.md` |
| Fan RPM Windows sources (`Win32_Fan`, `Win32_TemperatureProbe`, `MSAcpi_ThermalZoneTemperature`) | NotSupported (`Win32_Fan` no speed, `Win32_TemperatureProbe` empty, `TZ00=27.8 C` static zone) | `STAGE5_ELEVATED_ALL.md` (Section 6 & 7) |
| Fan RPM (`LENOVO_OTHER_METHOD.GetFeatureValue` `0x04030001` / `0x04030002`) | `Supported (RequiresAdmin)` — Stage 7 observed `2400/2700` → `2600/2900` → `2900/3100` → `2800/3000`. Stage 8 low-load timed sampling went `2400/2700` → `2100/2400` → `1900/2200` and did not step with mode; cause (temperature-governed, ramp-down) is `UNVERIFIED`. | `STAGE6_ELEVATED_ALL.md` (Section 2), `STAGE7_ELEVATED_TEST.md`, `STAGE8_ELEVATED_TEST.md` |
| Fan curve read (`LENOVO_FAN_TABLE_DATA`) | Supported (read-only data; 15 rows across modes `1, 2, 3, 255, 224`) | `OLC_AGENT_CONTEXT.md` (`stage2_probe_admin.json`), `STAGE5_RESEARCH.md` |
| Fan curve write (`Fan_Set_Table`) | Not tested (out of scope per D4) | `OLC_AGENT_CONTEXT.md` (Section 8) |
| Fan full-speed cooling (legacy `IsSupportFanCooling=0`, `GetFanCoolingStatus`) | NotSupported (`Invalid object`) | `OLC_AGENT_CONTEXT.md` (`stage2_probe_admin.json`) |
| Fan full-speed (`GetFeatureValue` `0x04020000`, `Capability=7, Default=0`) | Supported (RequiresAdmin; read=`0` (`Off`), write untested) | `STAGE6_ELEVATED_ALL.md` (Section 2), `STAGE7_SCAFFOLD_UPDATE.md` (Section 2.1) |
| Motherboard temperature (`GetFeatureValue(0x05010000)`) | Unknown (`0` elevated; availability and meaning UNVERIFIED) | `STAGE6_ELEVATED_ALL.md` (Section 2) |
| Keyboard backlight (`IsSupportLightingFeature=0`, `GetKeyboardLight=0`) | NotSupported | `OLC_AGENT_CONTEXT.md` (`stage2_probe_admin.json`) |
| Display refresh rate (`Win32_VideoController`, `INTERNAL_PANEL_REFRESH_RATE_DATA`) | Supported (`60` / `144` Hz) | `OLC_AGENT_CONTEXT.md` (Section 4 & 7) |
| CPU / BIOS Overclocking (`IsSupportCpuOC=0`, `IsBIOSSupportOC=0`) | NotSupported | `OLC_AGENT_CONTEXT.md` (`stage2_probe_admin.json`) |
| GPU Overclocking (`IsSupportGpuOC=5`) | Not tested (write/high-risk) | `OLC_AGENT_CONTEXT.md` (Section 4) |
| Full `LENOVO_CAPABILITY_DATA_00` (68 rows) & `_01` (80 rows) | Supported (read-only data; key by `(InstanceName, IDs)`) | `STAGE5_ELEVATED_ALL.md` (Section 4) |
| `LENOVO_FEATURE_STATUS_DATA`, `LENOVO_FAN_MAX_SPEED_DATA` | NotSupported (`"Not supported"` even elevated) | `STAGE5_ELEVATED_ALL.md` (Section 3) |
| HVCI / Memory Integrity (`Win32_DeviceGuard`) | Running (VERIFIED: `SecurityServicesRunning={2}`, `VirtualizationBasedSecurityStatus=2`; whether HVCI would block PawnIO if installed is source-derived, `UNVERIFIED` by experiment) | `STAGE5_ELEVATED_ALL.md` (Section 5), `STAGE6_ELEVATED_ALL.md` (Section 5) |
| Named Pipe IPC (`OpenLaptopControl.Service` -> `GetAll` / `GetVersion` / `SetSmartFanMode` / `SetConservationMode`, SID ACL + allowlist + Serilog audit) | `Supported` — `GetAll`, `GetVersion`, `SetSmartFanMode` (including 2-second cooldown), and non-elevated `SetConservationMode` guardrail rejections verified; elevated `SetConservationMode` verified including cooldown and rollback. | `STAGE6_ELEVATED_ALL.md` (Section 6), `STAGE7_ELEVATED_TEST.md`, `STAGE8_ELEVATED_TEST.md`, `STAGE9_SCAFFOLD_UPDATE.md`, [Stage 9 review](../STAGE9.md) |
| WMI mode-change events | All three subscriptions succeeded elevated. Thermal delivered two events. Smart Fan and Power Charge delivery unconfirmed. Unelevated subscription requires admin. | [Stage 9 review](../STAGE9.md) |
