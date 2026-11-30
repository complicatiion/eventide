using System.Diagnostics;
using System.Text;

namespace Eventide.Platform.Windows;

/// <summary>What is in front right now (automatic pause).</summary>
public readonly record struct ForegroundInfo(string? ProcessName, bool IsFullscreen);

public static class Foreground
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
    };

    private static uint _cachedPid;
    private static string? _cachedName;

    public static ForegroundInfo Get()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero || hwnd == NativeMethods.GetShellWindow() || hwnd == NativeMethods.GetDesktopWindow())
        {
            return default;
        }

        var cls = new StringBuilder(256);
        _ = NativeMethods.GetClassNameW(hwnd, cls, cls.Capacity);
        if (ShellClasses.Contains(cls.ToString()))
        {
            return default;
        }

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return new ForegroundInfo(ProcessName(pid), IsFullscreen(hwnd));
    }

    /// <summary>Window covers its whole monitor (games, videos, presentations).</summary>
    private static bool IsFullscreen(IntPtr hwnd)
    {
        if (!NativeMethods.GetWindowRect(hwnd, out var window))
        {
            return false;
        }

        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (monitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            return false;
        }

        var m = info.rcMonitor;
        return window.Left <= m.Left && window.Top <= m.Top && window.Right >= m.Right && window.Bottom >= m.Bottom;
    }

    private static string? ProcessName(uint pid)
    {
        if (pid == 0)
        {
            return null;
        }

        if (pid == _cachedPid)
        {
            return _cachedName;
        }

        try
        {
            using var process = Process.GetProcessById((int)pid);
            _cachedName = process.ProcessName.ToLowerInvariant() + ".exe";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _cachedName = null;
        }

        _cachedPid = pid;
        return _cachedName;
    }
}
