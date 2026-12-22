using System;
using System.Buffers;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace AutoClicker;

/// <summary>A ring found on screen: its centre (relative to the bitmap it was found in), outer radius and thickness in pixels.</summary>
public sealed record RingInfo(double X, double Y, double OuterRadius, double Thickness);

/// <summary>The measured size of a ring around a known centre.</summary>
public readonly record struct RingReading(double OuterRadius, double Thickness);

/// <summary>
/// Looks for rings on its own thread, as fast as it can, so spotting a new ball never has to wait for the loop that
/// tracks and clicks the balls already on screen. A ring lives well under a second, so how soon it is seen decides
/// whether there is time to click it.
/// </summary>
public sealed class RingScanner : IDisposable
{
    /// <summary>A ring found by a scan (relative to the scanned region) and the ball size measured inside it, if any.</summary>
    public sealed record Found(RingInfo Ring, double? BallRadius);

    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private List<Found> _latest = new();
    private Bitmap? _lastFrame;
    private long _version, _taken;
    private double _avgMs, _spawnRadius;

    /// <summary>Average time one scan takes, in milliseconds.</summary>
    public double AverageScanMs { get { lock (_gate) return _avgMs; } }

    /// <summary>Use the usual opening size as a hint when ranking partial rings.</summary>
    public double SpawnRadius
    {
        get { lock (_gate) return _spawnRadius; }
        set { lock (_gate) _spawnRadius = value; }
    }

    public RingScanner(Rectangle region, IReadOnlyList<Color> ringColors)
    {
        Task.Run(() => Loop(region, ringColors));
    }

    private void Loop(Rectangle region, IReadOnlyList<Color> ringColors)
    {
        var palette = new RingGameReader.Palette(ringColors);
        var votes = new Dictionary<(int X, int Y, int R), int>();
        double lastSpawn = 0;
        double[]? radii = null;
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                long start = Environment.TickCount64;

                double spawn = SpawnRadius;
                if (spawn != lastSpawn)
                {
                    radii = spawn >= 60 ? new[] { spawn, spawn * 0.85, spawn * 0.7 } : null;
                    lastSpawn = spawn;
                }

                var frame = ScreenKeyReader.Capture(region);
                List<Found> found;
                try
                {
                    using var pixels = new RingGameReader.Frame(frame);
                    found = RingGameReader.FindRings(pixels, palette, 2, radii, votes)
                        .Select(r => new Found(r, RingGameReader.EstimateBallRadius(pixels, r.X, r.Y, r.OuterRadius - r.Thickness)))
                        .ToList();
                }
                catch
                {
                    frame.Dispose();
                    throw;
                }

                long took = Environment.TickCount64 - start;
                lock (_gate)
                {
                    if (_cts.IsCancellationRequested) { frame.Dispose(); return; }
                    _lastFrame?.Dispose();
                    _lastFrame = frame;
                    _latest = found;
                    _version++;
                    _avgMs = _avgMs == 0 ? took : _avgMs * 0.9 + took * 0.1;
                }
            }
            catch
            {
                // a failed scan (screen locked, say) is simply tried again
            }
            _cts.Token.WaitHandle.WaitOne(3);
        }
    }

    /// <summary>Gets the newest scan result if there is one that hasn't been taken yet.</summary>
    public bool TryTake(out List<Found> found)
    {
        lock (_gate)
        {
            if (_version == _taken) { found = new List<Found>(); return false; }
            _taken = _version;
            found = _latest;
            return true;
        }
    }

    /// <summary>Saves the most recently scanned frame (on another thread, so the caller isn't held up).</summary>
    public void SaveLastFrame(string path)
    {
        Bitmap? copy;
        lock (_gate) copy = _lastFrame == null ? null : new Bitmap(_lastFrame);
        if (copy == null) return;

        Task.Run(() =>
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); copy.Save(path, ImageFormat.Png); }
            catch { }
            finally { copy.Dispose(); }
        });
    }

    public void Dispose()
    {
        _cts.Cancel();
        lock (_gate) { _lastFrame?.Dispose(); _lastFrame = null; }
    }
}

