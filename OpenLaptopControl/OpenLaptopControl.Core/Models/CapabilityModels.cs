namespace OpenLaptopControl.Core.Models;

/// <summary>
/// Runtime availability state of a hardware capability or telemetry source.
/// </summary>
public enum CapabilityStatus
{
    Supported,
    NotSupported,
    RequiresAdmin,
    Unknown,
    Error
}

/// <summary>
/// Represents a single probed hardware capability or telemetry feed.
/// </summary>
public sealed record CapabilityEntry(
    string Key,
    string Name,
    string Category,
    CapabilityStatus Status,
    string Source,
    string? RawValue = null,
    string? Notes = null);

/// <summary>
/// Composite key for LENOVO_CAPABILITY_DATA_* tables where IDs repeat across instances.
/// </summary>
public readonly record struct CapabilityTableKey(string InstanceName, uint Id);

/// <summary>
/// Parsed row from LENOVO_CAPABILITY_DATA_00 or _01 keyed by (InstanceName, Id).
/// </summary>
public sealed record CapabilityTableRecord(
    string InstanceName,
    uint Id,
    int Capability,
    int DefaultValue,
    int? MinValue = null,
    int? MaxValue = null,
    int? Step = null)
{
    public CapabilityTableKey Key => new(InstanceName, Id);
}
