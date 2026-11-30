using System.Windows.Forms;
using Eventide.Core.Input;
using Eventide.Platform.Windows;

namespace Eventide.App.Tray;

/// <summary>
/// Message-only window that owns the global hotkeys (Ctrl+Alt+Shift+E/P/PageUp/PageDown/R). Windows sends WM_HOTKEY to it.
/// Shortcuts already taken by another program are reported in <see cref="Conflicts"/> (shown in the settings).
/// </summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private static readonly IntPtr HwndMessage = new(-3);
    private readonly Dictionary<int, HotkeyAction> _registered = [];
    private bool? _enabled;

    public HotkeyWindow()
    {
        CreateHandle(new CreateParams { Caption = "Eventide.Hotkeys", Parent = HwndMessage });
    }

    public event Action<HotkeyAction>? Pressed;

    public IReadOnlyList<string> Conflicts { get; private set; } = [];

    /// <summary>Registers or removes all shortcuts (only when the switch changed).</summary>
    public void Apply(bool enabled)
    {
        if (_enabled == enabled)
        {
            return;
        }

        _enabled = enabled;
        UnregisterAll();
        if (!enabled)
        {
            Conflicts = [];
            return;
        }

        var conflicts = new List<string>();
        var id = 1;
        foreach (var hotkey in HotkeyMap.All)
        {
            if (GlobalHotkeys.Register(Handle, id, hotkey.VirtualKey))
            {
                _registered[id] = hotkey.Action;
            }
            else
            {
                conflicts.Add(hotkey.Display);
            }

            id++;
        }

        Conflicts = conflicts;
    }

    public void Dispose()
    {
        UnregisterAll();
        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == GlobalHotkeys.WmHotkey && _registered.TryGetValue((int)m.WParam, out var action))
        {
            Pressed?.Invoke(action);
            return;
        }

        base.WndProc(ref m);
    }

    private void UnregisterAll()
    {
        foreach (var id in _registered.Keys)
        {
            GlobalHotkeys.Unregister(Handle, id);
        }

        _registered.Clear();
    }
}
