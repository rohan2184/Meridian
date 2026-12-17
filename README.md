# Meridian

**Power, cooling and battery monitoring for Windows laptops.** Meridian brings sensor readings, Lenovo performance modes and battery conservation into one local desktop app. No account or cloud service is required.

**Experimental source preview** · Windows 11 · Lenovo LOQ 15IRX10 (83JE) · BIOS R3CN44WW

Only the reference configuration has hardware evidence. Other models and firmware are unverified. Leave the broker unelevated for exploration. Hardware controls can change persistent settings. See the [Stage 9 review](docs/STAGE9.md) before testing.

## Desktop dashboard

![Meridian Overview with simulated device readings](docs/design/Overview.png)

The native Avalonia sidebar opens Overview, Power, Battery, [Sensors](docs/design/Sensors.png) and [Settings](docs/design/Paper.png). Screenshots use simulated readings. Hardware availability varies.

Choose Studio (dark), Paper (light) or [Compact](docs/design/Compact.png) for denser cards and rows. Theme, compact spacing and Fahrenheit are independent. Settings save immediately to `%LOCALAPPDATA%\Meridian\appearance.json`. Presets leave temperature units and hardware settings unchanged.

Sensors shows 13 readings with source, current value, minimum, maximum and independently scaled trends over the last minute. A dash means unavailable. History stays in memory and clears on disconnection. The table scrolls horizontally on narrow screens.

## What works today

- Inspect hardware capabilities and available sensor data.
- Read power and battery state through a local named-pipe broker.
- On the reference laptop, switch between Quiet and Balance and toggle conservation with read-back.
- Inspect WMI event counts. Only thermal events were observed in the latest trial.

Stage 10 restricts both write commands to the reference manufacturer, product and BIOS. The broker can still deny changes when a fresh hardware reading is unavailable or unrecognized. See the [security review and validation limits](docs/STAGE10.md). Use matching Desktop and Service builds.

## Run from source

Install Git and the .NET 10 SDK on Windows 11. In PowerShell run

```powershell
git clone https://github.com/rohan2184/Meridian.git
cd Meridian
dotnet build OpenLaptopControl/OpenLaptopControl.slnx -m:1
dotnet test OpenLaptopControl/OpenLaptopControl.Tests --no-build
dotnet run --project OpenLaptopControl/OpenLaptopControl.Service --no-build
```

Leave the broker running. From a second PowerShell window in the repository root run

```powershell
dotnet run --project OpenLaptopControl/OpenLaptopControl.Desktop --no-build
```

Use the same Windows account in both terminals. Some sensors and controls require extra permissions. Stop the broker with Ctrl+C.

## Project guide

| Topic | Where to start |
| --- | --- |
| Direction | [Features and scope](docs/PRODUCT.md) · [Future stages](docs/ROADMAP.md) |
| Device support | [Compatibility matrix](docs/design/COMPATIBILITY_MATRIX.md) · [Stage 9 findings](docs/STAGE9.md) |
| Engineering | [Developer guide](AGENTS.md) · [Original architecture proposal](docs/design/Open_Laptop_Control_Architecture.md) |
| Community | [Contributing](CONTRIBUTING.md) · [Security reports](SECURITY.md) |

Meridian retains the original OpenLaptopControl solution and namespace names. HardwareProbe is a separate discovery utility. The scripts directory contains elevated device experiments, including tests that change settings. They are unnecessary for setup. Raw stage logs and the local handoff are excluded for privacy.

## License

[Apache License 2.0](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md). Meridian is an independent project unaffiliated with Lenovo.
