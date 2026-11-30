using System.Runtime.InteropServices;

namespace Eventide.Platform.Windows;

/// <summary>A monitor attached to the desktop.</summary>
/// <param name="GdiName">GDI device name ("\\.\DISPLAY1") – used for the gamma ramp, changes with the port.</param>
/// <param name="Key">Stable identifier (monitor device path, falls back to the GDI name) – key of the per-monitor settings.</param>
/// <param name="FriendlyName">Name from the monitor's EDID ("DELL U2723QE"), falls back to "Display 1".</param>
public sealed record DisplayInfo(string GdiName, string Key, string FriendlyName);

public static class Displays
{
    /// <summary>All monitors attached to the desktop, in Windows order.</summary>
    public static IReadOnlyList<DisplayInfo> Enumerate()
    {
        var names = TargetNamesBySource();
        var list = new List<DisplayInfo>();
        var device = NewDevice();
        for (uint i = 0; NativeMethods.EnumDisplayDevicesW(null, i, ref device, 0); i++)
        {
            if ((device.StateFlags & NativeMethods.DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) != 0 && !string.IsNullOrEmpty(device.DeviceName))
            {
                var gdi = device.DeviceName;
                var number = gdi.Replace(@"\\.\DISPLAY", string.Empty, StringComparison.OrdinalIgnoreCase);
                if (names.TryGetValue(gdi, out var target) && !string.IsNullOrWhiteSpace(target.Path))
                {
                    var friendly = string.IsNullOrWhiteSpace(target.Name) ? $"Display {number}" : $"{target.Name} ({number})";
                    list.Add(new DisplayInfo(gdi, target.Path, friendly));
                }
                else
                {
                    list.Add(new DisplayInfo(gdi, gdi, $"Display {number}"));
                }
            }

            device = NewDevice();
        }

        return list;
    }

    private static NativeMethods.DISPLAY_DEVICE NewDevice() =>
        new() { cb = Marshal.SizeOf<NativeMethods.DISPLAY_DEVICE>() };

    /// <summary>GDI source name → (EDID name, device path) via the display configuration API.</summary>
    private static Dictionary<string, (string Name, string Path)> TargetNamesBySource()
    {
        var result = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (NativeMethods.GetDisplayConfigBufferSizes(NativeMethods.QDC_ONLY_ACTIVE_PATHS, out var pathCount, out var modeCount) != 0)
            {
                return result;
            }

            var paths = new NativeMethods.DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new NativeMethods.DISPLAYCONFIG_MODE_INFO[modeCount];
            if (NativeMethods.QueryDisplayConfig(NativeMethods.QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0)
            {
                return result;
            }

            for (var i = 0; i < pathCount; i++)
            {
                var source = new NativeMethods.DISPLAYCONFIG_SOURCE_DEVICE_NAME
                {
                    header = new NativeMethods.DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = NativeMethods.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                        size = (uint)Marshal.SizeOf<NativeMethods.DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
                        adapterId = paths[i].sourceAdapterId,
                        id = paths[i].sourceId,
                    },
                };
                var target = new NativeMethods.DISPLAYCONFIG_TARGET_DEVICE_NAME
                {
                    header = new NativeMethods.DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = NativeMethods.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                        size = (uint)Marshal.SizeOf<NativeMethods.DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                        adapterId = paths[i].targetAdapterId,
                        id = paths[i].targetId,
                    },
                };

                if (NativeMethods.DisplayConfigGetSourceName(ref source) == 0
                    && NativeMethods.DisplayConfigGetTargetName(ref target) == 0
                    && !string.IsNullOrEmpty(source.viewGdiDeviceName))
                {
                    // Several targets on one source (clone mode): the first one names it.
                    result.TryAdd(source.viewGdiDeviceName, (target.monitorFriendlyDeviceName?.Trim() ?? string.Empty, target.monitorDevicePath ?? string.Empty));
                }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            // older Windows / unusual driver: GDI names only
        }

        return result;
    }
}
