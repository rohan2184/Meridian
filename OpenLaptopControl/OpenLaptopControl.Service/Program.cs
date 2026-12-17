using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenLaptopControl.Hardware;
using OpenLaptopControl.Service;
using Serilog;
using Serilog.Events;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

var configuredLogPath = builder.Configuration["AuditLog:Path"];
var logPath = string.IsNullOrWhiteSpace(configuredLogPath)
    ? Path.Combine(AppContext.BaseDirectory, "logs", "service-audit-.log")
    : (Path.IsPathRooted(configuredLogPath)
        ? configuredLogPath
        : Path.Combine(AppContext.BaseDirectory, configuredLogPath));

var logDir = Path.GetDirectoryName(logPath);
if (!string.IsNullOrWhiteSpace(logDir))
{
    Directory.CreateDirectory(logDir);
}

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .WriteTo.File(
        path: logPath,
        rollingInterval: RollingInterval.Day,
        shared: true,
        outputTemplate: "{Timestamp:O} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

builder.Services.AddSerilog();

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "OpenLaptopControl";
});

builder.Services.AddSingleton<LhmTelemetryProvider>();
builder.Services.AddSingleton<LenovoWmiProvider>();
builder.Services.AddSingleton<WindowsBatteryProvider>();
builder.Services.AddSingleton<IBatteryPowerSource>(sp => sp.GetRequiredService<WindowsBatteryProvider>());
builder.Services.AddSingleton<EnergyDrvReadProvider>();
builder.Services.AddSingleton<CpuClockProvider>();
builder.Services.AddSingleton<WindowsPowerPlanProvider>();
builder.Services.AddSingleton<LenovoFeatureValueProvider>();
builder.Services.AddSingleton<DisplayPnpHealthProvider>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<WmiModeEventHostedService>();
builder.Services.AddSingleton<IWmiModeEventStatusProvider>(sp => sp.GetRequiredService<WmiModeEventHostedService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<WmiModeEventHostedService>());
builder.Services.AddSingleton<ILenovoPowerModeWriter, LenovoPowerModeWriter>();
builder.Services.AddSingleton(new HardwareWriteGuard(FirmwareIdentity.Read));
builder.Services.AddSingleton<PowerModeWriteService>();
builder.Services.AddSingleton<IEnergyDrvConservationDriver, EnergyDrvConservationDriver>();
builder.Services.AddSingleton<BatteryConservationWriteService>();
builder.Services.AddSingleton<CapabilityProbeService>();
builder.Services.AddHostedService<IpcPipeServer>();

var host = builder.Build();
host.Services.GetRequiredService<CpuClockProvider>().WarmUp();
try
{
    await host.RunAsync();
}
finally
{
    await Log.CloseAndFlushAsync();
}
