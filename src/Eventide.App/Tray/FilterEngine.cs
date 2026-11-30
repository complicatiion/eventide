using Eventide.Core.Color;
using Eventide.Core.Ipc;
using Eventide.Core.Scheduling;
using Eventide.Core.Settings;
using Eventide.Platform.Windows;
using WinFormsTimer = System.Windows.Forms.Timer;

namespace Eventide.App.Tray;

/// <summary>
/// Drives the gamma ramps: evaluates the schedule every 2 s, computes one colour target per monitor (own value, no
/// filter, red light mode), pauses automatically for full-screen apps or listed programs, fades jumps (toggle, mode
/// change, preview, auto pause) over about one second, re-applies the ramps every 30 s (games, display changes,
/// sleep and UAC reset them) and restores the original ramps when it stops. Runs on the UI thread of the tray.
/// </summary>
internal sealed class FilterEngine : IDisposable
{
    private const int TickMs = 2000;
    private const int FadeStepMs = 40;
    private const int FadeSteps = 25;
    private const double FadeThreshold = 0.04;
    private static readonly TimeSpan ReapplyInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan EnvironmentInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PreviewTimeout = TimeSpan.FromMinutes(5);

    private readonly GammaController _gamma = new();
    private readonly WinFormsTimer _tick = new() { Interval = TickMs };
    private readonly WinFormsTimer _fade = new() { Interval = FadeStepMs };

    /// <summary>Last target per display (GDI name), before Windows limits.</summary>
    private Dictionary<string, RgbFactors> _current = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, RgbFactors> _fadeFrom = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, RgbFactors> _fadeTo = new(StringComparer.OrdinalIgnoreCase);
    private int _fadeStep;

    private FilterScheduler _scheduler;
    private FilterState _state;
    private GammaResult _lastResult;
    private int _targetKelvin = ColorTemperature.NeutralKelvin;
    private int? _previewKelvin;
    private DateTimeOffset _previewSince;
    private string? _autoPausedBy;
    private DateTimeOffset _lastApply = DateTimeOffset.MinValue;
    private DateTimeOffset _lastEnvironmentCheck = DateTimeOffset.MinValue;
    private DateTimeOffset _nextComputed = DateTimeOffset.MinValue;
    private bool _remote;
    private bool _hdr;
    private bool _nightLight;
    private bool _extendedRange;
    private bool _stopped;

    public FilterEngine(EventideSettings settings)
    {
        Settings = settings;
        _scheduler = new FilterScheduler(settings);
        _tick.Tick += (_, _) => Tick(force: false);
        _fade.Tick += (_, _) => FadeStep();
    }

    /// <summary>Raised after every evaluation that changed something visible (phase, temperature, flags).</summary>
    public event Action? StateChanged;

    public EventideSettings Settings { get; private set; }

    public FilterState State => _state;

    public FilterScheduler Scheduler => _scheduler;

    /// <summary>Temperature on the screens (approximation when Windows limits the ramp).</summary>
    public int AppliedKelvin => _lastResult.Limited
        ? ColorTemperature.Interpolate(ColorTemperature.NeutralKelvin, _targetKelvin, _lastResult.Strength)
        : _targetKelvin;

    public bool PreviewActive => _previewKelvin is not null;

    /// <summary>"photoshop.exe", "fullscreen" or null.</summary>
    public string? AutoPausedBy => _autoPausedBy;

    public IReadOnlyList<DisplayInfo> Displays => _gamma.DisplayInfos;

    public void Start()
    {
        _gamma.RefreshDisplays();
        CheckEnvironment();
        Tick(force: true);
        _tick.Start();
    }

    /// <summary>New settings (menu change or "reload" from the settings window).</summary>
    public void Apply(EventideSettings settings)
    {
        Settings = settings;
        _scheduler = new FilterScheduler(settings);
        Tick(force: true);
    }

    public void SetPreview(int kelvin)
    {
        _previewKelvin = ColorTemperature.Clamp(kelvin);
        _previewSince = DateTimeOffset.Now;
        Tick(force: true);
    }

    public void EndPreview()
    {
        if (_previewKelvin is null)
        {
            return;
        }

        _previewKelvin = null;
        Tick(force: true);
    }

    /// <summary>Display configuration changed, resume from sleep, session unlocked: re-read displays and re-apply.</summary>
    public void DisplaysChanged()
    {
        _gamma.RefreshDisplays();
        _gamma.ResetLimits();
        CheckEnvironment();
        _lastApply = DateTimeOffset.MinValue;
        Tick(force: true);
    }

