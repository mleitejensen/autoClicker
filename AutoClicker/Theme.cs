using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AutoClicker;

public static class Theme
{
    // Share the bundled icon across windows and the tray without consulting the shell cache.
    internal static Icon AppIcon { get; } = LoadIcon();

    private static Icon LoadIcon()
    {
        using var stream = typeof(Theme).Assembly.GetManifestResourceStream("Reflex.ico")
            ?? throw new InvalidOperationException("Missing embedded Reflex icon.");
        return new Icon(stream, 32, 32);
    }

    internal static void ApplyTitleBar(IntPtr handle)
    {
        if (SystemInformation.HighContrast) return;

        int enabled = 1;
        NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref enabled, sizeof(int));
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;

        int caption = ColorTranslator.ToWin32(BgBase);
        int text = ColorTranslator.ToWin32(TextPrimary);
        NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
        NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_TEXT_COLOR, ref text, sizeof(int));
    }

    // --- 1. Base / Surface Colors (slate) ---
    public static readonly Color BgDeep          = Color.FromArgb(16, 16, 21);
    public static readonly Color BgBase          = Color.FromArgb(16, 16, 18);
    public static readonly Color BgPanel         = Color.FromArgb(26, 26, 30);
    public static readonly Color BgCard          = Color.FromArgb(38, 38, 45);
    public static readonly Color BgTrack         = Color.FromArgb(48, 48, 56);
    public static readonly Color BgHover         = Color.FromArgb(51, 51, 61);

    // --- 2. Borders ---
    public static readonly Color BorderColor     = Color.FromArgb(43, 43, 49);
    public static readonly Color BorderHover     = Color.FromArgb(119, 114, 136);
    public static readonly Color BorderOutline   = Color.FromArgb(65, 65, 76);

    // --- 3. Text Colors ---
    public static readonly Color TextPrimary     = Color.FromArgb(246, 245, 250);
    public static readonly Color TextMuted       = Color.FromArgb(182, 181, 194);
    public static readonly Color TextTertiary    = Color.FromArgb(208, 207, 221);
    public static readonly Color TextDim         = Color.FromArgb(131, 129, 143);

    public static readonly Font BodyFont = new("Segoe UI", 9.25f);
    public static readonly Font ButtonFont = new("Segoe UI Semibold", 9.25f);
    public static readonly Font HeadingFont = new("Segoe UI Semibold", 10f);

    // --- 4. Accent / Semantic Colors ---
    public static readonly Color AccentGreen     = Color.FromArgb(74, 222, 128);
    public static readonly Color AccentBlue      = Color.FromArgb(123, 230, 163);
    public static readonly Color AccentOrange    = Color.FromArgb(255, 186, 121);
    public static readonly Color AccentYellow    = Color.FromArgb(247, 213, 119);
    public static readonly Color SignalRed       = Color.FromArgb(255, 124, 136);
    public static readonly Color Danger          = Color.FromArgb(195, 66, 84);
    public static readonly Color DangerHover     = Color.FromArgb(218, 83, 99);
    public static readonly Color DangerPress     = Color.FromArgb(165, 54, 71);

    // --- Backward-Compatible Aliases ---
    public static Color Background => BgBase;
    public static Color Card       => BgPanel;
    public static Color Field      => BgCard;
    public static Color Border     => BorderColor;
    public static Color Text       => TextPrimary;
    public static Color Muted      => TextMuted;
    public static Color Accent     => AccentBlue;
    public static Color Success    => AccentGreen;
    public static Color Warning    => AccentOrange;

    // -------------------------------------------------------------------------
    // Component Factories
    // -------------------------------------------------------------------------

    public static CardPanel CreateCard(int x, int y, int width, int height, Color? accent = null) => new(accent)
    {
        Location = new Point(x, y),
        Size     = new Size(width, height),
    };

    public static Label CreateTagLabel(string text, int x, int y, Color accent) => new()
    {
        Text        = char.ToUpperInvariant(text[0]) + text[1..].ToLowerInvariant(),
        Location    = new Point(x, y),
        AutoSize    = true,
        ForeColor   = TextPrimary,
        Font        = HeadingFont,
        UseMnemonic = false,
    };

    public static SegmentRadioButton CreateSegment(string text, int x, int y, int width, bool isChecked, Color? checkedAccent = null)
    {
        var accent = checkedAccent ?? AccentGreen;
        var radio = new SegmentRadioButton
        {
            Text                  = text,
            Appearance            = Appearance.Button,
            FlatStyle             = FlatStyle.Flat,
            Location              = new Point(x, y),
            Size                  = new Size(width, 32),
            TextAlign             = ContentAlignment.MiddleCenter,
            BackColor             = isChecked ? BgCard : BgPanel,
            ForeColor             = isChecked ? TextPrimary : TextMuted,
            Checked               = isChecked,
            Cursor                = Cursors.Hand,
            Font                  = ButtonFont,
            UseMnemonic           = false,
            AccentColor           = accent,
        };
        radio.FlatAppearance.BorderSize         = 1;
        radio.FlatAppearance.BorderColor        = isChecked ? accent : BorderColor;
        radio.FlatAppearance.CheckedBackColor   = BgCard;
        radio.FlatAppearance.MouseOverBackColor = BgHover;

        radio.CheckedChanged += (_, _) =>
        {
            bool c = radio.Checked;
            radio.BackColor = c ? BgCard : BgPanel;
            radio.ForeColor = c ? TextPrimary : TextMuted;
            radio.FlatAppearance.BorderColor = c ? accent : BorderColor;
        };
        return radio;
    }

    public static ComboBox CreateCombo(int x, int y, int width)
    {
        var combo = new DarkComboBox
        {
            Location      = new Point(x, y),
            Size          = new Size(width, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle     = FlatStyle.Flat,
            BackColor     = BgCard,
            ForeColor     = TextPrimary,
            DrawMode      = DrawMode.OwnerDrawFixed,
            ItemHeight    = 22,
            Cursor        = Cursors.Hand,
            Font          = BodyFont,
        };
        return combo;
    }

    public static NumericUpDown CreateNumeric(
        int x, int y, int width, decimal value,
        decimal min = 10, decimal max = 60000, decimal increment = 10) => new DarkNumericUpDown()
    {
        Location    = new Point(x, y),
        Size        = new Size(width, 28),
        Minimum     = min,
        Maximum     = max,
        Value       = value,
        Increment   = increment,
        BackColor   = BgCard,
        ForeColor   = TextPrimary,
        Font        = BodyFont,
    };

    public static CheckBox CreateCheckBox(string text, int x, int y, bool isChecked = false)
    {
        var cb = new DarkCheckBox
        {
            Text      = text,
            Location  = new Point(x, y),
            AutoSize  = true,
            FlatStyle = FlatStyle.Flat,
            ForeColor = TextPrimary,
            Checked   = isChecked,
            Cursor    = Cursors.Hand,
            Font      = BodyFont,
        };
        cb.FlatAppearance.BorderSize         = 1;
        cb.FlatAppearance.BorderColor        = BorderOutline;
        cb.FlatAppearance.CheckedBackColor   = AccentBlue;
        cb.FlatAppearance.MouseOverBackColor = BgHover;
        return cb;
    }

    public static Button CreateButton(string text, int x, int y, int width, Color color, int height = 38, bool isOutline = false)
    {
        bool outlineMode = isOutline || color == Field || color == BgCard;
        Color initialBorder = outlineMode ? (color == Field || color == BgCard ? BorderOutline : color) : color;
        Color initialFore   = outlineMode ? (color == Field || color == BgCard ? TextTertiary : color) : (color == AccentGreen ? Color.Black : Color.White);
        Color initialBack   = outlineMode ? BgCard : color;

        var button = new DarkButton
        {
            Text                  = text,
            Location              = new Point(x, y),
            Size                  = new Size(width, height),
            FlatStyle             = FlatStyle.Flat,
            BackColor             = initialBack,
            ForeColor             = initialFore,
            Font                  = height >= 34 ? HeadingFont : ButtonFont,
            Cursor                = Cursors.Hand,
            UseVisualStyleBackColor = false,
            UseMnemonic           = false,
        };

        button.FlatAppearance.BorderSize         = 1;
        button.FlatAppearance.BorderColor        = initialBorder;
        button.FlatAppearance.MouseOverBackColor = outlineMode ? BgHover : (color == Danger ? DangerHover : ControlPaint.Light(color, 0.15f));
        button.FlatAppearance.MouseDownBackColor = outlineMode ? BgTrack : (color == Danger ? DangerPress : ControlPaint.Dark(color, 0.1f));

        button.EnabledChanged += (_, _) =>
        {
            if (button.Enabled)
            {
                button.BackColor = initialBack;
                button.ForeColor = initialFore;
                button.FlatAppearance.BorderColor = initialBorder;
            }
            else
            {
                button.BackColor = BgPanel;
                button.ForeColor = TextDim;
                button.FlatAppearance.BorderColor = BorderColor;
            }
        };

        return button;
    }

    public static void SetButtonActiveState(Button btn, bool active, Color activeColor, string activeText, string idleText, bool idleOutline = true)
    {
        btn.Text = active ? activeText : idleText;
        if (active)
        {
            btn.BackColor = activeColor;
            btn.ForeColor = activeColor == AccentGreen ? Color.Black : Color.White;
            btn.FlatAppearance.BorderColor = activeColor;
            btn.FlatAppearance.BorderSize = 1;
        }
        else
        {
            if (idleOutline)
            {
                btn.BackColor = BgCard;
                btn.ForeColor = activeColor;
                btn.FlatAppearance.BorderColor = activeColor;
                btn.FlatAppearance.BorderSize = 1;
            }
            else
            {
                btn.BackColor = BgCard;
                btn.ForeColor = TextTertiary;
                btn.FlatAppearance.BorderColor = BorderOutline;
                btn.FlatAppearance.BorderSize = 1;
            }
        }
    }
}