/// <summary>Short history of one ring, using capture times in milliseconds and radii in pixels.</summary>
public sealed class RingMotion
{
    private readonly List<(long T, double R)> _samples = new();
    public IReadOnlyList<(long T, double R)> Samples => _samples;

    public void Reset() => _samples.Clear();

    public bool Add(long now, double radius, double? learnedSpeed)
    {
        if (_samples.Count != 0)
        {
            var last = _samples[^1];
            long elapsed = now - last.T;
            if (elapsed < 0) return false;
            if (elapsed > 120) Reset();
            else
            {
                // Allow for quantisation and a delayed frame, but not a jump to an unrelated edge.
                double change = last.R - radius;
                if (change < -3 || change > 5 + elapsed * (learnedSpeed * 2 ?? 0.65)) return false;
                if (elapsed < 5) return true;
            }
        }
        _samples.Add((now, radius));
        _samples.RemoveAll(s => now - s.T > 200);
        return true;
    }

    public double? MeasuredSpeed()
    {
        if (_samples.Count < 3 || _samples[^1].T - _samples[0].T < 32) return null;
        double meanT = _samples.Average(s => (double)s.T), meanR = _samples.Average(s => s.R);
        double num = 0, den = 0;
        foreach (var (t, radius) in _samples)
        {
            num += (t - meanT) * (radius - meanR);
            den += (t - meanT) * (t - meanT);
        }
        double speed = -num / den;
        return speed is > 0.02 and < 1.0 ? speed : null;
    }

    public double? MsToHit(long now, double target, double? learnedSpeed)
    {
        if (target <= 0 || _samples.Count < 3 || now - _samples[^1].T > 75) return null;
        if (_samples[0].R - _samples[^1].R < 2.5 || MeasuredSpeed() is not { } measured) return null;

        // A remembered speed can bridge a short occlusion, but the current ring must
        // actually be closing at a compatible rate. Reject a jump followed by a static edge.
        double speed = learnedSpeed ?? measured;
        if (measured < speed * 0.45 || measured > speed * 2.2) return null;
        double predicted = 0;
        int closingSteps = 0;
        for (int i = 0; i < _samples.Count; i++)
        {
            var (t, radius) = _samples[i];
            if (i > 0 && _samples[i - 1].R - radius > 0.45) closingSteps++;
            predicted += radius - speed * (now - t);
        }
        if (closingSteps < 2) return null;
        predicted /= _samples.Count;
        double latest = _samples[^1].R - speed * (now - _samples[^1].T);
        if (Math.Abs(predicted - latest) > 3) return null;
        return (predicted - target) / speed;
    }
}

/// <summary>Finds thin circular bands in the selected gradient, then measures the ball independently of its colour.</summary>
public static class RingGameReader
{
    public const int Tolerance = 45;
    private const int MaxRadius = 450;
    private const int Rays = 64;
    private static readonly (double X, double Y)[] Directions = Enumerable.Range(0, Rays)
        .Select(k => (Math.Cos(k * 2 * Math.PI / Rays), Math.Sin(k * 2 * Math.PI / Rays))).ToArray();

    // Share a single pixel copy between discovery, radial checks and ball measurements.
    internal sealed class Frame : IDisposable
    {
        public readonly int Width, Height, Stride;
        public readonly byte[] Pixels;

        public Frame(Bitmap bmp)
        {
            Width = bmp.Width;
            Height = bmp.Height;
            var data = bmp.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                Stride = Width * 4;
                Pixels = ArrayPool<byte>.Shared.Rent(Stride * Height);
                if (data.Stride == Stride)
                    Marshal.Copy(data.Scan0, Pixels, 0, Stride * Height);
                else
                    for (int y = 0; y < Height; y++)
                        Marshal.Copy(data.Scan0 + y * data.Stride, Pixels, y * Stride, Stride);
            }
            finally { bmp.UnlockBits(data); }
        }

        public int At(double x, double y)
        {
            int ix = (int)Math.Round(x), iy = (int)Math.Round(y);
            return (uint)ix < Width && (uint)iy < Height ? iy * Stride + ix * 4 : -1;
        }

