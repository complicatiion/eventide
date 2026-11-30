using Eventide.Core.Color;

namespace Eventide.Core.Settings;

/// <summary>Named filter profile, e.g. "Work", "Reading", "Gaming" (night value, red light, day filter).</summary>
public sealed record FilterProfile(string Name, IntensityPreset Intensity, int CustomKelvin, bool RedMode, bool DayFilter = false, int DayKelvin = 5500)
{
    public int NightKelvin => Eventide.Core.Color.Intensity.KelvinOf(Intensity, CustomKelvin);
}

/// <summary>What a monitor shows at night.</summary>
public enum MonitorFilter
{
    /// <summary>Same as the global setting.</summary>
    Global,

    /// <summary>No filter on this monitor (e.g. drawing tablet, colour reference).</summary>
    Off,

    /// <summary>Own preset (<see cref="MonitorSettings.Preset"/>).</summary>
    Preset,
}

/// <summary>Per-monitor setting, stored by the monitor's device path.</summary>
public sealed class MonitorSettings
{
    /// <summary>Friendly name at the time of saving (display only).</summary>
    public string Name { get; set; } = string.Empty;

    public MonitorFilter Filter { get; set; } = MonitorFilter.Global;

    public IntensityPreset Preset { get; set; } = IntensityPreset.Medium;
}
