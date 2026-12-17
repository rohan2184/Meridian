using System.Text.Json;
using System.Text.Json.Serialization;
using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Core.Ipc;

/// <summary>
/// Named Pipe IPC constants shared by Service and Desktop.
/// </summary>
public static class IpcConstants
{
    public const string PipeName = "OpenLaptopControl.Ipc";
    public const string FullPipePath = @"\\.\pipe\OpenLaptopControl.Ipc";
    public const int MaxRequestBytes = 4096;
}

public static class WriteSafetyCode
{
    public const string UnsupportedHardware = "Rejected_UnsupportedHardware";
    public const string StateUncertain = "Rejected_StateUncertain";
}

public static class IpcCommand
{
    public const string GetAll = "GetAll";
    public const string GetVersion = "GetVersion";
    public const string SetSmartFanMode = "SetSmartFanMode";
    public const string SetConservationMode = "SetConservationMode";

    public static bool IsAllowed(string? command) =>
        string.Equals(command, GetAll, StringComparison.Ordinal) ||
        string.Equals(command, GetVersion, StringComparison.Ordinal) ||
        string.Equals(command, SetSmartFanMode, StringComparison.Ordinal) ||
        string.Equals(command, SetConservationMode, StringComparison.Ordinal);
}

public sealed record IpcRequest(
    string? Command,
    int? TargetMode = null,
    bool? EnableConservation = null);

/// <summary>
/// Documented result codes returned in <see cref="SetSmartFanModeResult.ResultCode"/>.
/// </summary>
public static class SetSmartFanModeResultCode
{
    public const string Ok = "OK";
    public const string ExternalChangeDetected = "ExternalChangeDetected";
    public const string RequiresAdmin = "RequiresAdmin";
    public const string RejectedInvalidMode = "Rejected_InvalidMode";
    public const string RejectedAcRequired = "Rejected_AcRequired";
    public const string RejectedCooldown = "Rejected_Cooldown";
    public const string WmiError = "WmiError";
}

/// <summary>
/// Documented result codes returned in <see cref="SetConservationModeResult.ResultCode"/>.
/// </summary>
public static class SetConservationModeResultCode
{
    public const string Ok = "OK";
    public const string NoChange = "NoChange";
    public const string ExternalChangeDetected = "ExternalChangeDetected";
    public const string RequiresAdmin = "RequiresAdmin";
    public const string RejectedInvalidArgument = "Rejected_InvalidArgument";
    public const string RejectedCooldown = "Rejected_Cooldown";
    public const string RejectedUnexpectedState = "Rejected_UnexpectedState";
    public const string DriverError = "DriverError";
}

/// <summary>
/// Result of a controlled <c>SetSmartFanMode</c> IPC write attempt.
/// Documented <see cref="ResultCode"/> values:
/// <c>OK</c>, <c>ExternalChangeDetected</c>, <c>RequiresAdmin</c>,
/// <c>Rejected_InvalidMode</c>, <c>Rejected_AcRequired</c>, <c>Rejected_Cooldown</c>, and <c>WmiError</c>.
/// </summary>
public sealed record SetSmartFanModeResult
{
    public bool Success { get; init; }

    /// <summary>
    /// Documented codes: <c>OK</c>, <c>ExternalChangeDetected</c>, <c>RequiresAdmin</c>,
    /// <c>Rejected_InvalidMode</c>, <c>Rejected_AcRequired</c>, <c>Rejected_Cooldown</c>, <c>WmiError</c>.
    /// </summary>
    public string ResultCode { get; init; } = string.Empty;
    public int? PreviousMode { get; init; }
    public int RequestedMode { get; init; }
    public int? ObservedSmartFanMode { get; init; }
    public int? ObservedThermalMode { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// Result of a controlled <c>SetConservationMode</c> IPC write attempt via EnergyDrv IOCTL 0x831020F8.
/// </summary>
public sealed record SetConservationModeResult
{
    public bool Success { get; init; }
    public string ResultCode { get; init; } = string.Empty;
    public bool? PreviousEnabled { get; init; }
    public bool? RequestedEnabled { get; init; }
    public bool? ObservedEnabled { get; init; }
    public uint? PreviousRawUint { get; init; }
    public uint? ObservedRawUint { get; init; }
    public string? Error { get; init; }
}

public sealed record IpcResponse
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public string? Version { get; init; }
    public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;
    public bool IsServiceElevated { get; init; }
    public string? ReadOnlyReason { get; init; }
    public bool WritesAllowed { get; init; }
    public TelemetrySnapshot? Telemetry { get; init; }
    public IReadOnlyList<CapabilityEntry>? Capabilities { get; init; }
    public SetSmartFanModeResult? SetSmartFanModeResult { get; init; }
    public SetConservationModeResult? SetConservationModeResult { get; init; }
}

public static class IpcJson
{
    private static readonly JsonSerializerOptions RequestOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 4
    };

    public static IpcRequest? ParseRequest(string json)
    {
        var request = JsonSerializer.Deserialize<IpcRequest>(json, RequestOptions);
        if (request is null) return null;
        if ((request.TargetMode.HasValue && request.Command != IpcCommand.SetSmartFanMode) ||
            (request.EnableConservation.HasValue && request.Command != IpcCommand.SetConservationMode))
        {
            throw new JsonException("Unexpected command arguments.");
        }
        return request;
    }

    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };
}