    public TrayStatus Status()
    {
        var now = DateTimeOffset.Now;
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        var sunToday = _scheduler.SunTimesOf(today);
        var sunTomorrow = _scheduler.SunTimesOf(today.AddDays(1));
        return new TrayStatus
        {
            Enabled = Settings.Enabled,
            Mode = Settings.Mode,
            Phase = _state.Phase,
            AppliedKelvin = AppliedKelvin,
            TargetKelvin = _state.TargetKelvin,
            NightKelvin = Settings.NightKelvin,
            NextChange = _state.NextChange,
            PausedUntil = _state.PausedUntil,
            Sunset = sunToday.Sunset,
            Sunrise = sunTomorrow.Sunrise,
            LocationApproximate = _scheduler.LocationApproximate,
            GammaLimited = _lastResult.Limited,
            LimitKelvin = _lastResult.Limited ? AppliedKelvin : null,
            GammaUnsupported = _lastResult.Unsupported,
            ExtendedGammaRange = _extendedRange,
            HdrActive = _hdr,
            NightLightActive = _nightLight,
            RemoteSession = _remote,
            PreviewActive = PreviewActive,
            DisplayCount = _gamma.DisplayCount,
            RedMode = Settings.RedMode,
            ActiveProfile = Settings.ActiveProfile,
            AutoPausedBy = _autoPausedBy,
            HotkeysEnabled = Settings.HotkeysEnabled,
        };
    }

    /// <summary>
    /// Sign-out announced: put the original ramps back but keep running – if the user cancels the sign-out,
    /// the next tick applies the filter again.
    /// </summary>
    public void RestoreForSessionEnd()
    {
        try
        {
            _fade.Stop();
            _gamma.Restore();
            _current.Clear();
            _lastApply = DateTimeOffset.MinValue;
        }
        catch (Exception)
        {
            // best effort
        }
    }

