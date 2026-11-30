using Eventide.Core.Appearance;
using Eventide.Core.Settings;
using Microsoft.Win32;

namespace Eventide.Platform.Windows;

/// <summary>Windows accent colour, Mica support and the installer's start values.</summary>
public static class WindowsAppearance
{
    /// <summary>Installer start values (HKLM, written by the setup); an HKCU value of the same name wins.</summary>
    public const string DefaultsKey = @"SOFTWARE\sksdesign\Eventide\Defaults";

    /// <summary>Mica needs Windows 11 (build 22000).</summary>
    public static bool SupportsMica => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>Windows setting "Transparency effects" (Personalisation › Colours); missing value = on.</summary>
    public static bool TransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("EnableTransparency") is not int value || value != 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }

    /// <summary>Current Windows accent colour ("#RRGGBB"), null if unknown.</summary>
    public static string? WindowsAccent()
    {
        try
        {
            using var accent = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");

            // AccentPalette: 8 × RGBA, entry 3 = SystemAccentColor.
            if (accent?.GetValue("AccentPalette") is byte[] palette && palette.Length >= 16)
            {
                return new Rgb(palette[12], palette[13], palette[14]).Hex;
            }

            // Fallback: DWM accent (ABGR).
            using var dwm = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (dwm?.GetValue("AccentColor") is int abgr)
            {
                return new Rgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16)).Hex;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // fall through
        }

        return null;
    }

    /// <summary>Accent of the settings: Windows accent (if switched on and readable) or the own colour.</summary>
    public static string EffectiveAccent(EventideSettings settings) =>
        settings.UseWindowsAccent && WindowsAccent() is { } windows ? windows : settings.AccentColor;

    /// <summary>Applies the installer start values to <paramref name="settings"/> (see <see cref="SettingsStore.InstallerDefaults"/>).</summary>
    public static void ApplyInstallerDefaults(EventideSettings settings)
    {
        Read(Registry.LocalMachine, settings);
        Read(Registry.CurrentUser, settings);
    }

    private static void Read(RegistryKey hive, EventideSettings settings)
    {
        try
        {
            using var key = hive.OpenSubKey(DefaultsKey);
            if (key is null)
            {
                return;
            }

            if (key.GetValue("Theme") is string theme && Enum.TryParse<AppTheme>(theme, true, out var t))
            {
                settings.Theme = t;
            }

            if (key.GetValue("UseWindowsAccent") is int accent)
            {
                settings.UseWindowsAccent = accent != 0;
            }

            if (key.GetValue("Transparency") is int transparency)
            {
                settings.Transparency = transparency != 0;
            }

            if (key.GetValue("ShowHints") is int hints)
            {
                settings.ShowHints = hints != 0;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // no start values
        }
    }
}
