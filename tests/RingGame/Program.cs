using System.Drawing.Drawing2D;
using AutoClicker;

// Run with dotnet run --project tests/RingGame -c Release. Bitmaps only, no screen or input access.
var light = Color.FromArgb(255, 247, 210);
var dark = Color.FromArgb(255, 163, 43);
Color[] colors = [light, dark];
var failures = new List<string>();
int checks = 0;

void Check(bool ok, string label)
{
    checks++;
    if (!ok) failures.Add(label);
}

void DrawTarget(Graphics g, int x, int y, int outer, int ball)
{
    g.SmoothingMode = SmoothingMode.AntiAlias;
    using var gradient = new LinearGradientBrush(new Point(x, y - outer), new Point(x, y + outer), light, dark);
    int width = Math.Max(3, outer / 14);
    using var pen = new Pen(gradient, width);
    float mid = outer - width / 2f;
    g.DrawEllipse(pen, x - mid, y - mid, 2 * mid, 2 * mid);
    g.FillEllipse(Brushes.MidnightBlue, x - ball, y - ball, 2 * ball, 2 * ball);
    g.DrawString("123", SystemFonts.DefaultFont, Brushes.White, x - 11, y - 7);
}

using var image = new Bitmap(480, 360);
using var graphics = Graphics.FromImage(image);
using var gold = new SolidBrush(dark);
using var cream = new SolidBrush(light);
var random = new Random(104);
for (int frame = 0; frame < 36; frame++)
{
    int radius = 118 - frame * 2;
    graphics.Clear(frame % 2 == 0 ? Color.DarkSlateBlue : Color.FromArgb(240, 248, 233));
    // Bright moving scenery, particles, a same-colour line through the ring and a foreground label.
    graphics.FillRectangle(cream, frame * 7 - 70, 0, 145, 360);
    for (int p = 0; p < 400; p++)
        graphics.FillRectangle(p % 2 == 0 ? gold : Brushes.White, random.Next(480), random.Next(360), 4, 4);
    DrawTarget(graphics, 225, 171, radius, 40);
    graphics.FillRectangle(gold, 0, 170 - radius / 2, 480, 5);
    graphics.FillRectangle(Brushes.DimGray, 185, 162 + radius, 90, 30);

    var found = RingGameReader.FindRings(image, colors);
    Check(found.Count == 1 && Math.Abs(found[0].X - 225) < 2 && Math.Abs(found[0].Y - 171) < 2 &&
        Math.Abs(found[0].OuterRadius - radius) < 2, $"Discovery frame {frame} r={radius}: {string.Join(", ", found)}");
    var measured = RingGameReader.MeasureRing(image, 225, 171, 40, radius + 8, colors);
    Check(measured is { } m && Math.Abs(m.OuterRadius - radius) < 2, $"Tracking frame {frame}: {measured}");
    if (radius > 66)
    {
        double? ball = RingGameReader.EstimateBallRadius(image, 225, 171, radius - radius / 14);
        Check(ball is >= 38 and <= 42, $"Ball frame {frame}: {ball}");
    }
}

graphics.Clear(Color.Black);
DrawTarget(graphics, 179, 180, 95, 36);
DrawTarget(graphics, 311, 182, 90, 36);
var overlap = RingGameReader.FindRings(image, colors);
Check(overlap.Count == 2 && overlap.Any(r => Math.Abs(r.X - 179) < 2) && overlap.Any(r => Math.Abs(r.X - 311) < 2),
    $"Overlapping rings: {string.Join(", ", overlap)}");

foreach (var fill in new[] { Color.Black, Color.White, light, dark })
{
    graphics.Clear(fill);
    Check(RingGameReader.FindRings(image, colors).Count == 0, $"Flat {fill} discovery");
    Check(RingGameReader.MeasureRing(image, 240, 180, 45, 80, colors) == null, $"Flat {fill} tracking");
}

graphics.Clear(Color.Black);
using var font = new Font(FontFamily.GenericSansSerif, 72, FontStyle.Bold);
graphics.DrawString("GO! 23", font, gold, 40, 90);
graphics.FillEllipse(cream, 300, 200, 130, 130);
using var outline = new Pen(gold, 6);
graphics.DrawRectangle(outline, 30, 230, 100, 100);
Check(RingGameReader.FindRings(image, colors).Count == 0, "Text, solid discs and rectangles");

graphics.Clear(Color.Black);
DrawTarget(graphics, 223, 177, 92, 40);
graphics.FillRectangle(Brushes.Black, 214, 0, 18, 360);
graphics.FillRectangle(Brushes.Black, 0, 168, 480, 18);
Check(RingGameReader.FindRings(image, colors).Count == 1, "All four cardinal points obscured");

