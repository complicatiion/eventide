using Eventide.Core.Appearance;
using Eventide.Core.Color;

namespace Eventide.Core.Settings;

public enum FilterMode
{
    /// <summary>Sunset → sunrise at the configured location.</summary>
    Auto,

    /// <summary>Fixed time window, e.g. 21:00 – 07:00.</summary>
    Schedule,

    /// <summary>Permanent filter.</summary>
    AlwaysOn,
}

/// <summary>User settings, stored as JSON (see <see cref="SettingsStore"/>).</summary>
public sealed class EventideSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>Master switch (left click on the tray icon).</summary>
    public bool Enabled { get; set; } = true;

    public FilterMode Mode { get; set; } = FilterMode.Auto;

    public IntensityPreset Intensity { get; set; } = IntensityPreset.Medium;

    /// <summary>Night temperature for <see cref="IntensityPreset.Custom"/>.</summary>
    public int CustomKelvin { get; set; } = 3800;

    /// <summary>Day filter: also tint outside the night window (eye comfort), with <see cref="DayFilterKelvin"/>.</summary>
    public bool DayFilter { get; set; }

    /// <summary>Day value of the day filter (4500 – 6500 K, never warmer than the night value).</summary>
    public int DayFilterKelvin { get; set; } = 5500;

    /// <summary>Warmest allowed day value (works without the extended gamma range).</summary>
    public const int DayMinKelvin = 4500;

    /// <summary>Temperature outside the night window: day value of the day filter, else 6500 K (no change).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int DayKelvin => DayKelvinFor(NightKelvin);

    /// <summary>Day temperature for a given night value (a monitor with an own preset may be cooler).</summary>
    public int DayKelvinFor(int nightKelvin) => DayFilter
        ? Math.Max(Math.Clamp(DayFilterKelvin, DayMinKelvin, ColorTemperature.NeutralKelvin), nightKelvin)
        : ColorTemperature.NeutralKelvin;

    /// <summary>Location for <see cref="FilterMode.Auto"/>; null = not set (approximation from the time zone).</summary>
    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    /// <summary>Optional display name of the location.</summary>
    public string? LocationName { get; set; }

    public TimeOnly ScheduleStart { get; set; } = new(21, 0);

    public TimeOnly ScheduleEnd { get; set; } = new(7, 0);

    /// <summary>Length of the soft transition at dusk and dawn (0 – 120 minutes).</summary>
    public int TransitionMinutes { get; set; } = 45;

    /// <summary>Default pause length in minutes (tray menu and settings window); <see cref="PauseUntilMorning"/> = until tomorrow morning.</summary>
    public int PauseMinutes { get; set; } = 60;

    /// <summary>Value of <see cref="PauseMinutes"/> that means "until tomorrow morning".</summary>
    public const int PauseUntilMorning = -1;

    /// <summary>Fixed pause choices (minutes) of the tray menu and the settings window.</summary>
    public static readonly int[] PausePresets = [15, 30, 60, 120, 240];

    /// <summary>Filter paused until this time (null = not paused).</summary>
    public DateTimeOffset? PausedUntil { get; set; }

    /// <summary>
    /// The tray has switched on "Start with Windows" once (first start). Afterwards the user's choice is kept,
    /// also when it is off.
    /// </summary>
    public bool AutostartInitialized { get; set; }

    /// <summary>"auto", "en" or "de".</summary>
    public string Language { get; set; } = "auto";

    /// <summary>Red light mode: at night only the red channel stays (astronomy, very dark rooms).</summary>
    public bool RedMode { get; set; }

    /// <summary>Own named profiles (night temperature + red light mode), applied from the tray or the settings window.</summary>
    public List<FilterProfile> Profiles { get; set; } = [];

    /// <summary>Name of the profile applied last (null = none / changed since).</summary>
    public string? ActiveProfile { get; set; }

    /// <summary>Per-monitor settings, key = stable monitor device path (see Platform.Windows.Displays).</summary>
    public Dictionary<string, MonitorSettings> Monitors { get; set; } = [];

    /// <summary>Pause automatically while a full-screen application is in the foreground.</summary>
    public bool AutoPauseFullscreen { get; set; }

    /// <summary>Pause automatically while one of these programs (e.g. "photoshop.exe") is in the foreground.</summary>
    public List<string> AutoPauseApps { get; set; } = [];

    /// <summary>Global hotkeys (Ctrl+Alt+Shift+…); can be switched off in the settings.</summary>
    public bool HotkeysEnabled { get; set; } = true;

    /// <summary>Daily check for new releases on GitHub (opt-in, off by default).</summary>
    public bool UpdateCheckEnabled { get; set; }

    public DateTimeOffset? LastUpdateCheck { get; set; }

    /// <summary>Newest version found by the last check and its release page.</summary>
    public string? LatestVersion { get; set; }

    public string? LatestReleaseUrl { get; set; }

    /// <summary>Version the tray already announced with a balloon tip (announce every release only once).</summary>
    public string? NotifiedVersion { get; set; }

    /// <summary>Design of the settings window and the tray menu.</summary>
    public AppTheme Theme { get; set; } = AppTheme.Dark;

    /// <summary>Mica / transparency effects in the settings window (Windows 11; off by default).</summary>
    public bool Transparency { get; set; }

    /// <summary>Accent colour follows the Windows accent colour.</summary>
    public bool UseWindowsAccent { get; set; } = true;

    /// <summary>Own accent colour ("#RRGGBB"), used when <see cref="UseWindowsAccent"/> is off.</summary>
    public string AccentColor { get; set; } = ThemePalettes.DefaultAccent;

    /// <summary>Show the info hints (round "i"); warnings are always shown.</summary>
    public bool ShowHints { get; set; }

    /// <summary>Installer start values (theme, accent, transparency, hints) were applied once.</summary>
    public bool AppearanceInitialized { get; set; }

    /// <summary>Step of "warmer / cooler" in the tray menu and the hotkeys.</summary>
    public const int KelvinStep = 200;

    public bool HasLocation => Latitude is not null && Longitude is not null;

    public int NightKelvin => Eventide.Core.Color.Intensity.KelvinOf(Intensity, CustomKelvin);

    public bool IsPaused(DateTimeOffset now) => PausedUntil is { } until && until > now;

    /// <summary>Night temperature of a monitor (null = no filter on this monitor).</summary>
    public int? NightKelvinFor(string monitorKey)
    {
        if (!Monitors.TryGetValue(monitorKey, out var monitor))
        {
            return NightKelvin;
        }

        return monitor.Filter switch
        {
            MonitorFilter.Off => null,
            MonitorFilter.Global => NightKelvin,
            _ => Eventide.Core.Color.Intensity.KelvinOf(monitor.Preset, CustomKelvin),
        };
    }

    /// <summary>"Warmer" (negative) or "cooler" (positive): continues from the current night value as own value.</summary>
    public void AdjustNightKelvin(int delta)
    {
        var kelvin = ColorTemperature.Clamp(NightKelvin + delta);
        Intensity = IntensityPreset.Custom;
        CustomKelvin = kelvin;
        ActiveProfile = null;
    }

    /// <summary>Warmer / cooler for the active phase: the day value by day (day filter on), else the night value.</summary>
    public void AdjustKelvin(int delta, bool day)
    {
        if (day && DayFilter)
        {
            DayFilterKelvin = Math.Clamp(DayKelvin + delta, Math.Max(DayMinKelvin, Math.Min(NightKelvin, ColorTemperature.NeutralKelvin)), ColorTemperature.NeutralKelvin);
            ActiveProfile = null;
            return;
        }

        AdjustNightKelvin(delta);
    }

    public void ApplyProfile(FilterProfile profile)
    {
        Intensity = profile.Intensity;
        CustomKelvin = profile.CustomKelvin;
        RedMode = profile.RedMode;
        DayFilter = profile.DayFilter;
        DayFilterKelvin = profile.DayKelvin;
        ActiveProfile = profile.Name;
    }

    /// <summary>Repairs out-of-range values after loading (hand-edited or older files).</summary>
    public EventideSettings Normalize()
    {
        Version = CurrentVersion;
        CustomKelvin = ColorTemperature.Clamp(CustomKelvin);
        DayFilterKelvin = Math.Clamp(DayFilterKelvin, DayMinKelvin, ColorTemperature.NeutralKelvin);
        TransitionMinutes = Math.Clamp(TransitionMinutes, 0, 120);
        if (!Enum.IsDefined(Mode))
        {
            Mode = FilterMode.Auto;
        }

        if (!Enum.IsDefined(Intensity))
        {
            Intensity = IntensityPreset.Medium;
        }

        if (PauseMinutes != PauseUntilMorning && PauseMinutes is < 1 or > 1440)
        {
            PauseMinutes = 60;
        }

        if (Latitude is { } lat && Longitude is { } lon && !Solar.SolarCalculator.IsValid(lat, lon))
        {
            Latitude = null;
            Longitude = null;
        }

        if (Latitude is null || Longitude is null)
        {
            Latitude = null;
            Longitude = null;
        }

        if (!Enum.IsDefined(Theme))
        {
            Theme = AppTheme.Dark;
        }

        AccentColor = Rgb.TryParse(AccentColor, out var accent) ? accent.Hex : ThemePalettes.DefaultAccent;

        if (Language is not ("auto" or "en" or "de"))
        {
            Language = "auto";
        }

        Profiles ??= [];
        Profiles = Profiles
            .Where(p => !string.IsNullOrWhiteSpace(p.Name))
            .Select(p => p with
            {
                Name = p.Name.Trim(),
                CustomKelvin = ColorTemperature.Clamp(p.CustomKelvin),
                DayKelvin = Math.Clamp(p.DayKelvin, DayMinKelvin, ColorTemperature.NeutralKelvin),
            })
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToList();
        if (ActiveProfile is not null && !Profiles.Any(p => string.Equals(p.Name, ActiveProfile, StringComparison.OrdinalIgnoreCase)))
        {
            ActiveProfile = null;
        }

        Monitors ??= [];
        AutoPauseApps ??= [];
        AutoPauseApps = AutoPauseApps
            .Select(NormalizeAppName)
            .Where(a => a.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(50)
            .ToList();

        // The day value is never warmer than the night value: raise it with a cooler night value.
        if (DayFilterKelvin < NightKelvin)
        {
            DayFilterKelvin = Math.Min(NightKelvin, ColorTemperature.NeutralKelvin);
        }

        return this;
    }

    /// <summary>"C:\Program Files\Adobe\Photoshop.exe" or "photoshop" → "photoshop.exe".</summary>
    public static string NormalizeAppName(string? value)
    {
        var raw = (value ?? string.Empty).Trim().Trim('"');
        var name = raw[(raw.LastIndexOfAny(['\\', '/']) + 1)..].Trim().ToLowerInvariant();
        if (name.Length == 0)
        {
            return string.Empty;
        }

        return name.EndsWith(".exe", StringComparison.Ordinal) ? name : name + ".exe";
    }

    /// <summary>Deep copy (lists and dictionaries included).</summary>
    public EventideSettings Clone() => SettingsStore.Parse(SettingsStore.Serialize(this));
}