        public void Dispose() => ArrayPool<byte>.Shared.Return(Pixels);
    }

    // Cache the distance to the nearest gradient segment in 5-bit RGB bins. Distinguish the core
    // colour from its antialiasing fringe so a pale sky touching the ring needn't erase an edge.
    internal sealed class Palette
    {
        private readonly (double R, double G, double B, double Dr, double Dg, double Db, double Len2)[] _segments;
        private readonly byte[] _cache = new byte[1 << 15];

        public Palette(IReadOnlyList<Color> colors)
        {
            var list = new List<(double, double, double, double, double, double, double)>();
            for (int i = 0; i < colors.Count; i++)
                for (int j = colors.Count == 1 ? i : i + 1; j < colors.Count; j++)
                {
                    double dr = colors[j].R - colors[i].R, dg = colors[j].G - colors[i].G, db = colors[j].B - colors[i].B;
                    list.Add((colors[i].R, colors[i].G, colors[i].B, dr, dg, db, dr * dr + dg * dg + db * db));
                }
            _segments = list.ToArray();
        }

        public int Colour(byte[] pixels, int i)
        {
            int key = (pixels[i + 2] >> 3) << 10 | (pixels[i + 1] >> 3) << 5 | (pixels[i] >> 3);
            int cached = _cache[key];
            int band = cached == 0 ? Classify(key) : cached - 1;
            return band == 0 ? 0 : (band << 24) | pixels[i + 2] << 16 | pixels[i + 1] << 8 | pixels[i];
        }

        private int Classify(int key)
        {
            int r = (key >> 10) * 8 + 4, g = ((key >> 5) & 31) * 8 + 4, b = (key & 31) * 8 + 4;
            int band = 0;
            foreach (var s in _segments)
            {
                double t = s.Len2 > 0 ? Math.Clamp(((r - s.R) * s.Dr + (g - s.G) * s.Dg + (b - s.B) * s.Db) / s.Len2, 0, 1) : 0;
                double er = r - (s.R + t * s.Dr), eg = g - (s.G + t * s.Dg), eb = b - (s.B + t * s.Db);
                double d = er * er + eg * eg + eb * eb;
                if (d <= 23 * 23) { band = 2; break; }
                if (d <= Tolerance * Tolerance) band = 1;
            }
            _cache[key] = (byte)(band + 1);
            return band;
        }
    }

    public static List<RingInfo> FindRings(Bitmap bmp, IReadOnlyList<Color> ringColors, int stride = 2, IReadOnlyList<double>? circleRadii = null)
    {
        using var frame = new Frame(bmp);
        return FindRings(frame, new Palette(ringColors), stride, circleRadii);
    }

    // Also split a band at a local colour edge. Two shades can both match the gradient
    // while belonging to different objects (for instance a cream ring over orange scenery).
    private static bool SameBand(int a, int b)
    {
        if (a == b) return true;
        if ((a >> 24) != (b >> 24)) return false;
        int dr = (a >> 16 & 255) - (b >> 16 & 255), dg = (a >> 8 & 255) - (b >> 8 & 255), db = (a & 255) - (b & 255);
        return dr * dr + dg * dg + db * db < 21 * 21;
    }

    private readonly record struct Run(int Start, int End)
    {
        public int Width => End - Start + 1;
    }

    // Scan both axes for narrow strips. Wide fills and isolated speckles don't make good chords.
    private static List<Run>[] ScanLines(int[] mask, int length, int lines, int step, int pitch, int stride)
    {
        var runs = new List<Run>[lines];
        for (int line = 0; line < lines; line++)
        {
            var row = runs[line] = new List<Run>();
            int offset = line * pitch;
            for (int i = 0; i < length - 1; i++)
            {
                int band = mask[offset + i * step];
                if (band == 0) continue;
                int start = i;
                while (i + 1 < length && SameBand(mask[offset + (i + 1) * step], mask[offset + i * step])) i++;
                if (start == 0 || i == length - 1 || (i - start) * stride > 70) continue;
                int mid = offset + ((start + i) / 2) * step;
                if (line == 0 || line + 1 == lines || !Supported(mid - pitch) || !Supported(mid + pitch)) continue;
                bool Supported(int p) => SameBand(mask[mid], mask[p]) ||
                    SameBand(mask[mid], mask[p - step]) || SameBand(mask[mid], mask[p + step]);
                row.Add(new Run(start, i));
            }
        }
        return runs;
    }

    // A chord and a third edge define a circle. If the third point is (u, s) relative
    // to the midpoint of a chord of half-length a, the centre is (0, (s²+u²-a²)/(2s)).
    // Try three lines across the chord so even the cardinal points can be covered.
    private static void Vote(List<Run>[] rows, List<Run>[] columns, int stride, bool transpose,
        Dictionary<(int X, int Y, int R), int> votes)
    {
        // Sample fewer lines in heavily textured scenes to bound the number of chord
        // comparisons. Every row is still available when looking for the third edge.
        int lineStep = Math.Clamp(rows.Sum(row => row.Count) / 2200, 1, 5);
        for (int y = 0; y < rows.Length; y += lineStep)
        {
            var row = rows[y];
            for (int i = 0; i < row.Count; i++)
            for (int j = i + 1; j < row.Count && j <= i + 10; j++)
            {
                var left = row[i];
                var right = row[j];
                double a = (right.End - left.Start) * 0.5;
                if (a * stride < 14) continue;
                if (a * stride > MaxRadius) break;
                if (Math.Max(left.Width, right.Width) > a * 0.24 + 1 || Math.Abs(left.Width - right.Width) > a * 0.08 + 1) continue;
                double x = (left.Start + right.End) * 0.5;
                for (int side = -1; side <= 1; side++)
                {
                    int sample = (int)Math.Round(x + side * a * 0.5);
                    var column = columns[sample];
                    if (column.Count > 48) continue;
                    foreach (var edge in column)
                    {
                        double s = (edge.Start < y ? edge.Start : edge.End) - y;
                        if (Math.Abs(s) < a * 0.45 || Math.Abs(s) > a * 2.2 || edge.Width > a * 0.24 + 1) continue;
                        double offset = (s * s + (x - sample) * (x - sample) - a * a) / (2 * s);
                        double r = Math.Sqrt(offset * offset + a * a) * stride;
                        if (r < 18 || r > MaxRadius || y + offset < 0 || y + offset >= rows.Length) continue;
                        int cx = (int)Math.Round(x * stride / 4);
                        int cy = (int)Math.Round((y + offset) * stride / 4);
                        var key = (transpose ? cy : cx, transpose ? cx : cy, (int)Math.Round(r / 4));
                        CollectionsMarshal.GetValueRefOrAddDefault(votes, key, out _)++;
                    }
                }
            }
        }
    }

    internal static List<RingInfo> FindRings(Frame frame, Palette palette, int stride, IReadOnlyList<double>? circleRadii,
        Dictionary<(int X, int Y, int R), int>? votes = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, 1);
        int width = (frame.Width - 1) / stride + 1, height = (frame.Height - 1) / stride + 1;
        var mask = ArrayPool<int>.Shared.Rent(width * height);
        List<Run>[] rows, columns;
        try
        {
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    mask[y * width + x] = palette.Colour(frame.Pixels, (y * frame.Stride + x * 4) * stride);
            rows = ScanLines(mask, width, height, 1, width, stride);
            columns = ScanLines(mask, height, width, width, 1, stride);
        }
        finally { ArrayPool<int>.Shared.Return(mask); }

        votes ??= new Dictionary<(int X, int Y, int R), int>();
        votes.Clear();
        Vote(rows, columns, stride, false, votes);
        Vote(columns, rows, stride, true, votes);

        var rings = new List<RingInfo>();
        // Limit full-resolution work on busy frames. A learned size is a hint, never a prerequisite.
        var candidates = votes.Where(p => p.Value >= 8).OrderByDescending(p =>
            p.Value + (circleRadii?.Any(r => Math.Abs(r - p.Key.R * 4) <= 8) == true ? 8 : 0)).Take(48);
        foreach (var pair in candidates)
        {
            double x = pair.Key.X * 4, y = pair.Key.Y * 4, radius = pair.Key.R * 4;
            if (rings.Any(r => Math.Abs(r.X - x) < 12 && Math.Abs(r.Y - y) < 12)) continue;
            if (ReadBand(frame, palette, x, y, radius - 6, radius + 6, 3, 26, out double dx, out double dy) is not { } rough) continue;
            x += dx;
            y += dy;
            if (ReadBand(frame, palette, x, y, rough.OuterRadius - 4, rough.OuterRadius + 4, 2, 26, out dx, out dy) is not { } refined) continue;
            x += dx;
            y += dy;
            var ring = ReadBand(frame, palette, x, y, refined.OuterRadius - 3, refined.OuterRadius + 3, 1, 30, out dx, out dy, requireOpposite: true);
            if (ring is { } m && m.OuterRadius >= 19 && Math.Abs(m.OuterRadius - radius) <= 6)
                rings.Add(new RingInfo(x + dx, y + dy, m.OuterRadius, m.Thickness));
        }
        // A numeral together with a short arc of the enclosing ring can mimic a much
        // smaller circle. Two separate balls cannot be nested inside each other.
        if (rings.Count < 2) return rings;
        var outer = rings.Where(r => !rings.Any(other => other.OuterRadius > r.OuterRadius * 1.5 &&
            Math.Sqrt(Math.Pow(other.X - r.X, 2) + Math.Pow(other.Y - r.Y, 2)) + r.OuterRadius < other.OuterRadius + 4));
        return outer.ToList();
    }

    public static RingReading? MeasureRing(Bitmap window, double cx, double cy, double startRadius, double maxRadius, IReadOnlyList<Color> ringColors)
    {
        using var frame = new Frame(window);
        return MeasureRing(frame, new Palette(ringColors), cx, cy, startRadius, maxRadius);
    }

    internal static RingReading? MeasureRing(Frame frame, Palette palette, double cx, double cy, double start, double end) =>
        ReadBand(frame, palette, cx, cy, start, end, 1, 23, out _, out _);

    // Vote for every complete thin band, once per direction. A solid flash or an edge cut off
    // at the search limit cannot vote. A neighbouring ring can cross a few rays without hiding ours.
    private static RingReading? ReadBand(Frame frame, Palette palette, double cx, double cy,
        double start, double end, int tolerance, int required, out double dx, out double dy, bool requireOpposite = false)
    {
        dx = dy = 0;
        int lo = Math.Max(1, (int)Math.Floor(start)), hi = Math.Min(MaxRadius, (int)Math.Ceiling(end));
        if (hi < lo) return null;
        Span<ulong> edges = stackalloc ulong[MaxRadius + 1];
        Span<int> thickness = stackalloc int[MaxRadius + 1];
        edges.Slice(lo, hi - lo + 1).Clear();
        thickness.Slice(lo, hi - lo + 1).Clear();
        int first = Math.Max(1, (int)(lo * 0.8) - 2);
        for (int k = 0; k < Rays; k++)
        {
            var (ux, uy) = Directions[k];
            int previous = 0, inner = first;
            for (int r = first; r <= hi + 1; r++)
            {
                int i = frame.At(cx + ux * r, cy + uy * r);
                if (i < 0) break;
                int band = palette.Colour(frame.Pixels, i);
                if (SameBand(band, previous)) { previous = band; continue; }
                int width = r - inner;
                if (previous > 0 && inner > first && r > lo && width >= 2 && width <= 1 + (r - 1) * 0.18)
                {
                    // A strip of orange background between the ball and ring may itself be
                    // a thin circle. Check for the same fill beyond the real ring.
                    double outside = r + Math.Max(5, r * 0.16);
                    int far = frame.At(cx + ux * outside, cy + uy * outside);
                    if (far < 0 || !SameBand(previous, palette.Colour(frame.Pixels, far)))
                    {
                        edges[r - 1] |= 1UL << k;
                        thickness[r - 1] += width;
                    }
                }
                inner = r;
                previous = band;
            }
        }

        int peak = 0, best = 0;
        for (int r = lo; r <= hi; r++)
        {
            if (edges[r] == 0) continue;
            ulong support = 0;
            for (int j = Math.Max(lo, r - tolerance); j <= Math.Min(hi, r + tolerance); j++) support |= edges[j];
            int score = BitOperations.PopCount(support) * (Rays + 1) + BitOperations.PopCount(edges[r]);
            if (score > best) { peak = r; best = score; }
        }
        if (best < required * (Rays + 1)) return null;

        // A small centre error shifts the opposite edges in opposite directions. Project the
        // residuals onto the ray directions to refine a coarse grid vote to pixel precision.
        int count = 0, sum = 0, widths = 0;
        double sx = 0, sy = 0, srx = 0, sry = 0, sxx = 0, sxy = 0, syy = 0;
        ulong used = 0;
        for (int d = 0; d <= 2 * tolerance; d++)
        {
            int r = peak + (d % 2 == 0 ? d / 2 : -(d + 1) / 2);
            if (r < lo || r > hi) continue;
            ulong fresh = edges[r] & ~used;
            if (fresh == 0) continue;
            used |= fresh;
            widths += thickness[r] * BitOperations.PopCount(fresh) / BitOperations.PopCount(edges[r]);
            while (fresh != 0)
            {
                int k = BitOperations.TrailingZeroCount(fresh);
                fresh &= fresh - 1;
                var (ux, uy) = Directions[k];
                sx += ux; sy += uy;
                srx += r * ux; sry += r * uy;
                sxx += ux * ux; sxy += ux * uy; syy += uy * uy;
                sum += r;
                count++;
            }
        }
        // Require support on both sides at discovery. Once tracking, one visible arc can suffice.
        if (requireOpposite && BitOperations.PopCount(used & BitOperations.RotateRight(used, Rays / 2)) < 18) return null;
        double radius = (double)sum / count;
        // Fit r = radius + dx*cos(angle) + dy*sin(angle) even with missing sectors.
        sxx -= sx * sx / count;
        sxy -= sx * sy / count;
        syy -= sy * sy / count;
        srx -= radius * sx;
        sry -= radius * sy;
        double det = sxx * syy - sxy * sxy;
        if (det > 1)
        {
            dx = Math.Clamp((srx * syy - sry * sxy) / det, -3, 3);
            dy = Math.Clamp((sry * sxx - srx * sxy) / det, -3, 3);
            radius -= (dx * sx + dy * sy) / count;
        }
        return new RingReading(radius + 0.5, (double)widths / count);
    }

    public static double? EstimateBallRadius(Bitmap window, double cx, double cy, double ringInnerRadius)
    {
        using var frame = new Frame(window);
        return EstimateBallRadius(frame, cx, cy, ringInnerRadius);
    }

    // Find a circular contrast edge. A bright background particle contributes only to the
    // directions it crosses, and even a very strong digit edge cannot dominate the score.
    internal static double? EstimateBallRadius(Frame frame, double cx, double cy, double ringInnerRadius)
    {
        int from = Math.Max(5, (int)(ringInnerRadius * 0.28)), to = Math.Min(MaxRadius, (int)ringInnerRadius - 4);
        if (to - from < 8) return null;
        var pixels = frame.Pixels;
        Span<int> scores = stackalloc int[MaxRadius + 1];
        int best = 0;
        for (int r = from; r <= to; r++)
        {
            int score = 0, hits = 0;
            for (int k = 0; k < Rays; k += 2)
            {
                var (ux, uy) = Directions[k];
                int a = frame.At(cx + ux * (r - 2), cy + uy * (r - 2));
                int b = frame.At(cx + ux * (r + 2), cy + uy * (r + 2));
                if (a < 0 || b < 0) continue;
                int db = pixels[a] - pixels[b], dg = pixels[a + 1] - pixels[b + 1], dr = pixels[a + 2] - pixels[b + 2];
                int distance = dr * dr + dg * dg + db * db;
                if (distance < 40 * 40) continue;
                // A digit also has high contrast, but rarely a quiet interior all around it.
                int c = frame.At(cx + ux * (r - 5), cy + uy * (r - 5));
                if (c < 0) continue;
                db = pixels[a] - pixels[c]; dg = pixels[a + 1] - pixels[c + 1]; dr = pixels[a + 2] - pixels[c + 2];
                if (dr * dr + dg * dg + db * db > 60 * 60) continue;
                score += Math.Min(120, (int)Math.Sqrt(distance));
                hits++;
            }
            scores[r] = hits >= Rays * 0.32 ? score : 0;
            best = Math.Max(best, scores[r]);
        }
        if (best == 0) return null;
        for (int r = to; r >= from; r--)
            if (scores[r] >= best * 0.8 && (r == from || scores[r] >= scores[r - 1]))
                return r;
        return null;
    }
}
