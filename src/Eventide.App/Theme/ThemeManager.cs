using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Eventide.Core.Appearance;
using Eventide.Core.Settings;
using Eventide.Platform.Windows;

namespace Eventide.App.Theme;

/// <summary>
/// Applies theme, accent and transparency to the settings window at runtime: every colour token is a resource
/// in <c>Application.Resources</c> (they win over Colors.axaml and the Fluent theme), referenced with DynamicResource.
/// Also covers the Fluent control brushes (dropdown lists, text boxes, time picker, switches, sliders, tooltips).
/// </summary>
internal static class ThemeManager
{
    private static AppTheme _theme = AppTheme.Dark;
    private static bool _transparency;
    private static bool _useWindowsAccent = true;
    private static string _accent = ThemePalettes.DefaultAccent;
    private static Window? _window;
    private static bool _hooked;
    private static ResourceDictionary? _themeResources;
    private static ImageBrush? _logoMask;

    /// <summary>Palette in use (after a fallback to opaque when Mica is not available).</summary>
    public static ThemePalette Current { get; private set; } = ThemePalettes.Build(AppTheme.Dark, ThemePalettes.DefaultAccent, false);

    public static event Action? Changed;

    /// <summary>Mica can be used here (Windows 11); else the switch is shown disabled.</summary>
    public static bool SupportsTransparency => WindowsAppearance.SupportsMica;

    /// <summary>Accent in use (Windows accent or own colour).</summary>
    public static string EffectiveAccent =>
        _useWindowsAccent && WindowsAppearance.WindowsAccent() is { } windows ? windows : _accent;

    public static void Apply(EventideSettings settings)
    {
        _theme = settings.Theme;
        _transparency = settings.Transparency;
        _useWindowsAccent = settings.UseWindowsAccent;
        _accent = settings.AccentColor;
        HookPlatform();
        Refresh();
    }

