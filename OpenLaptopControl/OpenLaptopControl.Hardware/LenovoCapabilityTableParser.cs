using OpenLaptopControl.Core.Models;

namespace OpenLaptopControl.Hardware;

/// <summary>
/// Parses LENOVO_CAPABILITY_DATA_00 / _01 rows into a lookup keyed by (InstanceName, Id),
/// never by Id alone, because IDs repeat across instances on LOQ 15IRX10 (83JE).
/// </summary>
public static class LenovoCapabilityTableParser
{
    public static IReadOnlyDictionary<CapabilityTableKey, CapabilityTableRecord> IndexByInstanceAndId(
        IEnumerable<CapabilityTableRecord> records)
    {
        var map = new Dictionary<CapabilityTableKey, CapabilityTableRecord>();
        foreach (var record in records)
        {
            map[record.Key] = record;
        }

        return map;
    }
}
