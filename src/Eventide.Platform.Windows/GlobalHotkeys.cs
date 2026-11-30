namespace Eventide.Platform.Windows;

/// <summary>RegisterHotKey / UnregisterHotKey for a window handle owned by the caller (WM_HOTKEY goes to that window).</summary>
public static class GlobalHotkeys
{
    public const int WmHotkey = NativeMethods.WM_HOTKEY;

    /// <summary>Ctrl+Alt+Shift+<paramref name="virtualKey"/>, no auto-repeat. False = already used by another program.</summary>
    public static bool Register(IntPtr hwnd, int id, int virtualKey) =>
        NativeMethods.RegisterHotKey(hwnd, id, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT, (uint)virtualKey);

    public static void Unregister(IntPtr hwnd, int id) => NativeMethods.UnregisterHotKey(hwnd, id);
}
