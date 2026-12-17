namespace OpenLaptopControl.Core.Models;

/// <summary>
/// Maps raw Lenovo GameZone SmartFanMode integer values to named power modes.
/// Verified in Stage 2/3 against LENOVO_GAMEZONE_DATA.GetSmartFanMode and Lenovo Legion Toolkit.
/// </summary>
public enum PowerMode
{
    Unknown = 0,
    Quiet = 1,
    Balance = 2,
    Performance = 3,
    Extreme = 224,
    Custom = 255
}