// Even when the lower arc is the same orange as the background, the upper arc is visible.
foreach (var orange in new[] { Color.Orange, Color.OrangeRed, dark, Color.FromArgb(255, 179, 63) })
for (int i = 0; i < 6; i++)
{
    int radius = 123 - i * 12;
    graphics.Clear(orange);
    graphics.FillRectangle(gold, i * 70 - 14, 0, 95, 360);
    DrawTarget(graphics, 221, 173, radius, 48);
    var rings = RingGameReader.FindRings(image, colors);
    Check(rings.Count == 1 && Math.Abs(rings[0].X - 221) < 2 && Math.Abs(rings[0].Y - 173) < 2 &&
        Math.Abs(rings[0].OuterRadius - radius) < 2, $"Orange {orange} r={radius}: {string.Join(", ", rings)}");
    var measured = RingGameReader.MeasureRing(image, 221, 173, 48, radius + 10, colors);
    Check(measured is { } m && Math.Abs(m.OuterRadius - radius) < 2, $"Orange tracking {orange} r={radius}: {measured}");
}

// Orange streaks and a bright horizon, with the ring over both regions.
using var sky = new LinearGradientBrush(new Point(0, 30), new Point(400, 100), Color.OrangeRed, Color.Gold);
graphics.FillRectangle(sky, 0, 0, image.Width, image.Height);
graphics.FillRectangle(Brushes.Gold, 0, 215, image.Width, 145);
for (int i = 0; i < 120; i++)
    graphics.FillRectangle(cream, random.Next(image.Width), random.Next(image.Height), random.Next(4, 30), 2);
DrawTarget(graphics, 247, 185, 98, 55);
foreach (int stride in new[] { 1, 2, 3 })
{
    var rings = RingGameReader.FindRings(image, colors, stride, [138, 120, 96]);
    Check(rings.Count == 1 && Math.Abs(rings[0].OuterRadius - 98) < 2, $"Bright streaks, stride {stride}");
}

graphics.Clear(Color.Navy);
using var solid = new Pen(dark, 5);
graphics.DrawEllipse(solid, 100, 87, 100, 100);
Check(RingGameReader.FindRings(image, [dark]).Count == 1, "Single colour palette");
Check(RingGameReader.MeasureRing(image, 150, 137, 48, 50, [dark]) == null, "Truncated band has no outer edge");
graphics.Clear(dark);
DrawTarget(graphics, 64, 160, 100, 38);
Check(RingGameReader.MeasureRing(image, 64, 160, 60, 120, colors) is { OuterRadius: >= 98 and <= 102 },
    "Tracking near a screen boundary");

// A static HUD, one bad frame and a long flash must not yield a click prediction.
var motion = new RingMotion();
for (int i = 0; i < 12; i++)
{
    motion.Add(i * 16, 61 + (i % 3 - 1) * 0.5, 0.115);
    Check(motion.MsToHit(i * 16, 55, 0.115) == null, $"Stationary decoration {i}");
}
Check(!motion.Add(192, 36, 0.115), "Abrupt jump rejected");
Check(motion.MsToHit(192, 55, 0.115) == null, "Jump cannot trigger a click");

motion.Reset();
for (int i = 0; i <= 10; i++)
    if (i != 7 && i != 8) motion.Add(i * 16, 80 - 0.115 * i * 16, null);
Check(motion.MsToHit(160, 55, null) is >= 56 and <= 59, "Speed from measurements");
Check(motion.MsToHit(180, 55, 0.115) is >= 36 and <= 39, "Brief occlusion");
Check(motion.MsToHit(260, 55, 0.115) == null, "Expired measurement");
motion.Add(310, 60, 0.115);
Check(motion.MsToHit(310, 55, 0.115) == null, "Reacquisition needs fresh motion");

// Exercise discovery and timing together with a fresh background every frame.
motion.Reset();
int firstDue = -1;
for (int i = 0; i <= 32; i++)
{
    int outer = 120 - i * 2;
    graphics.Clear(i % 2 == 0 ? Color.Gold : Color.Orange);
    graphics.FillRectangle(gold, (i * 45) % 475, 0, 100, image.Height);
    DrawTarget(graphics, 220, 170, outer, 55);
    if (i == 27) graphics.Clear(dark);
    var m = RingGameReader.MeasureRing(image, 220, 170, Math.Max(50, outer - 15), outer + 8, colors);
    if (m is { } measured) motion.Add(i * 16, measured.OuterRadius, null);
    if (motion.MsToHit(i * 16, 55, null) is <= 40 && firstDue < 0) firstDue = i;
}
Check(firstDue is >= 29 and <= 31, $"40 ms lead on moving background, frame {firstDue}");

Console.WriteLine($"{checks - failures.Count}/{checks} checks passed");
foreach (string failure in failures) Console.Error.WriteLine(failure);
return failures.Count == 0 ? 0 : 1;
