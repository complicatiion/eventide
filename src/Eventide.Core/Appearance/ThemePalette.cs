namespace Eventide.Core.Appearance;

/// <summary>Design of the settings window and the tray menu.</summary>
public enum AppTheme
{
    /// <summary>Windows 11 dark grey (default).</summary>
    Dark,

    /// <summary>Windows 11 light.</summary>
    Light,

    /// <summary>Own Eventide palette (#202734 · #36415A · #B7D894 · #E0F8C7).</summary>
    Eventide,
}

/// <summary>All colour tokens of one theme + accent (used by the Avalonia window and the Windows Forms tray menu).</summary>
public sealed record ThemePalette
{
    public required AppTheme Theme { get; init; }

    public required bool IsLight { get; init; }

    public required bool Transparent { get; init; }

    /// <summary>Window background (transparent / tinted with Mica, else = <see cref="BgOpaque"/>).</summary>
    public required Rgb Window { get; init; }

    /// <summary>Opaque background (dialogs, Windows 10, transparency off).</summary>
    public required Rgb BgOpaque { get; init; }

    public required Rgb BgApp { get; init; }

    public required Rgb BgSidebar { get; init; }

    public required Rgb Footer { get; init; }

    public required Rgb SurfaceCard { get; init; }

    public required Rgb SurfaceRaised { get; init; }

    public required Rgb SurfaceHover { get; init; }

    public required Rgb Border { get; init; }

    public required Rgb HeroStart { get; init; }

    public required Rgb HeroEnd { get; init; }

    /// <summary>Popups (dropdown lists, flyouts, tooltips, tray menu): always opaque.</summary>
    public required Rgb DropDown { get; init; }

    public required Rgb DropDownHover { get; init; }

    public required Rgb Accent { get; init; }

    public required Rgb AccentHover { get; init; }

    public required Rgb AccentPressed { get; init; }

    /// <summary>Accent tint on a card (selected chips, pills, nav item).</summary>
    public required Rgb AccentSoft { get; init; }

    /// <summary>Text on an accent surface (black or white, whichever has more contrast).</summary>
    public required Rgb OnAccent { get; init; }

    public required Rgb Highlight { get; init; }

    public required Rgb TextPrimary { get; init; }

    public required Rgb TextSecondary { get; init; }

    public required Rgb TextDisabled { get; init; }

    public required Rgb Warning { get; init; }

    public required Rgb WarningSoft { get; init; }

    public required Rgb Info { get; init; }

    public required Rgb InfoSoft { get; init; }

    public required Rgb Danger { get; init; }

    public required Rgb DangerSoft { get; init; }

    public required Rgb DangerHover { get; init; }

    /// <summary>Colour of the sidebar logo.</summary>
    public required Rgb Logo { get; init; }

    /// <summary>Neutral logo (About page): white on dark themes, dark grey on Light.</summary>
    public Rgb LogoNeutral => IsLight ? Rgb.Parse("#1B1B1B") : Rgb.White;

    /// <summary>Colour of the normal (not highlighted) tray menu icons.</summary>
    public required Rgb MenuIcon { get; init; }
}

/// <summary>Builds the palettes; the accent is adapted to the theme so text and marks stay readable.</summary>
public static class ThemePalettes
{
    /// <summary>Eventide's own accent (default of the "own colour" choice).</summary>
    public const string DefaultAccent = "#B7D894";

    /// <summary>Choice of the accent card (own colour).</summary>
    public static readonly IReadOnlyList<string> AccentPresets =
    [
        "#B7D894", "#4CC2FF", "#0078D4", "#8E8CD8", "#E3008C", "#E74856", "#F7630C", "#FFB900",
    ];

    /// <summary>Minimum contrast of the accent against cards (WCAG 3:1 for graphics and large text, a bit more).</summary>
    public const double AccentContrast = 3.2;

    public static ThemePalette Build(AppTheme theme, string? accentHex, bool transparent)
    {
        var accentInput = Rgb.TryParse(accentHex, out var parsed) ? parsed : Rgb.Parse(DefaultAccent);
        return theme switch
        {
            AppTheme.Light => Light(accentInput, transparent),
            AppTheme.Eventide => Eventide(accentInput, transparent),
            _ => Dark(accentInput, transparent),
        };
    }