/// <summary>
/// A rounded settings group.
/// </summary>
public sealed class CardPanel : Panel
{
    public CardPanel(Color? accentStripe = null)
    {
        BackColor = Theme.BgPanel;
        DoubleBuffered = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.BgBase);
        using var path = new GraphicsPath();
        const int d = 24;
        int right = Width - d - 1, bottom = Height - d - 1;
        path.AddArc(0, 0, d, d, 180, 90);
        path.AddArc(right, 0, d, d, 270, 90);
        path.AddArc(right, bottom, d, d, 0, 90);
        path.AddArc(0, bottom, d, d, 90, 90);
        path.CloseFigure();
        using var fill = new SolidBrush(BackColor);
        using var edge = new Pen(Theme.BorderColor);
        g.FillPath(fill, path);
        g.DrawPath(edge, path);
    }
}

internal enum StatusKind { Idle, Running, Recording, Paused, Waiting, Success, Warning }

/// <summary>Full-width status with a state indicator and room for two lines.</summary>
public sealed class StatusBadgeLabel : Label
{
    public StatusBadgeLabel()
    {
        AutoSize = false;
        Font = new Font("Segoe UI Semibold", 10.5f);
        UseMnemonic = false;
        DoubleBuffered = true;
        AccessibleRole = AccessibleRole.StatusBar;
    }

