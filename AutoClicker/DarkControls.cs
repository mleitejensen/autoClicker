using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AutoClicker;

/// <summary>Button that never shows the dotted/accent focus rectangle.</summary>
public sealed class DarkButton : Button
{
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Height < 24 || Image != null || BackColor == Color.Transparent)
        {
            base.OnPaint(e);
            return;
        }
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.BgBase);
        bool hot = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
        var color = hot ? (MouseButtons == MouseButtons.Left ? FlatAppearance.MouseDownBackColor :
            FlatAppearance.MouseOverBackColor) : BackColor;
        using var path = DarkDraw.RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 8);
        using var fill = new SolidBrush(color);
        g.FillPath(fill, path);
        if (Focused && ShowFocusCues)
        {
            using var edge = new Pen(Theme.TextPrimary);
            g.DrawPath(edge, path);
        }
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? ForeColor : Theme.TextDim,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}

/// <summary>Segmented tab radio without the focus rectangle.</summary>
public sealed class SegmentRadioButton : RadioButton
{
    public Color AccentColor { get; set; } = Theme.AccentBlue;

    public bool FillWhenIdle { get; set; } = true;

    public SegmentRadioButton()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        MouseEnter += (_, _) => Invalidate();
        MouseLeave += (_, _) => Invalidate();
    }

    protected override bool ShowFocusCues => false;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool hot = ClientRectangle.Contains(PointToClient(Cursor.Position));
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);

        g.Clear(Parent?.BackColor ?? Theme.BgPanel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = DarkDraw.RoundRect(rect, 8);
        using var fill = new SolidBrush(Checked ? Color.FromArgb(24, 61, 41) :
            hot ? Theme.BgHover : Theme.BgCard);
        if (Checked || hot || FillWhenIdle)
            g.FillPath(fill, shape);
        if (Focused && ShowFocusCues)
        {
            using var outline = new Pen(Theme.AccentBlue);
            g.DrawPath(outline, shape);
        }
        var textRect = ClientRectangle;
        TextRenderer.DrawText(g, Text, Font, textRect, Checked ? Theme.AccentGreen : (hot ? Theme.TextTertiary : Theme.TextMuted),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}

public sealed class DarkCheckBox : CheckBox
{
    public Color AccentColor { get; set; } = Theme.AccentBlue;

    public override Size GetPreferredSize(Size proposedSize) => DarkDraw.ChoiceSize(Text, Font);

    public DarkCheckBox()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        MouseEnter += (_, _) => Invalidate();
        MouseLeave += (_, _) => Invalidate();
    }

    protected override bool ShowFocusCues => false;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.BgPanel);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        bool hot = ClientRectangle.Contains(PointToClient(Cursor.Position));
        var box = new Rectangle(0, (Height - 14) / 2, 14, 14);
        using var path = DarkDraw.RoundRect(box, 3);

        if (!Enabled)
        {
            using var dis = new Pen(Theme.BorderColor);
            g.DrawPath(dis, path);
        }
        else if (Checked)
        {
            using var fill = new SolidBrush(AccentColor);
            g.FillPath(fill, path);
            using var tick = new Pen(Color.Black, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(tick, new[] { new PointF(3.4f, box.Y + 7.4f), new PointF(6f, box.Y + 10f), new PointF(10.8f, box.Y + 4.2f) });
        }
        else
        {
            using var back = new SolidBrush(Theme.BgCard);
            g.FillPath(back, path);
            using var border = new Pen(hot ? Theme.BorderHover : Theme.BorderOutline);
            g.DrawPath(border, path);
        }

        var textRect = new Rectangle(box.Right + 6, 0, Width - box.Right - 6, Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : Theme.TextDim,
            TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}

public sealed class DarkRadioButton : RadioButton
{
    public Color AccentColor { get; set; } = Theme.AccentBlue;

    public override Size GetPreferredSize(Size proposedSize) => DarkDraw.ChoiceSize(Text, Font);

    public DarkRadioButton()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        MouseEnter += (_, _) => Invalidate();
        MouseLeave += (_, _) => Invalidate();
    }

    protected override bool ShowFocusCues => false;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.BgPanel);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        bool hot = ClientRectangle.Contains(PointToClient(Cursor.Position));
        var ring = new Rectangle(0, (Height - 14) / 2, 13, 13);
        using var back = new SolidBrush(Theme.BgCard);
        g.FillEllipse(back, ring);
        using var border = new Pen(Checked ? AccentColor : (hot ? Theme.BorderHover : Theme.BorderOutline));
        g.DrawEllipse(border, ring);
        if (Checked)
        {
            using var dot = new SolidBrush(AccentColor);
            g.FillEllipse(dot, new Rectangle(ring.X + 3, ring.Y + 3, 7, 7));
        }

        var textRect = new Rectangle(ring.Right + 6, 0, Width - ring.Right - 6, Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : Theme.TextDim,
            TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}

/// <summary>Drop-down list whose arrow button and border are painted in the dark theme.</summary>
public sealed class DarkComboBox : ComboBox
{
    private const TextFormatFlags LabelFlags = TextFormatFlags.VerticalCenter |
        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
        TextFormatFlags.NoPadding;

