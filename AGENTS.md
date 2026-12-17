# Repository Guidelines

## Project structure

Work in `OpenLaptopControl/OpenLaptopControl.slnx`. Core owns shared models and IPC contracts. Hardware reads sensors and implements Lenovo adapters. Service hosts the broker and enforces write restrictions. Desktop contains Avalonia views, styles and the IPC client. Tests contains xUnit tests. Keep discovery experiments in the separate `HardwareProbe/` project.

## Build and run

Use Windows 11 and the .NET 10 SDK. From the workspace root, run these commands in PowerShell.

```powershell
dotnet restore OpenLaptopControl/OpenLaptopControl.slnx
dotnet build OpenLaptopControl/OpenLaptopControl.slnx --no-restore -m:1
dotnet test OpenLaptopControl/OpenLaptopControl.Tests --no-build
```

Start the broker with `dotnet run --project OpenLaptopControl/OpenLaptopControl.Service`. In another terminal, launch `dotnet run --project OpenLaptopControl/OpenLaptopControl.Desktop`. Keep both unelevated for routine development. Treat missing permissions as a supported UI state.

## Style and testing

Use four spaces in C#, file-scoped namespaces, PascalCase types and methods, and camelCase parameters. Match adjacent AXAML formatting. Keep hardware calls out of views. No dedicated formatter configuration or minimum coverage threshold is defined.

Name test files `<Subject>Tests.cs` and methods after the operation and expected result, for example `MapSmartFanMode_MapsKnownAndUnknownValues`. Use fake drivers and clocks to exercise unsupported values, cooldowns, failed verification and denied requests. Rebuild before using `--no-build`. Coverlet is available through `--collect "XPlat Code Coverage"`.

## Changes and review

Prefer focused imperative subjects such as `Reject unknown fan modes`. Include the linked issue or stage, behavior change, test results and UI screenshots when applicable. Document model, firmware, read-back and rollback for hardware changes. Redact identifiers from evidence.

Consult the [roadmap](docs/ROADMAP.md) and [review policy](CONTRIBUTING.md) before stage work. Keep elevated scripts separate from automated tests. Never bypass firmware protections or expose arbitrary hardware writes through IPC.
