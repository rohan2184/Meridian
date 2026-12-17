using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenLaptopControl.Core.Models;
using OpenLaptopControl.Hardware;

namespace OpenLaptopControl.Service;

/// <summary>
/// Manages the lifecycle of <see cref="LenovoWmiModeEventWatcher"/> and logs all received
/// WMI events (with raw property bags) via Serilog.
/// </summary>
public sealed class WmiModeEventHostedService : IHostedService, IWmiModeEventStatusProvider, IDisposable
{
    private readonly LenovoWmiModeEventWatcher _watcher;
    private readonly ILogger<WmiModeEventHostedService> _logger;

    public WmiModeEventHostedService(
        TimeProvider timeProvider,
        ILogger<WmiModeEventHostedService> logger)
    {
        _logger = logger;
        _watcher = new LenovoWmiModeEventWatcher(
            isServiceElevatedProvider: CapabilityProbeService.IsProcessElevated,
            timeProvider: timeProvider,
            onEvent: LogWmiEvent,
            onSubscriptionError: LogSubscriptionError);
    }

    public WmiEventStatus GetStatus() => _watcher.GetStatus();

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _watcher.Start();
        var status = _watcher.GetStatus();
        _logger.LogInformation(
            "WMI Event Watcher initialized (Subscribed={SubscribedClasses}, Error={Error}).",
            string.Join(",", status.SubscribedClasses),
            status.Error);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _watcher.Stop();
        _logger.LogInformation("WMI Event Watcher stopped.");
        return Task.CompletedTask;
    }

    public void Dispose() => _watcher.Dispose();

    private void LogWmiEvent(WmiModeEventRecord record)
    {
        var propsJson = JsonSerializer.Serialize(record.RawProperties);
        _logger.LogInformation(
            "WMI Event | Class={ClassName} | TimestampUtc={TimestampUtc:O} | RawMode={RawMode} | DecodedMode={DecodedMode} | Properties={Properties}",
            record.ClassName,
            record.TimestampUtc,
            record.RawMode,
            record.DecodedMode ?? "<undecoded>",
            propsJson);
    }

    private void LogSubscriptionError(string className, Exception ex)
    {
        _logger.LogWarning(ex, "WMI Event subscription failed for {ClassName}.", className);
    }
}