    /// <summary>Puts the original ramps back (exit, sign-out, crash handler). Safe to call several times.</summary>
    public void Stop()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        _tick.Stop();
        _fade.Stop();
        try
        {
            _gamma.Restore();
        }
        catch (Exception)
        {
            // best effort on shutdown
        }
    }

    public void Dispose()
    {
        Stop();
        _tick.Dispose();
        _fade.Dispose();
    }

    private void Tick(bool force)
    {
        if (_stopped)
        {
            return;
        }

        var now = DateTimeOffset.Now;
        if (now - _lastEnvironmentCheck > EnvironmentInterval)
        {
            CheckEnvironment();
        }

        if (_previewKelvin is not null && now - _previewSince > PreviewTimeout)
        {
            _previewKelvin = null; // settings window vanished without ending the preview
        }

        // A pause that ran out: clear it in memory as well, so the menu shows the right state.
        if (Settings.PausedUntil is { } until && until <= now)
        {
            Settings.PausedUntil = null;
        }

        var previous = _state;
        var previousAuto = _autoPausedBy;
        var needNext = force || now - _nextComputed > TimeSpan.FromMinutes(1) || previous.NextChange is not { } n || n <= now;
        _state = _scheduler.Evaluate(now, includeNextChange: needNext);
        if (needNext)
        {
            _nextComputed = now;
        }
        else if (_state.Phase == previous.Phase)
        {
            _state = _state with { NextChange = previous.NextChange };
        }

        _autoPausedBy = DetectAutoPause();
        var autoChanged = previousAuto != _autoPausedBy;
        var nightFactor = _autoPausedBy is null ? _state.NightFactor : 0;
        _targetKelvin = _previewKelvin ?? (_autoPausedBy is null ? _state.TargetKelvin : ColorTemperature.NeutralKelvin);

        if (_remote)
        {
            if (previous.Phase != _state.Phase || force)
            {
                StateChanged?.Invoke();
            }

            return;
        }

        // Off, paused (by hand or automatically): neutral, also with the day filter.
        var active = _autoPausedBy is null && _state.Phase is not (FilterPhase.Off or FilterPhase.Paused);
        var targets = ComputeTargets(nightFactor, active);
        var tinted = targets.Values.Any(t => !t.IsNeutral);

        // Periodic re-apply only while a tint is wanted: without tint other colour tools keep their ramps.
        var reapplyDue = tinted && now - _lastApply > ReapplyInterval;
        if (_fade.Enabled)
        {
            _fadeTo = targets; // fading: just retarget
        }
        else if ((force || autoChanged) && MaxDifference(_current, targets) > FadeThreshold)
        {
            BeginFade(targets);
        }
        else if (MaxDifference(_current, targets) > 0.0005 || reapplyDue || force)
        {
            ApplyNow(targets);
        }

        if (force || autoChanged || previous.Phase != _state.Phase || previous.TargetKelvin != _state.TargetKelvin || previous.NextChange != _state.NextChange)
        {
            StateChanged?.Invoke();
        }
    }

    /// <summary>Colour target of every display for the given night factor (0 = day … 1 = night).</summary>
    private Dictionary<string, RgbFactors> ComputeTargets(double nightFactor, bool active)
    {
        var result = new Dictionary<string, RgbFactors>(StringComparer.OrdinalIgnoreCase);
        foreach (var display in _gamma.DisplayInfos)
        {
            result[display.GdiName] = TargetFor(display, nightFactor, active);
        }

        return result;
    }

    private RgbFactors TargetFor(DisplayInfo display, double nightFactor, bool active)
    {
        Settings.Monitors.TryGetValue(display.Key, out var monitor);
        if (monitor?.Filter == MonitorFilter.Off)
        {
            return RgbFactors.Neutral;
        }

        if (_previewKelvin is { } preview)
        {
            return ColorTemperature.ToFactors(preview);
        }

        if (!active || (nightFactor <= 0 && !Settings.DayFilter))
        {
            return RgbFactors.Neutral;
        }

        // By day the day filter value (never warmer than this monitor's night value), at night the night value.
        var night = Settings.NightKelvinFor(display.Key) ?? ColorTemperature.NeutralKelvin;
        var day = Settings.DayKelvinFor(night);
        var ownPreset = monitor?.Filter == MonitorFilter.Preset;
        if (Settings.RedMode && !ownPreset)
        {
            return RgbFactors.Lerp(ColorTemperature.ToFactors(day), RgbFactors.RedLight, nightFactor);
        }

        return ColorTemperature.ToFactors(ColorTemperature.Interpolate(day, night, nightFactor));
    }

    /// <summary>Program in front that should pause the filter: listed program first, then full screen.</summary>
    private string? DetectAutoPause()
    {
        if (!Settings.AutoPauseFullscreen && Settings.AutoPauseApps.Count == 0)
        {
            return null;
        }

        if (_state.Phase is FilterPhase.Off or FilterPhase.Paused || (_state.Phase == FilterPhase.Day && !Settings.DayFilter))
        {
            return null; // nothing to pause
        }

        var foreground = Foreground.Get();
        if (foreground.ProcessName is not { } name || string.Equals(name, "eventide.exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (Settings.AutoPauseApps.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return name;
        }

        return Settings.AutoPauseFullscreen && foreground.IsFullscreen ? "fullscreen" : null;
    }

    private void BeginFade(Dictionary<string, RgbFactors> targets)
    {
        // Windows limits the ramp: every fade step would need a new limit search – switch directly instead.
        if (_lastResult.Limited)
        {
            ApplyNow(targets);
            return;
        }

        _fadeFrom = new Dictionary<string, RgbFactors>(_current, StringComparer.OrdinalIgnoreCase);
        _fadeTo = targets;
        _fadeStep = 0;
        _fade.Start();
    }

    private void FadeStep()
    {
        _fadeStep++;
        var t = Math.Min(1.0, _fadeStep / (double)FadeSteps);
        var eased = t * t * (3 - (2 * t));
        var step = new Dictionary<string, RgbFactors>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, to) in _fadeTo)
        {
            var from = _fadeFrom.TryGetValue(name, out var f) ? f : RgbFactors.Neutral;
            step[name] = RgbFactors.Lerp(from, to, eased);
        }

        ApplyNow(step);
        if (t >= 1)
        {
            _fade.Stop();
            ApplyNow(_fadeTo);
            StateChanged?.Invoke();
        }
    }

    private void ApplyNow(Dictionary<string, RgbFactors> targets)
    {
        if (_stopped)
        {
            return;
        }

        _current = targets;
        _lastResult = _gamma.Apply(d => targets.TryGetValue(d.GdiName, out var t) ? t : RgbFactors.Neutral);
        _lastApply = DateTimeOffset.Now;
    }

    private static double MaxDifference(Dictionary<string, RgbFactors> a, Dictionary<string, RgbFactors> b)
    {
        var max = 0.0;
        foreach (var (name, target) in b)
        {
            var current = a.TryGetValue(name, out var c) ? c : RgbFactors.Neutral;
            max = Math.Max(max, Math.Max(Math.Abs(current.R - target.R), Math.Max(Math.Abs(current.G - target.G), Math.Abs(current.B - target.B))));
        }

        // A display that disappeared does not need a new ramp; a new one has no entry in a → compared with neutral.
        if (a.Count == 0 && b.Count > 0)
        {
            max = Math.Max(max, 0.001);
        }

        return max;
    }

    private void CheckEnvironment()
    {
        _lastEnvironmentCheck = DateTimeOffset.Now;
        _remote = SystemState.IsRemoteSession();
        _hdr = SystemState.IsAnyHdrActive();
        _nightLight = SystemState.IsNightLightOn();
        _extendedRange = GammaRange.IsExtended();
    }
}
