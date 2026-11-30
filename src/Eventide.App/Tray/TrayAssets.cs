using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Eventide.Core.Appearance;
using Eventide.Platform.Windows;

namespace Eventide.App.Tray;

public enum TrayIconState
{
    On,
    Off,
    Paused,
}

/// <summary>
/// Embedded tray icons (per state and taskbar theme) and menu images, tinted at runtime:
/// menu icons in the theme's icon colour or the accent, the "on" part of the tray icon in the accent.
/// </summary>
internal sealed class TrayAssets : IDisposable
{
    // Colours of the "on" / "off" parts in the embedded tray icons (see docs/nfo/IMAGES.md).
    private static readonly Rgb EmbeddedOff = Rgb.Parse("#8E96A3");
    private static readonly Rgb EmbeddedOffLight = Rgb.Parse("#646C78");

    private readonly Dictionary<string, Icon> _icons = [];
    private readonly List<Icon> _retired = [];
    private readonly Dictionary<string, Bitmap> _images = [];
    private Rgb _menuIcon = Rgb.Parse("#C5C5C5");
    private Rgb _menuAccent = Rgb.Parse(ThemePalettes.DefaultAccent);
    private Rgb _accent = Rgb.Parse(ThemePalettes.DefaultAccent);

    /// <summary>New theme / accent: menu images are re-tinted in place (items keep their image objects), icons rebuilt.</summary>
    public void SetColors(Rgb menuIcon, Rgb menuAccent, Rgb accent)
    {
        _menuIcon = menuIcon;
        _menuAccent = menuAccent;
        _accent = accent;
        foreach (var (key, image) in _images)
        {
            Tint(image, key.EndsWith("-accent.png", StringComparison.Ordinal) ? _menuAccent : _menuIcon);
        }

        ClearIcons();
    }

    public Icon TrayIcon(TrayIconState state)
    {
        var light = SystemState.IsTaskbarLight();
        var name = $"tray-{state.ToString().ToLowerInvariant()}-{(light ? "light" : "dark")}.ico";
        if (_icons.TryGetValue(name, out var cached))
        {
            return cached;
        }

        using var stream = Open(name);

        // Frame matching the small icon size of the current DPI (16, 20, 24, 32 …).
        using var embedded = new Icon(stream, SystemInformation.SmallIconSize);
        Icon icon;
        if (state != TrayIconState.Off)
        {
            // Accent readable on the taskbar (dark ≈ #202020, light ≈ #F3F3F3).
            var accent = _accent.EnsureContrast(Rgb.Parse(light ? "#F3F3F3" : "#202020"), 3.0);
            using var bitmap = embedded.ToBitmap();
            TintAccentPart(bitmap, light ? EmbeddedOffLight : EmbeddedOff, accent, all: state == TrayIconState.On);
            icon = ToIcon(bitmap);
        }
        else
        {
            icon = (Icon)embedded.Clone();
        }

        _icons[name] = icon;
        return icon;
    }

    /// <summary>Menu image (32 px PNG, drawn scaled by the renderer); <paramref name="accent"/> = accent variant.</summary>
    public Image MenuImage(string name, bool accent = false)
    {
        var key = accent ? $"menu.{name}-accent.png" : $"menu.{name}.png";
        if (!_images.TryGetValue(key, out var image))
        {
            using var stream = Open(key);
            using var loaded = Image.FromStream(stream);
            image = new Bitmap(loaded);
            Tint(image, accent ? _menuAccent : _menuIcon);
            _images[key] = image;
        }

        return image;
    }

    /// <summary>
    /// Theme, accent or DPI changed: rebuild the icons on next use. The current icons may still be shown by the
    /// NotifyIcon, so they are disposed only at the next clear (by then the new icon is assigned).
    /// </summary>
    public void ClearIcons()
    {
        foreach (var icon in _retired)
        {
            icon.Dispose();
        }

        _retired.Clear();
        _retired.AddRange(_icons.Values);
        _icons.Clear();
    }

    public void Dispose()
    {
        ClearIcons();
        ClearIcons();
        foreach (var image in _images.Values)
        {
            image.Dispose();
        }

        _images.Clear();
    }

    /// <summary>All pixels get <paramref name="color"/>, alpha (the shape) stays.</summary>
    private static void Tint(Bitmap bitmap, Rgb color) =>
        Pixels(bitmap, (ref int argb) => argb = (argb & unchecked((int)0xFF000000)) | (color.R << 16) | (color.G << 8) | color.B);

    /// <summary>Pixels that are not the grey "off" colour (the accent part) – or all of them – get the accent.</summary>
    private static void TintAccentPart(Bitmap bitmap, Rgb off, Rgb accent, bool all)
    {
        var rgb = (accent.R << 16) | (accent.G << 8) | accent.B;
        Pixels(bitmap, (ref int argb) =>
        {
            if ((argb >>> 24) == 0)
            {
                return;
            }

            var r = (argb >> 16) & 0xFF;
            var g = (argb >> 8) & 0xFF;
            var b = argb & 0xFF;
            var isOff = Math.Abs(r - off.R) + Math.Abs(g - off.G) + Math.Abs(b - off.B) < 60;
            if (all || !isOff)
            {
                argb = (argb & unchecked((int)0xFF000000)) | rgb;
            }
        });
    }

    private delegate void PixelAction(ref int argb);

    private static void Pixels(Bitmap bitmap, PixelAction action)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            var pixels = new int[data.Stride / 4 * data.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            for (var i = 0; i < pixels.Length; i++)
            {
                action(ref pixels[i]);
            }

            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    /// <summary>Bitmap → icon that owns its handle (the temporary GDI handle is released at once).</summary>
    private static Icon ToIcon(Bitmap bitmap)
    {
        var handle = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(handle);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);

    private static Stream Open(string name) =>
        typeof(TrayAssets).Assembly.GetManifestResourceStream("Eventide.Assets." + name)
        ?? throw new InvalidOperationException("Missing embedded resource: " + name);
}
