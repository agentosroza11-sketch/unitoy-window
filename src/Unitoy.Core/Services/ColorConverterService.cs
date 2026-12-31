using System.Globalization;
using Unitoy.Core.Models;

namespace Unitoy.Core.Services;

public static class ColorConverterService
{
    public static ColorFormatInfo FromRgb(byte r, byte g, byte b)
    {
        var hex = $"#{r:X2}{g:X2}{b:X2}";
        var rgb = $"rgb({r}, {g}, {b})";

        double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
        double max = Math.Max(rf, Math.Max(gf, bf));
        double min = Math.Min(rf, Math.Min(gf, bf));
        double delta = max - min;

        double h = 0;
        if (delta > 0.00001)
        {
            if (Math.Abs(max - rf) < 0.00001)
                h = 60 * (((gf - bf) / delta) % 6);
            else if (Math.Abs(max - gf) < 0.00001)
                h = 60 * (((bf - rf) / delta) + 2);
            else
                h = 60 * (((rf - gf) / delta) + 4);
        }
        if (h < 0) h += 360;

        double l = (max + min) / 2.0;
        double sHsl = delta < 0.00001 ? 0 : delta / (1 - Math.Abs(2 * l - 1));
        double sHsv = max < 0.00001 ? 0 : delta / max;
        double v = max;

        double k = 1 - max;
        double c = k >= 0.99999 ? 0 : (1 - rf - k) / (1 - k);
        double m = k >= 0.99999 ? 0 : (1 - gf - k) / (1 - k);
        double y = k >= 0.99999 ? 0 : (1 - bf - k) / (1 - k);

        int hue = ((int)Math.Round(h) % 360 + 360) % 360;
        var hsl = string.Format(CultureInfo.InvariantCulture, "hsl({0}, {1}%, {2}%)", hue, Math.Round(sHsl * 100), Math.Round(l * 100));
        var hsv = string.Format(CultureInfo.InvariantCulture, "hsv({0}, {1}%, {2}%)", hue, Math.Round(sHsv * 100), Math.Round(v * 100));
        var cmyk = string.Format(CultureInfo.InvariantCulture, "cmyk({0}%, {1}%, {2}%, {3}%)", Math.Round(c * 100), Math.Round(m * 100), Math.Round(y * 100), Math.Round(k * 100));

        return new ColorFormatInfo(hex, rgb, hsl, hsv, cmyk, r, g, b);
    }

    public static bool TryParseHex(string hex, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var clean = hex.Trim().TrimStart('#');
        if (clean.Length == 8) clean = clean[2..]; // strip alpha
        if (clean.Length != 6) return false;

        foreach (char ch in clean)
        {
            if (!char.IsAsciiHexDigit(ch)) return false;
        }

        return byte.TryParse(clean[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
            && byte.TryParse(clean[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
            && byte.TryParse(clean[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }

    public static IReadOnlyList<string> GenerateShades(byte r, byte g, byte b)
    {
        double[] factors = { 0.45, 0.70, 0.85, 1.0, 1.15, 1.35, 1.60 };
        var list = new List<string>(factors.Length);
        foreach (var f in factors)
        {
            byte nr = f <= 1.0
                ? (byte)Math.Clamp(Math.Round(r * f), 0, 255)
                : (byte)Math.Clamp(Math.Round(r + (255 - r) * (f - 1.0)), 0, 255);
            byte ng = f <= 1.0
                ? (byte)Math.Clamp(Math.Round(g * f), 0, 255)
                : (byte)Math.Clamp(Math.Round(g + (255 - g) * (f - 1.0)), 0, 255);
            byte nb = f <= 1.0
                ? (byte)Math.Clamp(Math.Round(b * f), 0, 255)
                : (byte)Math.Clamp(Math.Round(b + (255 - b) * (f - 1.0)), 0, 255);
            list.Add($"#{nr:X2}{ng:X2}{nb:X2}");
        }
        return list;
    }
}