    public DarkComboBox()
    {
        // Paint the closed field once, without the native square frame underneath.
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        MouseEnter += (_, _) => Invalidate();
        MouseLeave += (_, _) => Invalidate();
        GotFocus += (_, _) => Invalidate();
        LostFocus += (_, _) => Invalidate();
        DropDown += (_, _) => Invalidate();
        DropDownClosed += (_, _) => Invalidate();
        SelectedIndexChanged += (_, _) => Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var surface = Parent;
        while (surface?.BackColor == Color.Transparent) surface = surface.Parent;
        g.Clear(surface?.BackColor ?? Theme.BgPanel);
        if (Width < 20 || Height < 14) return;

        bool open = DroppedDown;
        bool focused = Enabled && (open || (Focused && ShowFocusCues));
        bool hover = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = DarkDraw.RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 7);
        using var fill = new SolidBrush(hover ? Theme.BgHover : Theme.BgCard);
        using var edge = new Pen(focused ? Theme.AccentGreen : hover ? Theme.BorderHover : Theme.BorderOutline);
        g.FillPath(fill, shape);
        g.DrawPath(edge, shape);

        bool narrow = Width < 86;
        int inset = narrow ? 5 : 10;
        int arrowWidth = narrow ? 18 : 26;
        var textRect = new Rectangle(inset, 0, Math.Max(1, Width - inset - arrowWidth), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : Theme.TextDim, LabelFlags);

        float x = Width - arrowWidth / 2f, y = Height / 2f;
        float dy = open ? -1.75f : 1.75f;
        using var arrow = new Pen(!Enabled ? Theme.TextDim : focused ? Theme.AccentGreen : Theme.TextTertiary, 1.6f)
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
        };
        g.DrawLines(arrow, new[] { new PointF(x - 3.5f, y - dy), new PointF(x, y + dy), new PointF(x + 3.5f, y - dy) });
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || (e.State & DrawItemState.ComboBoxEdit) != 0) return;
        bool highlighted = (e.State & DrawItemState.Selected) != 0;
        bool current = e.Index == SelectedIndex;
        using var fill = new SolidBrush(highlighted ? Theme.BgHover : Theme.BgCard);
        e.Graphics.FillRectangle(fill, e.Bounds);
        var rect = Rectangle.Inflate(e.Bounds, Width < 86 ? -5 : -10, 0);
        TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, rect,
            current ? Theme.AccentGreen : Theme.TextPrimary, LabelFlags);
    }
}

/// <summary>Keep the built-in number editor, spin repeat, keyboard and wheel behavior.</summary>
public sealed class DarkNumericUpDown : NumericUpDown
{
    private readonly TextBox _editor;
    private readonly Control _spinner;

    public DarkNumericUpDown()
    {
        DoubleBuffered = true;
        BorderStyle = BorderStyle.None;

        _editor = Controls[0] as TextBox ?? (TextBox)Controls[1];
        _spinner = Controls[0] == _editor ? Controls[1] : Controls[0];
        _editor.AutoSize = false;
        _spinner.Paint += PaintSpin;
        _spinner.MouseMove += (_, _) => _spinner.Invalidate();
        _spinner.MouseLeave += (_, _) => _spinner.Invalidate();
        foreach (Control child in Controls)
        {
            child.MouseEnter += (_, _) => Invalidate();
            child.MouseLeave += (_, _) => Invalidate();
        }
        Enter += (_, _) => Invalidate();
        Leave += (_, _) => Invalidate();
        MouseEnter += (_, _) => Invalidate();
        MouseLeave += (_, _) => Invalidate();
    }

    // UpDownBase normally fixes the height to the edit font, leaving no vertical padding.
    public override Size MinimumSize
    {
        get => new(base.MinimumSize.Width, 28);
        set => base.MinimumSize = value;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) LayoutFields();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutFields();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        LayoutFields();
    }

    // UpDownBase otherwise restores the native, unpadded edit bounds on each resize.
    protected override void OnTextBoxResize(object? source, EventArgs e) { }

    private void LayoutFields()
    {
        if (_editor == null || _spinner == null) return;
        int inset = Width < 76 ? 5 : 8;
        int spinWidth = Width < 64 ? 18 : 22;
        _spinner.SetBounds(Width - spinWidth - 4, 2, spinWidth, Height - 4);
        _editor.SetBounds(inset, (Height - Font.Height) / 2, Math.Max(1, _spinner.Left - inset - 2), Font.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.BgPanel);
        using var shape = DarkDraw.RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 7);
        using var fill = new SolidBrush(BackColor);
        g.FillPath(fill, shape);
        bool hot = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
        using var edge = new Pen(ContainsFocus ? Theme.AccentGreen : hot ? Theme.BorderHover : Theme.BorderOutline);
        g.DrawPath(edge, shape);
    }

    private void PaintSpin(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var pt = _spinner.PointToClient(Cursor.Position);
        int half = _spinner.Height / 2;
        for (int i = 0; i < 2; i++)
        {
            var area = new Rectangle(0, i * half, _spinner.Width, half);
            bool hot = Enabled && area.Contains(pt);
            if (hot)
            {
                using var hover = new SolidBrush(Theme.BgHover);
                using var shape = DarkDraw.RoundRect(area, 4);
                g.FillPath(hover, shape);
            }
            using var pen = new Pen(!Enabled ? Theme.TextDim : hot ? Theme.AccentGreen : Theme.TextTertiary, 1.65f)
                { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float x = area.Width / 2f, y = area.Top + half / 2f;
            float d = i == 0 ? 1.8f : -1.8f;
            g.DrawLines(pen, new[] { new PointF(x - 3.5f, y + d), new PointF(x, y - d), new PointF(x + 3.5f, y + d) });
        }
        using var divider = new Pen(Theme.BorderOutline);
        g.DrawLine(divider, 0, 3, 0, _spinner.Height - 4);
    }
}

internal static class DarkDraw
{
    public static Size ChoiceSize(string text, Font font)
    {
        var size = TextRenderer.MeasureText(text, font, Size.Empty,
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        return new Size(size.Width + 24, Math.Max(20, size.Height + 2));
    }

    public static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