    private StatusKind _kind;

    internal void SetStatus(StatusKind kind, string message)
    {
        if (_kind == kind && Text == message) return;
        _kind = kind;
        Text = message;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var (accent, background) = _kind switch
        {
            StatusKind.Running => (Theme.AccentGreen, Color.FromArgb(21, 51, 36)),
            StatusKind.Recording => (Theme.SignalRed, Color.FromArgb(59, 27, 36)),
            StatusKind.Paused or StatusKind.Warning => (Theme.AccentOrange, Color.FromArgb(57, 41, 24)),
            StatusKind.Waiting => (Color.FromArgb(143, 193, 255), Color.FromArgb(26, 40, 61)),
            StatusKind.Success => (Theme.AccentGreen, Theme.BgCard),
            _ => (Theme.TextMuted, Theme.BgCard),
        };
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = DarkDraw.RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 8);
        using var surface = new SolidBrush(background);
        g.FillPath(surface, shape);
        DrawIndicator(g, accent, 21, Height / 2);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(40, 0, Width - 50, Height),
            Theme.TextPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }

    private void DrawIndicator(Graphics g, Color color, int x, int y)
    {
        using var fill = new SolidBrush(color);
        using var stroke = new Pen(color, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (_kind)
        {
            case StatusKind.Running:
                g.FillPolygon(fill, new[] { new Point(x - 5, y - 8), new Point(x + 8, y), new Point(x - 5, y + 8) });
                break;
            case StatusKind.Recording:
                g.DrawEllipse(stroke, x - 8, y - 8, 16, 16);
                g.FillEllipse(fill, x - 4, y - 4, 8, 8);
                break;
            case StatusKind.Paused:
                g.FillRectangle(fill, x - 6, y - 7, 4, 14);
                g.FillRectangle(fill, x + 2, y - 7, 4, 14);
                break;
            case StatusKind.Waiting:
                g.DrawEllipse(stroke, x - 8, y - 8, 16, 16);
                g.DrawLines(stroke, new[] { new Point(x, y - 5), new Point(x, y), new Point(x + 4, y + 2) });
                break;
            case StatusKind.Warning:
                g.DrawEllipse(stroke, x - 8, y - 8, 16, 16);
                g.DrawLine(stroke, x, y - 4, x, y);
                g.FillEllipse(fill, x - 1, y + 3, 2, 2);
                break;
            case StatusKind.Success:
                g.DrawLines(stroke, new[] { new Point(x - 6, y), new Point(x - 2, y + 4), new Point(x + 7, y - 5) });
                break;
            default:
                g.FillEllipse(fill, x - 4, y - 4, 8, 8);
                break;
        }
    }
}

/// <summary>
/// Dark context menu renderer conforming to design.md Section 5.
/// </summary>
public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkMenuColorTable()) { }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.TextPrimary : Theme.TextDim;
        base.OnRenderItemText(e);
    }
}

public sealed class DarkMenuColorTable : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Theme.BgPanel;
    public override Color MenuBorder                 => Theme.BorderColor;
    public override Color MenuItemBorder             => Theme.BorderColor;
    public override Color MenuItemSelected           => Theme.BgCard;
    public override Color MenuItemSelectedGradientBegin => Theme.BgCard;
    public override Color MenuItemSelectedGradientEnd   => Theme.BgCard;
    public override Color MenuItemPressedGradientBegin  => Theme.BgTrack;
    public override Color MenuItemPressedGradientEnd    => Theme.BgTrack;
    public override Color ImageMarginGradientBegin   => Theme.BgPanel;
    public override Color ImageMarginGradientMiddle  => Theme.BgPanel;
    public override Color ImageMarginGradientEnd     => Theme.BgPanel;
    public override Color SeparatorDark              => Theme.BorderColor;
    public override Color SeparatorLight             => Theme.BorderColor;
}