    /// <summary>The main window: gets Mica (if switched on) and follows the actual transparency level.</summary>
    public static void Attach(Window window)
    {
        _window = window;
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == TopLevel.ActualTransparencyLevelProperty)
            {
                Refresh();
            }
        };
        Refresh();
    }

    private static void HookPlatform()
    {
        if (_hooked || Application.Current?.PlatformSettings is not { } platform)
        {
            return;
        }

        // Windows accent or light / dark mode changed while the window is open.
        _hooked = true;
        platform.ColorValuesChanged += (_, _) => Refresh();
    }

    private static void Refresh()
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        // Windows 11 and Windows "Transparency effects" on (Avalonia only checks the build).
        var wantMica = _transparency && SupportsTransparency && WindowsAppearance.TransparencyEnabled();
        if (_window is not null)
        {
            var hint = wantMica
                ? new[] { WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None }
                : new[] { WindowTransparencyLevel.None };
            if (!_window.TransparencyLevelHint.SequenceEqual(hint))
            {
                _window.TransparencyLevelHint = hint;
            }
        }

        // Only transparent when Windows really gives a material (Windows setting "Transparency effects" may be off).
        var active = wantMica && _window is not null && _window.ActualTransparencyLevel != WindowTransparencyLevel.None;
        var palette = ThemePalettes.Build(_theme, EffectiveAccent, active);
        Current = palette;

        app.RequestedThemeVariant = palette.IsLight ? ThemeVariant.Light : ThemeVariant.Dark;
        SetResources(app, palette);
        UpdateFluentPalette(app, palette);

        if (_window is not null)
        {
            _window.Background = new SolidColorBrush(C(palette.Window));
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// All tokens go into one dictionary that replaces the previous one as a whole (one change notification
    /// instead of one per brush). Merged last, so it wins over Colors.axaml.
    /// </summary>
    private static void SetResources(Application app, ThemePalette p)
    {
        var r = new ResourceDictionary();
        void B(string key, Rgb color) => r[key] = new SolidColorBrush(C(color));

        // Eventide tokens
        B("BrushWindow", p.Window);
        B("BrushBgOpaque", p.BgOpaque);
        B("BrushBgApp", p.BgApp);
        B("BrushBgSidebar", p.BgSidebar);
        B("BrushFooter", p.Footer);
        B("BrushSurfaceCard", p.SurfaceCard);
        B("BrushSurfaceRaised", p.SurfaceRaised);
        B("BrushSurfaceHover", p.SurfaceHover);
        B("BrushBorder", p.Border);
        B("BrushAccent", p.Accent);
        B("BrushAccentHover", p.AccentHover);
        B("BrushAccentPressed", p.AccentPressed);
        B("BrushAccentSoft", p.AccentSoft);
        B("BrushOnAccent", p.OnAccent);
        B("BrushHighlight", p.Highlight);
        B("BrushTextPrimary", p.TextPrimary);
        B("BrushTextSecondary", p.TextSecondary);
        B("BrushTextDisabled", p.TextDisabled);
        B("BrushWarning", p.Warning);
        B("BrushWarningSoft", p.WarningSoft);
        B("BrushInfo", p.Info);
        B("BrushInfoSoft", p.InfoSoft);
        B("BrushDanger", p.Danger);
        B("BrushDangerSoft", p.DangerSoft);
        B("BrushDangerHover", p.DangerHover);
        B("BrushLogo", p.Logo);
        B("BrushLogoNeutral", p.LogoNeutral);
        B("BrushDropDown", p.DropDown);
        B("BrushDropDownHover", p.DropDownHover);
        r["BrushHero"] = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(C(p.HeroStart), 0), new GradientStop(C(p.HeroEnd), 1) },
        };
        r["BrushLogoMask"] = _logoMask ??= LogoMask();

        // Accent colours of the Fluent theme (focus, selection, check marks)
        r["SystemAccentColor"] = C(p.Accent);
        r["SystemAccentColorLight1"] = C(p.AccentHover);
        r["SystemAccentColorLight2"] = C(p.Accent.Mix(Rgb.White, 0.3));
        r["SystemAccentColorLight3"] = C(p.Accent.Mix(Rgb.White, 0.45));
        r["SystemAccentColorDark1"] = C(p.AccentPressed);
        r["SystemAccentColorDark2"] = C(p.Accent.Mix(Rgb.Black, 0.3));
        r["SystemAccentColorDark3"] = C(p.Accent.Mix(Rgb.Black, 0.45));

        // Dropdown lists (ComboBox): field and popup follow the theme, selection in accent
        var popupSelected = p.DropDown.Mix(p.Accent, p.IsLight ? 0.16 : 0.22);
        B("ComboBoxBackground", p.SurfaceRaised);
        B("ComboBoxBackgroundPointerOver", p.SurfaceHover);
        B("ComboBoxBackgroundPressed", p.SurfaceHover);
        B("ComboBoxBackgroundDisabled", p.SurfaceRaised);
        B("ComboBoxBackgroundUnfocused", p.SurfaceRaised);
        B("ComboBoxBorderBrush", p.Border);
        B("ComboBoxBorderBrushPointerOver", p.Border);
        B("ComboBoxBorderBrushPressed", p.Accent);
        B("ComboBoxBorderBrushDisabled", p.Border);
        B("ComboBoxForeground", p.TextPrimary);
        B("ComboBoxForegroundDisabled", p.TextDisabled);
        B("ComboBoxPlaceHolderForeground", p.TextSecondary);
        B("ComboBoxDropDownGlyphForeground", p.TextSecondary);
        B("ComboBoxDropDownGlyphForegroundDisabled", p.TextDisabled);
        B("ComboBoxDropDownBackground", p.DropDown);
        B("ComboBoxDropDownBorderBrush", p.Border);
        B("ComboBoxDropDownForeground", p.TextPrimary);
        B("ComboBoxItemForeground", p.TextPrimary);
        B("ComboBoxItemForegroundPointerOver", p.TextPrimary);
        B("ComboBoxItemForegroundPressed", p.TextPrimary);
        B("ComboBoxItemForegroundSelected", p.TextPrimary);
        B("ComboBoxItemForegroundSelectedPointerOver", p.TextPrimary);
        B("ComboBoxItemForegroundSelectedPressed", p.TextPrimary);
        B("ComboBoxItemForegroundDisabled", p.TextDisabled);
        B("ComboBoxItemBackgroundPointerOver", p.DropDownHover);
        B("ComboBoxItemBackgroundPressed", p.DropDownHover);
        B("ComboBoxItemBackgroundSelected", popupSelected);
        B("ComboBoxItemBackgroundSelectedPointerOver", popupSelected.Mix(p.Accent, 0.08));
        B("ComboBoxItemBackgroundSelectedPressed", popupSelected.Mix(p.Accent, 0.12));

        // Text boxes and number fields
        B("TextControlBackground", p.SurfaceRaised);
        B("TextControlBackgroundPointerOver", p.SurfaceHover);
        B("TextControlBackgroundFocused", p.DropDown);
        B("TextControlBackgroundDisabled", p.SurfaceRaised);
        B("TextControlBorderBrush", p.Border);
        B("TextControlBorderBrushPointerOver", p.Border);
        B("TextControlBorderBrushFocused", p.Accent);
        B("TextControlBorderBrushDisabled", p.Border);
        B("TextControlForeground", p.TextPrimary);
        B("TextControlForegroundPointerOver", p.TextPrimary);
        B("TextControlForegroundFocused", p.TextPrimary);
        B("TextControlForegroundDisabled", p.TextDisabled);
        B("TextControlPlaceholderForeground", p.TextSecondary);
        B("TextControlPlaceholderForegroundPointerOver", p.TextSecondary);
        B("TextControlPlaceholderForegroundFocused", p.TextSecondary);
        B("TextControlPlaceholderForegroundDisabled", p.TextDisabled);
        B("TextControlSelectionHighlightColor", p.Accent.WithAlpha(0x66));
        B("TextControlButtonForeground", p.TextSecondary);
        B("TextControlButtonForegroundPointerOver", p.Accent);

        // Popups: flyouts, time picker, tooltips
        B("FlyoutPresenterBackground", p.DropDown);
        B("FlyoutBorderThemeBrush", p.Border);
        B("MenuFlyoutPresenterBackground", p.DropDown);
        B("MenuFlyoutPresenterBorderBrush", p.Border);
        B("MenuFlyoutItemBackgroundPointerOver", p.DropDownHover);
        B("TimePickerFlyoutPresenterBackground", p.DropDown);
        B("TimePickerFlyoutPresenterBorderBrush", p.Border);
        B("TimePickerFlyoutPresenterHighlightFill", popupSelected);
        B("TimePickerButtonBackground", p.SurfaceRaised);
        B("TimePickerButtonBackgroundPointerOver", p.SurfaceHover);
        B("TimePickerButtonBackgroundPressed", p.SurfaceHover);
        B("TimePickerButtonBorderBrush", p.Border);
        B("TimePickerButtonBorderBrushPointerOver", p.Border);
        B("TimePickerButtonForeground", p.TextPrimary);
        B("TimePickerButtonForegroundPointerOver", p.TextPrimary);
        B("TimePickerSpacerFill", p.Border);
        B("DateTimePickerFlyoutButtonBackground", p.DropDown);
        B("DateTimePickerFlyoutButtonBackgroundPointerOver", p.DropDownHover);
        B("DateTimePickerFlyoutButtonBackgroundPressed", p.DropDownHover);
        B("DateTimePickerFlyoutButtonBorderBrush", p.Border);
        B("LoopingSelectorItemBackgroundPointerOver", p.DropDownHover);
        B("ToolTipBackground", p.DropDown);
        B("ToolTipForeground", p.TextPrimary);
        B("ToolTipBorderBrush", p.Border);

        // Switches, sliders, radio buttons, check boxes: accent, knob / glyph in the on-accent colour
        B("ToggleSwitchFillOn", p.Accent);
        B("ToggleSwitchFillOnPointerOver", p.AccentHover);
        B("ToggleSwitchFillOnPressed", p.AccentPressed);
        B("ToggleSwitchStrokeOn", p.Accent);
        B("ToggleSwitchStrokeOnPointerOver", p.AccentHover);
        B("ToggleSwitchKnobFillOn", p.OnAccent);
        B("ToggleSwitchKnobFillOnPointerOver", p.OnAccent);
        B("ToggleSwitchKnobFillOnPressed", p.OnAccent);
        B("ToggleSwitchFillOnDisabled", p.SurfaceHover);
        B("ToggleSwitchStrokeOff", p.TextSecondary);
        B("ToggleSwitchStrokeOffPointerOver", p.TextPrimary);
        B("ToggleSwitchKnobFillOff", p.TextSecondary);
        B("ToggleSwitchKnobFillOffPointerOver", p.TextPrimary);
        B("SliderTrackValueFill", p.Accent);
        B("SliderTrackValueFillPointerOver", p.AccentHover);
        B("SliderTrackValueFillPressed", p.AccentPressed);
        B("SliderThumbBackground", p.Accent);
        B("SliderThumbBackgroundPointerOver", p.AccentHover);
        B("SliderThumbBackgroundPressed", p.AccentPressed);
        B("SliderTrackFill", p.SurfaceHover);
        B("SliderTrackFillPointerOver", p.SurfaceHover);
        B("SliderTrackFillPressed", p.SurfaceHover);
        B("RadioButtonCheckGlyphFill", p.OnAccent);
        B("CheckBoxCheckGlyphForegroundChecked", p.OnAccent);
        B("CheckBoxCheckBackgroundFillChecked", p.Accent);
        B("CheckBoxCheckBackgroundStrokeChecked", p.Accent);

        var merged = app.Resources.MergedDictionaries;
        var index = _themeResources is null ? -1 : merged.IndexOf(_themeResources);
        if (index >= 0)
        {
            merged[index] = r;
        }
        else
        {
            merged.Add(r);
        }

        _themeResources = r;
    }

    /// <summary>Fluent palettes (Dark / Light) follow too, for controls without own overrides.</summary>
    private static void UpdateFluentPalette(Application app, ThemePalette p)
    {
        var fluent = app.Styles.OfType<FluentTheme>().FirstOrDefault();
        var variant = p.IsLight ? ThemeVariant.Light : ThemeVariant.Dark;
        if (fluent is null || !fluent.Palettes.TryGetValue(variant, out var palette))
        {
            return;
        }

        palette.Accent = C(p.Accent);
        palette.RegionColor = C(p.BgOpaque);
        palette.AltHigh = C(p.BgOpaque);
        palette.ListLow = C(p.SurfaceRaised);
        palette.ListMedium = C(p.SurfaceHover);
        palette.ChromeMediumLow = C(p.DropDown);
        palette.ChromeMedium = C(p.SurfaceRaised);
        palette.ChromeLow = C(p.BgOpaque.Mix(Rgb.Black, p.IsLight ? 0.04 : 0.12));
        palette.ChromeAltLow = C(p.TextPrimary);
        palette.BaseHigh = C(p.TextPrimary);
    }

    /// <summary>Shape of the logo (alpha of the PNG), coloured by BrushLogo through an opacity mask.</summary>
    private static ImageBrush LogoMask()
    {
        using var stream = AssetLoader.Open(new Uri("avares://Eventide/Assets/logo-accent.png"));
        return new ImageBrush { Source = new Bitmap(stream), Stretch = Stretch.Uniform };
    }

    private static Color C(Rgb c) => Color.FromArgb(c.A, c.R, c.G, c.B);
}