    /// <summary>Accent made readable on <paramref name="card"/>, with hover / pressed / soft / on-accent variants.</summary>
    private static (Rgb Accent, Rgb Hover, Rgb Pressed, Rgb Soft, Rgb On) Accents(Rgb input, Rgb card, bool light, Rgb darkOnAccent)
    {
        var accent = input.WithAlpha(255).EnsureContrast(card, AccentContrast);
        var hover = light ? accent.Mix(Rgb.Black, 0.12) : accent.Mix(Rgb.White, 0.15);
        var pressed = light ? accent.Mix(Rgb.Black, 0.22) : accent.Mix(Rgb.Black, 0.12);
        var soft = card.Mix(accent, light ? 0.14 : 0.18);
        var on = Rgb.Contrast(accent, darkOnAccent) >= Rgb.Contrast(accent, Rgb.White) ? darkOnAccent : Rgb.White;
        return (accent, hover, pressed, soft, on);
    }

    private static ThemePalette Dark(Rgb input, bool transparent)
    {
        var card = Rgb.Parse("#2B2B2B");
        var (accent, hover, pressed, soft, on) = Accents(input, card, false, Rgb.Parse("#1B1B1B"));
        return new ThemePalette
        {
            Theme = AppTheme.Dark,
            IsLight = false,
            Transparent = transparent,
            BgOpaque = Rgb.Parse("#202020"),
            Window = transparent ? Rgb.Parse("#00000000") : Rgb.Parse("#202020"),
            BgApp = transparent ? Rgb.Parse("#00000000") : Rgb.Parse("#202020"),
            BgSidebar = transparent ? Rgb.Parse("#00000000") : Rgb.Parse("#1C1C1C"),
            Footer = transparent ? Rgb.Parse("#661C1C1C") : Rgb.Parse("#1C1C1C"),
            SurfaceCard = transparent ? card.WithAlpha(0xB3) : card,
            SurfaceRaised = Rgb.Parse("#333333"),
            SurfaceHover = Rgb.Parse("#3B3B3B"),
            Border = transparent ? Rgb.Parse("#26FFFFFF") : Rgb.Parse("#3D3D3D"),
            HeroStart = transparent ? Rgb.Parse("#B3323232") : Rgb.Parse("#323232"),
            HeroEnd = transparent ? Rgb.Parse("#B32B2B2B") : Rgb.Parse("#2B2B2B"),
            DropDown = Rgb.Parse("#2C2C2C"),
            DropDownHover = Rgb.Parse("#383838"),
            Accent = accent,
            AccentHover = hover,
            AccentPressed = pressed,
            AccentSoft = soft,
            OnAccent = on,
            Highlight = Rgb.White,
            TextPrimary = Rgb.White,
            TextSecondary = Rgb.Parse("#C5C5C5"),
            TextDisabled = Rgb.Parse("#7A7A7A"),
            Warning = Rgb.Parse("#F2C46D"),
            WarningSoft = Rgb.Parse("#3A3322"),
            Info = Rgb.Parse("#8FB8E8"),
            InfoSoft = Rgb.Parse("#22303F"),
            Danger = Rgb.Parse("#F28B82"),
            DangerSoft = Rgb.Parse("#45262A"),
            DangerHover = Rgb.Parse("#5A2E33"),
            Logo = Rgb.White,
            MenuIcon = Rgb.Parse("#C5C5C5"),
        };
    }

