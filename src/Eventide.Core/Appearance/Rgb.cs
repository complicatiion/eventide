using System.Globalization;

namespace Eventide.Core.Appearance;

/// <summary>Colour with alpha (sRGB). Small helper for theme and accent maths.</summary>
public readonly record struct Rgb(byte R, byte G, byte B, byte A = 255)
{
    public static readonly Rgb White = new(255, 255, 255);
    public static readonly Rgb Black = new(0, 0, 0);

    /// <summary>Parses "#RRGGBB", "RRGGBB" or "#AARRGGBB".</summary>
    public static bool TryParse(string? text, out Rgb color)
    {
        color = default;
        var s = (text ?? string.Empty).Trim().TrimStart('#');
        if (s.Length is not (6 or 8) || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
        {
            return false;
        }

        color = s.Length == 6
            ? new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v, (byte)(v >> 24));
        return true;
    }

    public static Rgb Parse(string text) => TryParse(text, out var c) ? c : throw new FormatException("Invalid colour: " + text);

    /// <summary>"#RRGGBB" (alpha dropped).</summary>
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>"#AARRGGBB".</summary>
    public string ArgbHex => $"#{A:X2}{R:X2}{G:X2}{B:X2}";

    public Rgb WithAlpha(byte alpha) => this with { A = alpha };

    /// <summary>Linear mix: 0 = this, 1 = <paramref name="other"/> (alpha of this colour is kept).</summary>
    public Rgb Mix(Rgb other, double amount)
    {
        var t = Math.Clamp(amount, 0, 1);
        static byte L(byte a, byte b, double t) => (byte)Math.Round(a + ((b - a) * t));
        return new Rgb(L(R, other.R, t), L(G, other.G, t), L(B, other.B, t), A);
    }

    /// <summary>WCAG relative luminance (0 … 1).</summary>
    public double Luminance
    {
        get
        {
            static double C(byte v)
            {
                var c = v / 255.0;
                return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }

            return (0.2126 * C(R)) + (0.7152 * C(G)) + (0.0722 * C(B));
        }
    }

    /// <summary>WCAG contrast ratio (1 … 21).</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        var la = a.Luminance;
        var lb = b.Luminance;
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>
    /// Moves the colour towards white (dark background) or black (light background) until it reaches
    /// <paramref name="ratio"/> against <paramref name="background"/>; keeps the hue as far as possible.
    /// </summary>
    public Rgb EnsureContrast(Rgb background, double ratio)
    {
        if (Contrast(this, background) >= ratio)
        {
            return this;
        }

        var target = background.Luminance < 0.5 ? White : Black;
        for (var step = 1; step <= 20; step++)
        {
            var candidate = Mix(target, step * 0.05);
            if (Contrast(candidate, background) >= ratio)
            {
                return candidate;
            }
        }

        return target;
    }
}
