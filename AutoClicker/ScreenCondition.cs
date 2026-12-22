using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Text.Json.Serialization;

namespace AutoClicker;

/// <summary>
/// A bar-style screen check (energy, health, ...). A screen region is scanned for pixels close
/// to any of the bar's known fill colors; the percentage of filled columns is the bar level.
/// A 1x1 region works as a plain pixel-color check (0% or 100%).
/// Matching tolerates different shades of a picked color (e.g. a gradient bar with several
/// shades of green) by also comparing colors after normalizing out brightness - see
/// <see cref="ColorMatches"/>. Bars that recolor as they deplete (e.g. green -> yellow -> red
/// health warnings) are supported by picking more than one color - see <see cref="AddColor"/>
/// and <see cref="AllColors"/>.
/// </summary>
public sealed class ScreenCondition
{
    public string Name { get; set; } = "Bar";
    public bool Enabled { get; set; }
    public int RegionX { get; set; }
    public int RegionY { get; set; }
    public int RegionWidth { get; set; }
    public int RegionHeight { get; set; }
    public int ColorArgb { get; set; }
    public bool HasColor { get; set; }
    public int MinPercent { get; set; } = 50;

    /// <summary>Extra fill colors beyond the primary one (e.g. the yellow/red stages of a health bar).</summary>
    public List<int> ExtraColorsArgb { get; set; } = new();

    [JsonIgnore]
    public Rectangle Region
    {
        get => new(RegionX, RegionY, RegionWidth, RegionHeight);
        set { RegionX = value.X; RegionY = value.Y; RegionWidth = value.Width; RegionHeight = value.Height; }
    }

    [JsonIgnore]
    public Color FillColor
    {
        get => Color.FromArgb(ColorArgb);
        set { ColorArgb = value.ToArgb(); HasColor = true; }
    }

    /// <summary>All colors that count as "filled" - the primary color plus any extra ones.</summary>
    [JsonIgnore]
    public IReadOnlyList<Color> AllColors
    {
        get
        {
            if (!HasColor) return Array.Empty<Color>();
            var colors = new List<Color>(ExtraColorsArgb.Count + 1) { FillColor };
            colors.AddRange(ExtraColorsArgb.Select(Color.FromArgb));
            return colors;
        }
    }

    [JsonIgnore]
    public bool IsConfigured => HasColor && RegionWidth > 0 && RegionHeight > 0;

    /// <summary>Adds another fill color (e.g. the bar's low-level warning color), without replacing existing ones.</summary>
    public void AddColor(Color color)
    {
        if (!HasColor) FillColor = color;
        else ExtraColorsArgb.Add(color.ToArgb());
    }

    /// <summary>Forgets every picked color so the user can start over.</summary>
    public void ClearColors()
    {
        HasColor = false;
        ColorArgb = 0;
        ExtraColorsArgb.Clear();
    }

    public ScreenCondition Clone()
    {
        var clone = (ScreenCondition)MemberwiseClone();
        clone.ExtraColorsArgb = new List<int>(ExtraColorsArgb);
        clone._lastGoodLevel = -1;
        clone._lastGoodAt = 0;
        return clone;
    }

    // The most recent reading that wasn't covered by an overlay, kept to ride out short flashes
    private double _lastGoodLevel = -1;
    private long _lastGoodAt;

