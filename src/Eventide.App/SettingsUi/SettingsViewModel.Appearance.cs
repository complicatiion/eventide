using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eventide.App.Theme;
using Eventide.Core.Appearance;
using Eventide.Core.Ipc;
using Eventide.Core.Localization;
using Eventide.Core.Settings;

namespace Eventide.App.SettingsUi;

/// <summary>v0.0.6: theme, transparency, accent colour and hints (all saved immediately).</summary>
public sealed partial class SettingsViewModel
{
    private bool _appearanceLoading;

    /// <summary>Theme list in the order of <see cref="AppTheme"/>.</summary>
    public IReadOnlyList<ThemeOption> Themes { get; } =
    [
        new ThemeOption(AppTheme.Dark, "ThemeDark", "#202020", "#2B2B2B"),
        new ThemeOption(AppTheme.Light, "ThemeLight", "#F3F3F3", "#FFFFFF"),
        new ThemeOption(AppTheme.Eventide, "ThemeEventide", "#202734", "#B7D894"),
    ];

    [ObservableProperty]
    private int _themeIndex;

    [ObservableProperty]
    private bool _transparency;

    [ObservableProperty]
    private bool _useWindowsAccent;

    [ObservableProperty]
    private string _accentText = string.Empty;

    [ObservableProperty]
    private bool _showHints;

    public IReadOnlyList<AccentSwatch> AccentSwatches { get; } = ThemePalettes.AccentPresets.Select(h => new AccentSwatch(h)).ToList();

    public bool CanUseTransparency => ThemeManager.SupportsTransparency;

    /// <summary>Switch locked: Windows 10 or transparency effects switched off in Windows (reason shown below the title).</summary>
    public bool TransparencyLocked => !CanUseTransparency || !Platform.Windows.WindowsAppearance.TransparencyEnabled();

    public string TransparencyDesc => Loc.T(!CanUseTransparency ? "TransUnsupported" : "TransWindowsOff");

    /// <summary>Accent in use, as text for the pill (e.g. "#0078D4").</summary>
    public string AccentInUse => ThemeManager.Current.Accent.Hex;

    public IBrush AccentInUseBrush => new SolidColorBrush(Color.Parse(ThemeManager.Current.Accent.Hex));

    private void InitAppearance()
    {
        LoadAppearance(_saved);
        ThemeManager.Changed += () =>
        {
            OnPropertyChanged(nameof(AccentInUse));
            OnPropertyChanged(nameof(AccentInUseBrush));
        };
    }

    private void LoadAppearance(EventideSettings s)
    {
        _appearanceLoading = true;
        try
        {
            ThemeIndex = (int)s.Theme;
            Transparency = s.Transparency;
            UseWindowsAccent = s.UseWindowsAccent;
            AccentText = s.AccentColor;
            ShowHints = s.ShowHints;
            MarkSwatch(s.AccentColor);
        }
        finally
        {
            _appearanceLoading = false;
        }
    }

    partial void OnThemeIndexChanged(int value)
    {
        if (value >= 0 && value < Themes.Count)
        {
            SaveAppearance(s => s.Theme = Themes[value].Theme);
        }
    }

    partial void OnTransparencyChanged(bool value) => SaveAppearance(s => s.Transparency = value);

    partial void OnUseWindowsAccentChanged(bool value) => SaveAppearance(s => s.UseWindowsAccent = value);

    partial void OnShowHintsChanged(bool value) => SaveAppearance(s => s.ShowHints = value);

    /// <summary>Hex input: only complete, valid colours are taken over.</summary>
    partial void OnAccentTextChanged(string value)
    {
        if (Rgb.TryParse(value, out var color) && (value ?? string.Empty).Trim().TrimStart('#').Length == 6)
        {
            SetAccent(color.Hex);
        }
    }

    [RelayCommand]
    private void SelectAccent(AccentSwatch? swatch)
    {
        if (swatch is null)
        {
            return;
        }

        AccentText = swatch.Hex; // also saves (OnAccentTextChanged)
    }

    private void SetAccent(string hex)
    {
        MarkSwatch(hex);
        SaveAppearance(s => s.AccentColor = hex);
    }

    private void MarkSwatch(string hex)
    {
        foreach (var swatch in AccentSwatches)
        {
            swatch.IsSelected = string.Equals(swatch.Hex, hex, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void SaveAppearance(Action<EventideSettings> change)
    {
        if (_appearanceLoading)
        {
            return;
        }

        _saved = _store.Update(change);
        ThemeManager.Apply(_saved);
        _ = TrayClient.SendAsync(new TrayRequest(TrayCommand.Reload));
    }

    private void RefreshAppearanceTexts()
    {
        foreach (var theme in Themes)
        {
            theme.Refresh();
        }

        OnPropertyChanged(nameof(TransparencyDesc));
        OnPropertyChanged(nameof(TransparencyLocked));
    }
}

/// <summary>Entry of the theme dropdown: name and two preview colours.</summary>
public sealed class ThemeOption(AppTheme theme, string key, string background, string surface) : ObservableObject
{
    public AppTheme Theme { get; } = theme;

    public string Name => Loc.T(key);

    public IBrush Background { get; } = new SolidColorBrush(Color.Parse(background));

    public IBrush Surface { get; } = new SolidColorBrush(Color.Parse(surface));

    public void Refresh() => OnPropertyChanged(nameof(Name));
}

/// <summary>One colour of the accent choice.</summary>
public sealed partial class AccentSwatch(string hex) : ObservableObject
{
    public string Hex { get; } = hex;

    public IBrush Brush { get; } = new SolidColorBrush(Color.Parse(hex));

    [ObservableProperty]
    private bool _isSelected;
}
