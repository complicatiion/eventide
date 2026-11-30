namespace Eventide.Core.Input;

public enum HotkeyAction
{
    Toggle,
    Pause,
    Warmer,
    Cooler,
    RedMode,
}

/// <summary>One global shortcut (modifiers are Ctrl + Alt + Shift for all of them).</summary>
public sealed record Hotkey(HotkeyAction Action, int VirtualKey, string KeyName, string LabelKey)
{
    public string Display => "Ctrl+Alt+Shift+" + KeyName;
}

/// <summary>The global shortcuts of Eventide (can be switched off in the settings).</summary>
public static class HotkeyMap
{
    public static readonly IReadOnlyList<Hotkey> All =
    [
        new(HotkeyAction.Toggle, 0x45, "E", "HkToggle"),
        new(HotkeyAction.Pause, 0x50, "P", "HkPause"),
        new(HotkeyAction.Warmer, 0x22, "PageDown", "HkWarmer"),
        new(HotkeyAction.Cooler, 0x21, "PageUp", "HkCooler"),
        new(HotkeyAction.RedMode, 0x52, "R", "HkRed"),
    ];
}
