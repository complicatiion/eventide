using Eventide.Core.Color;

namespace Eventide.Platform.Windows;

/// <summary>Result of applying colour targets to all displays.</summary>
/// <param name="DisplayCount">Displays attached to the desktop.</param>
/// <param name="Limited">Windows refused the full target on at least one display (no extended gamma range).</param>
/// <param name="Strength">Smallest share of the target (0..1) a display accepted; 1 = everything applied.</param>
/// <param name="Unsupported">No display accepted any ramp (driver, virtual or remote display).</param>
public readonly record struct GammaResult(int DisplayCount, bool Limited, double Strength, bool Unsupported);

/// <summary>
/// Sets colour targets through the GDI gamma ramp of every display attached to the desktop
/// (<c>SetDeviceGammaRamp</c>, as f.lux does) – one target per display, so monitors can have their own value or none.
/// <list type="bullet">
/// <item>The ramp found at start is kept per display (a calibration stays intact: ramp = original × factors) and restored on exit.</item>
/// <item>Windows refuses ramps far away from the identity unless <c>GdiIcmGammaRange</c> = 256 is set. Then the largest
/// accepted share of the target is found by bisection, cached per display and target and reported as <see cref="GammaResult.Limited"/>.</item>
/// </list>
/// </summary>
public sealed class GammaController : IDisposable
{
    private readonly Dictionary<string, Display> _displays = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public int DisplayCount
    {
        get
        {
            lock (_lock)
            {
                return _displays.Count;
            }
        }
    }

    public IReadOnlyList<DisplayInfo> DisplayInfos
    {
        get
        {
            lock (_lock)
            {
                return _displays.Values.Select(d => d.Info).ToList();
            }
        }
    }

    /// <summary>Re-enumerates the displays (start, display change). New displays get their original ramp captured.</summary>
    public void RefreshDisplays()
    {
        lock (_lock)
        {
            RefreshUnlocked();
        }
    }

    /// <summary>Forgets the cached limits (after a display change or a change of the gamma range setting).</summary>
    public void ResetLimits()
    {
        lock (_lock)
        {
            foreach (var d in _displays.Values)
            {
                d.Limit = null;
            }
        }
    }

    /// <summary>Applies the target of every display; <paramref name="targetFor"/> returns neutral for "no filter".</summary>
    public GammaResult Apply(Func<DisplayInfo, RgbFactors> targetFor)
    {
        lock (_lock)
        {
            if (_displays.Count == 0)
            {
                RefreshUnlocked();
            }

            var strength = 1.0;
            var limited = false;
            var anyOk = false;

            foreach (var display in _displays.Values)
            {
                var target = targetFor(display.Info).Rounded();
                if (target.IsNeutral)
                {
                    anyOk |= TrySet(display, RgbFactors.Neutral);
                    continue;
                }

                // Known limit for exactly this target: go straight to the accepted share.
                if (display.Limit is { } known && known.Target == target)
                {
                    if (TrySet(display, RgbFactors.Lerp(RgbFactors.Neutral, target, known.Share)))
                    {
                        anyOk = true;
                        limited = true;
                        strength = Math.Min(strength, known.Share);
                        continue;
                    }
                }

                if (TrySet(display, target))
                {
                    anyOk = true;
                    display.Limit = null;
                    continue;
                }

                var share = FindLargestShare(display, target);
                if (share is { } s)
                {
                    display.Limit = (target, s);
                    TrySet(display, RgbFactors.Lerp(RgbFactors.Neutral, target, s));
                    anyOk = true;
                    limited = true;
                    strength = Math.Min(strength, s);
                }
            }

            return new GammaResult(_displays.Count, limited, strength, _displays.Count > 0 && !anyOk);
        }
    }

    /// <summary>Same target on every display.</summary>
    public GammaResult Apply(RgbFactors target) => Apply(_ => target);

    /// <summary>Puts every display back to the ramp found at start.</summary>
    public void Restore()
    {
        lock (_lock)
        {
            foreach (var display in _displays.Values)
            {
                WithDc(display.Info.GdiName, hdc => NativeMethods.SetDeviceGammaRamp(hdc, display.Original));
            }
        }
    }

    public void Dispose() => Restore();

    private void RefreshUnlocked()
    {
        var current = Displays.Enumerate();
        var keep = new HashSet<string>(current.Select(d => d.GdiName), StringComparer.OrdinalIgnoreCase);
        foreach (var name in _displays.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _displays.Remove(name);
        }

        foreach (var info in current)
        {
            if (_displays.TryGetValue(info.GdiName, out var existing))
            {
                existing.Info = info;
            }
            else
            {
                _displays[info.GdiName] = new Display(info, CaptureOriginal(info.GdiName));
            }
        }
    }

    private static bool TrySet(Display display, RgbFactors factors)
    {
        var ramp = ColorTemperature.BuildRamp(factors, display.Original);
        return WithDc(display.Info.GdiName, hdc => NativeMethods.SetDeviceGammaRamp(hdc, ramp));
    }

    /// <summary>Bisection between "nothing" (always accepted) and the full target – 7 calls, ≈ 1 % precision.</summary>
    private static double? FindLargestShare(Display display, RgbFactors target)
    {
        if (!TrySet(display, RgbFactors.Neutral))
        {
            return null;
        }

        double lo = 0, hi = 1;
        for (var i = 0; i < 7; i++)
        {
            var mid = (lo + hi) / 2;
            if (TrySet(display, RgbFactors.Lerp(RgbFactors.Neutral, target, mid)))
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    private static ushort[] CaptureOriginal(string name)
    {
        var ramp = new ushort[ColorTemperature.RampSize * 3];
        var ok = WithDc(name, hdc => NativeMethods.GetDeviceGammaRamp(hdc, ramp));

        // A warm ramp at start is most likely left over from a crash of a filter tool – use the identity instead.
        return ok && !ColorTemperature.LooksTinted(ramp) ? ramp : ColorTemperature.IdentityRamp();
    }

    private static bool WithDc(string deviceName, Func<IntPtr, bool> action)
    {
        var hdc = NativeMethods.CreateDCW(null, deviceName, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            return action(hdc);
        }
        finally
        {
            NativeMethods.DeleteDC(hdc);
        }
    }

    private sealed class Display(DisplayInfo info, ushort[] original)
    {
        public DisplayInfo Info { get; set; } = info;

        public ushort[] Original { get; } = original;

        /// <summary>Last target that Windows refused and the share of it that was accepted.</summary>
        public (RgbFactors Target, double Share)? Limit { get; set; }
    }
}