    /// <summary>Returns the bar level 0-100, or -1 when not configured or the capture failed.</summary>
    public double Measure(int tolerance)
    {
        if (!IsConfigured) return -1;
        try
        {
            using var bmp = new Bitmap(RegionWidth, RegionHeight, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(RegionX, RegionY, 0, 0, bmp.Size, CopyPixelOperation.SourceCopy);
            return MeasureFrame(bmp, tolerance);
        }
        catch
        {
            BarLog.Record(this, -1, null, tolerance, false, 0);
            return -1;
        }
    }

    /// <summary>
    /// Reads the bar level from an already captured frame of the bar's region. When a sudden overlay (a hit flash, a
    /// tint) covers most of the region with colours that are neither the bar nor its empty track, the reading is
    /// meaningless, so the last good reading is kept for up to two seconds instead of dropping to 0%.
    /// </summary>
    public double MeasureFrame(Bitmap frame, int tolerance)
    {
        double level = Analyze(frame, AllColors, tolerance, out double unknown);
        long now = Environment.TickCount64;

        bool held = false;
        if (_lastGoodLevel >= 0 && unknown >= 0.5 && level < _lastGoodLevel * 0.5 && now - _lastGoodAt < 2000)
        {
            level = _lastGoodLevel;
            held = true;
        }
        else if (unknown < 0.5)
        {
            _lastGoodLevel = level;
            _lastGoodAt = now;
        }

        BarLog.Record(this, level, frame, tolerance, held, unknown);
        return level;
    }

    public bool IsMet(int tolerance) => Measure(tolerance) >= MinPercent;

    private readonly record struct Hsv(double H, double S, double V);

    private static Hsv ToHsv(byte r, byte g, byte b)
    {
        double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
        double max = Math.Max(rf, Math.Max(gf, bf)), min = Math.Min(rf, Math.Min(gf, bf)), d = max - min;
        double hue = 0;
        if (d > 1e-9)
        {
            if (max == rf) hue = 60 * (((gf - bf) / d) % 6);
            else if (max == gf) hue = 60 * ((bf - rf) / d + 2);
            else hue = 60 * ((rf - gf) / d + 4);
            if (hue < 0) hue += 360;
        }
        return new Hsv(hue, max <= 0 ? 0 : d / max, max);
    }

    private static double HueDistance(double a, double b)
    {
        double d = Math.Abs(a - b);
        return Math.Min(d, 360 - d);
    }

    /// <summary>
    /// Counts the filled share of the bar. A pixel is "bar" when it is close to a picked colour, or - for coloured
    /// picks - when it has the same hue and enough colour and brightness. Bars shimmer, pulse and glow (a brighter or
    /// darker shade of the same colour, even a slightly different hue), which exact colour closeness can't follow.
    /// <paramref name="unknown"/> is the share of pixels that are neither bar-like nor dark (an overlay on the bar).
    /// </summary>
    private static double Analyze(Bitmap bmp, IReadOnlyList<Color> targets, int tolerance, out double unknown)
    {
        int w = bmp.Width, h = bmp.Height;

        // Picked colours with real colour in them are matched by hue; greys and whites only by closeness
        var chromatic = targets.Select(c => ToHsv(c.R, c.G, c.B)).Where(t => t.S >= 0.3 && t.V >= 0.2).ToArray();
        // Tolerance also sets how far the hue may stray: a low value keeps close to the picked colour (so a different
        // shade family, e.g. cyan next to blue, isn't accepted), a high value is generous
        double hueTol = Math.Clamp(4 + tolerance * 0.4, 6, 45);
        const double relatedHue = 22;   // "same colour family", used only to tell an overlay from a duller shade of the bar

        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var columnMatches = new int[w];
            int unknownCount = 0;
            var row = new byte[Math.Abs(data.Stride)];
            for (int y = 0; y < h; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, w * 4);
                for (int x = 0; x < w; x++)
                {
                    int i = x * 4; // BGRA
                    byte pr = row[i + 2], pg = row[i + 1], pb = row[i];

                    bool match = false;
                    for (int t = 0; t < targets.Count && !match; t++)
                        match = ColorMatches(pr, pg, pb, targets[t], tolerance);

                    Hsv p = default;
                    if (chromatic.Length > 0)
                    {
                        p = ToHsv(pr, pg, pb);
                        if (!match)
                        {
                            foreach (var t in chromatic)
                            {
                                if (p.S >= Math.Max(0.3, t.S * 0.55) && p.V >= t.V * 0.7 && HueDistance(p.H, t.H) <= hueTol) { match = true; break; }
                            }
                        }
                    }

                    if (match) { columnMatches[x]++; continue; }

                    // Not the bar: is it its dark empty track, or a darker/duller shade of the bar colour? Anything else is an overlay
                    bool related = chromatic.Length == 0
                        ? pr + pg + pb < 150
                        : p.V < 0.25 || chromatic.Any(t => p.S >= 0.25 && HueDistance(p.H, t.H) <= relatedHue);
                    if (!related) unknownCount++;
                }
            }

            unknown = unknownCount / (double)(w * h);

            // A column counts as filled when at least 40% of its pixels match, so borders and text overlays don't matter
            int filled = columnMatches.Count(c => c * 100 >= h * 40);
            return filled * 100.0 / w;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    /// <summary>Plain per-channel RGB closeness, with no brightness normalization (needed for white/grey targets).</summary>
    internal static bool RgbClose(byte r, byte g, byte b, Color target, int tolerance) =>
        Math.Abs(r - target.R) <= tolerance &&
        Math.Abs(g - target.G) <= tolerance &&
        Math.Abs(b - target.B) <= tolerance;

    /// <summary>
    /// Returns true when a sampled pixel (r,g,b) should count as the bar's fill color.
    /// Checks plain RGB closeness first, then a brightness-normalized comparison so that
    /// different shades of the same hue (gradients, highlights, anti-aliased edges - e.g. a
    /// bar with several shades of green) still match without needing a huge raw tolerance
    /// that would also start matching unrelated colors.
    /// </summary>
    internal static bool ColorMatches(byte r, byte g, byte b, Color target, int tolerance)
    {
        if (RgbClose(r, g, b, target, tolerance)) return true;

        int pixelMax = Math.Max(r, Math.Max(g, b));
        int targetMax = Math.Max(target.R, Math.Max(target.G, target.B));
        int targetMin = Math.Min(target.R, Math.Min(target.G, target.B));
        if (pixelMax < 12 || targetMax < 12) return false; // too dark to judge hue reliably
        if (targetMax - targetMin < 40) return false;      // grey/white targets have no hue: every dark grey would "match"

        double scaleP = 255.0 / pixelMax;
        double scaleT = 255.0 / targetMax;
        return Math.Abs(r * scaleP - target.R * scaleT) <= tolerance &&
               Math.Abs(g * scaleP - target.G * scaleT) <= tolerance &&
               Math.Abs(b * scaleP - target.B * scaleT) <= tolerance;
    }

    public static Color SamplePixel(Point p)
    {
        using var bmp = new Bitmap(1, 1, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
            g.CopyFromScreen(p.X, p.Y, 0, 0, new Size(1, 1));
        return bmp.GetPixel(0, 0);
    }
}

/// <summary>Snapshot of the enabled conditions that gates macro playback.</summary>
public sealed class ScreenGate
{
    public List<ScreenCondition> Conditions { get; init; } = new();
    public int Tolerance { get; init; } = 40;

    // true: wait until all conditions are met; false: stop playback when one is not met
    public bool WaitUntilMet { get; init; } = true;

    public bool IsActive => Conditions.Count > 0;

    /// <summary>Returns true when every condition is met; otherwise reports the first failing one.</summary>
    public bool Check(out string? failing)
    {
        failing = null;
        foreach (var c in Conditions)
        {
            if (!c.IsMet(Tolerance))
            {
                failing = c.Name;
                return false;
            }
        }
        return true;
    }
}
