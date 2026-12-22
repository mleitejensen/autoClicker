using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;

namespace AutoClicker;

/// <summary>
/// Troubleshooting log for the bar readers, written to %TEMP%\reflex-bars. Each line is a reading plus the dominant
/// colours inside the bar's region, so a reading that falls to 0% can be explained (the bar changed colour, a flash
/// or overlay covered it, the region moved ...). A sudden fall also saves a picture of the region.
/// </summary>
public static class BarLog
{
    public static readonly string Dir = Path.Combine(Path.GetTempPath(), "reflex-bars");

    private sealed class State
    {
        public double Last = double.NaN;
        public long LastLogged;
        public int Dumps;
        public bool Held;
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<string, State> States = new();
    private static string LogPath => Path.Combine(Dir, "log.txt");

    public static void Record(ScreenCondition bar, double level, Bitmap? frame, int tolerance, bool held, double unknown)
    {
        try
        {
            lock (Gate)
            {
                if (!States.TryGetValue(bar.Name, out var s)) States[bar.Name] = s = new State();

                long now = Environment.TickCount64;
                bool first = double.IsNaN(s.Last);
                bool changed = !first && Math.Abs(level - s.Last) >= 4;
                bool periodic = now - s.LastLogged >= 2000;
                bool drop = !first && s.Last >= 8 && level <= 2;   // includes -1 (capture failed)
                bool heldChange = held != s.Held;                  // an overlay started, or ended
                if (!(first || changed || periodic || drop || heldChange)) { s.Last = level; return; }

                Directory.CreateDirectory(Dir);
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 300_000) File.Delete(LogPath);

                string colours = frame == null ? "no image" : Describe(frame);
                string kind = drop ? "DROP " : heldChange && held ? "HELD " : heldChange ? "FREED" : first ? "START" : "     ";
                string known = string.Join(" ", bar.AllColors.Select(c => $"#{c.R:X2}{c.G:X2}{c.B:X2}"));
                File.AppendAllText(LogPath,
                    $"{DateTime.Now:HH:mm:ss.fff} {kind} {bar.Name,-7} {(level < 0 ? "ERROR" : level.ToString("F0") + "%"),6}{(held ? " (held)" : "")}  (was {(first ? "-" : s.Last.ToString("F0") + "%")}, min {bar.MinPercent}%, tol {tolerance}, overlay {unknown * 100:F0}%, region {bar.RegionWidth}x{bar.RegionHeight}, bar colours {known})  top colours: {colours}{Environment.NewLine}");

                if ((drop || (heldChange && held)) && frame != null && s.Dumps < 12)
                {
                    s.Dumps++;
                    string name = $"drop-{DateTime.Now:HHmmss}-{bar.Name}-{s.Dumps}.png";
                    frame.Save(Path.Combine(Dir, name), ImageFormat.Png);
                    File.AppendAllText(LogPath, $"                         saved {name}{Environment.NewLine}");
                }

                s.Last = level;
                s.Held = held;
                s.LastLogged = now;
            }
        }
        catch
        {
            // diagnostics must never break reading the bar
        }
    }

    /// <summary>A routine decision (a jump taken, a bail-out), written into the same log so it sits next to the readings that caused it.</summary>
    public static void Note(string text)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff} >>>>> {text}{Environment.NewLine}");
            }
        }
        catch { }
    }

    /// <summary>The six most common colours in the frame (quantised), with their share of the region.</summary>
    private static string Describe(Bitmap frame)
    {
        int w = frame.Width, h = frame.Height;
        var data = frame.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var buckets = new Dictionary<int, (int N, long R, long G, long B)>();
        int total = 0;
        try
        {
            var row = new byte[Math.Abs(data.Stride)];
            for (int y = 0; y < h; y += 2)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, w * 4);
                for (int x = 0; x < w; x += 2)
                {
                    int i = x * 4;
                    byte b = row[i], g = row[i + 1], r = row[i + 2];
                    int key = (r >> 4) << 8 | (g >> 4) << 4 | (b >> 4);
                    buckets.TryGetValue(key, out var v);
                    buckets[key] = (v.N + 1, v.R + r, v.G + g, v.B + b);
                    total++;
                }
            }
        }
        finally
        {
            frame.UnlockBits(data);
        }

        var sb = new StringBuilder();
        foreach (var v in buckets.Values.OrderByDescending(v => v.N).Take(6))
            sb.Append($"#{v.R / v.N:X2}{v.G / v.N:X2}{v.B / v.N:X2} {100.0 * v.N / total:F0}%  ");
        return sb.ToString().TrimEnd();
    }
}