    private static ThemePalette Light(Rgb input, bool transparent)
    {
        var card = Rgb.White;
        var (accent, hover, pressed, soft, on) = Accents(input, card, true, Rgb.Parse("#1B1B1B"));
        return new ThemePalette
        {
            Theme = AppTheme.Light,
            IsLight = true,
            Transparent = transparent,
            BgOpaque = Rgb.Parse("#F3F3F3"),
            Window = transparent ? Rgb.Parse("#00FFFFFF") : Rgb.Parse("#F3F3F3"),
            BgApp = transparent ? Rgb.Parse("#00FFFFFF") : Rgb.Parse("#F3F3F3"),
            BgSidebar = transparent ? Rgb.Parse("#00FFFFFF") : Rgb.Parse("#EBEBEB"),
            Footer = transparent ? Rgb.Parse("#80F3F3F3") : Rgb.Parse("#EBEBEB"),
            SurfaceCard = transparent ? card.WithAlpha(0xB3) : card,
            SurfaceRaised = Rgb.Parse("#F7F7F7"),
            SurfaceHover = Rgb.Parse("#EAEAEA"),
            Border = transparent ? Rgb.Parse("#1F000000") : Rgb.Parse("#E0E0E0"),
            HeroStart = transparent ? Rgb.Parse("#CCFFFFFF") : Rgb.White,
            HeroEnd = transparent ? Rgb.Parse("#CCF7F7F7") : Rgb.Parse("#F7F7F7"),
            DropDown = Rgb.Parse("#FCFCFC"),
            DropDownHover = Rgb.Parse("#EDEDED"),
            Accent = accent,
            AccentHover = hover,
            AccentPressed = pressed,
            AccentSoft = soft,
            OnAccent = on,
            Highlight = Rgb.Parse("#1B1B1B"),
            TextPrimary = Rgb.Parse("#1B1B1B"),
            TextSecondary = Rgb.Parse("#5A5A5A"),
            TextDisabled = Rgb.Parse("#A3A3A3"),
            Warning = Rgb.Parse("#8A5A00"),
            WarningSoft = Rgb.Parse("#FFF4CE"),
            Info = Rgb.Parse("#005FB8"),
            InfoSoft = Rgb.Parse("#E6F0FA"),
            Danger = Rgb.Parse("#C42B1C"),
            DangerSoft = Rgb.Parse("#FDE7E9"),
            DangerHover = Rgb.Parse("#F9D3D7"),
            Logo = Rgb.Parse("#1B1B1B"),
            MenuIcon = Rgb.Parse("#5A5A5A"),
        };
    }

    private static ThemePalette Eventide(Rgb input, bool transparent)
    {
        var card = Rgb.Parse("#262F40");
        var (accent, hover, pressed, soft, on) = Accents(input, card, false, Rgb.Parse("#1B2130"));

        // Own accent keeps the palette's highlight; any other accent gets a light tint of itself.
        var highlight = accent.Hex.Equals(DefaultAccent, StringComparison.OrdinalIgnoreCase)
            ? Rgb.Parse("#E0F8C7")
            : accent.Mix(Rgb.White, 0.6);
        return new ThemePalette
        {
            Theme = AppTheme.Eventide,
            IsLight = false,
            Transparent = transparent,
            BgOpaque = Rgb.Parse("#202734"),
            Window = transparent ? Rgb.Parse("#99202734") : Rgb.Parse("#202734"),
            BgApp = transparent ? Rgb.Parse("#00202734") : Rgb.Parse("#202734"),
            BgSidebar = transparent ? Rgb.Parse("#661B2130") : Rgb.Parse("#1B2130"),
            Footer = transparent ? Rgb.Parse("#991B2130") : Rgb.Parse("#1B2130"),
            SurfaceCard = transparent ? card.WithAlpha(0xB3) : card,
            SurfaceRaised = Rgb.Parse("#2D3649"),
            SurfaceHover = Rgb.Parse("#36415A"),
            Border = Rgb.Parse("#36415A"),
            HeroStart = transparent ? Rgb.Parse("#B32D3649") : Rgb.Parse("#2D3649"),
            HeroEnd = transparent ? Rgb.Parse("#B3262F40") : Rgb.Parse("#262F40"),
            DropDown = Rgb.Parse("#262F40"),
            DropDownHover = Rgb.Parse("#36415A"),
            Accent = accent,
            AccentHover = hover,
            AccentPressed = pressed,
            AccentSoft = soft,
            OnAccent = on,
            Highlight = highlight,
            TextPrimary = Rgb.Parse("#EEF2F7"),
            TextSecondary = Rgb.Parse("#A9B4C6"),
            TextDisabled = Rgb.Parse("#6E7891"),
            Warning = Rgb.Parse("#F2C46D"),
            WarningSoft = Rgb.Parse("#3A3428"),
            Info = Rgb.Parse("#8FB8E8"),
            InfoSoft = Rgb.Parse("#263247"),
            Danger = Rgb.Parse("#F28B82"),
            DangerSoft = Rgb.Parse("#4A2328"),
            DangerHover = Rgb.Parse("#5A2A30"),
            Logo = accent,
            MenuIcon = Rgb.Parse("#A9B4C6"),
        };
    }
}
