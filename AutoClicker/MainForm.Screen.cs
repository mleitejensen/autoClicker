using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AutoClicker;

public partial class MainForm
{
    private sealed class ConditionRow
    {
        public ScreenCondition Condition = new();
        public CheckBox Enabled = null!;
        public NumericUpDown MinPercent = null!;
        public Button RegionButton = null!;
        public Button ColorButton = null!;
        public Label Readout = null!;
    }

    private readonly List<ConditionRow> _conditionRows = new();
    private NumericUpDown _screenToleranceNumeric = null!;
    private ComboBox _screenModeCombo = null!;
    private readonly System.Windows.Forms.Timer _screenReadoutTimer = new() { Interval = 300 };
    private readonly ToolTip _conditionColorTip = new();

    private void AddScreenConditionsCard(Panel parent, int pad, int innerPad, int cardWidth, ref int my)
    {
        var card = Theme.CreateCard(pad, my, cardWidth, 164);
        card.Controls.Add(Theme.CreateTagLabel("Bar detection", innerPad, 12, Theme.AccentYellow));

        string[] names = { "Energy", "Health" };
        for (int k = 0; k < names.Length; k++)
        {
            var row = new ConditionRow { Condition = new ScreenCondition { Name = names[k], MinPercent = k == 0 ? 50 : 30 } };
            int y = 40 + k * 58;

            row.Enabled = Theme.CreateCheckBox($"{names[k]} bar", innerPad, y + 4);
            var minLabel = new Label { Text = "Min", Location = new Point(198, y + 5), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
            row.MinPercent = Theme.CreateNumeric(232, y, 60, row.Condition.MinPercent, 1, 100, 5);
            var pctLabel = new Label { Text = "%", Location = new Point(296, y + 5), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };

            row.RegionButton = Theme.CreateButton("Set region", innerPad, y + 30, 100, Theme.BgCard, height: 24, isOutline: true);
            row.ColorButton  = Theme.CreateButton("Pick color", innerPad + 106, y + 30, 100, Theme.BgCard, height: 24, isOutline: true);
            row.Readout = new Label
            {
                Text = "Not set", Location = new Point(innerPad + 214, y + 33), Size = new Size(90, 20),
                ForeColor = Theme.TextMuted, Font = Theme.ButtonFont, UseMnemonic = false,
            };

            var captured = row;
            row.MinPercent.ValueChanged += (_, _) => captured.Condition.MinPercent = (int)captured.MinPercent.Value;
            row.Enabled.CheckedChanged  += (_, _) => captured.Condition.Enabled = captured.Enabled.Checked;
            row.RegionButton.Click += (_, _) => PickConditionRegion(captured);
            row.ColorButton.Click  += (_, _) => PickConditionColor(captured);
            row.ColorButton.MouseUp += (_, e) => { if (e.Button == MouseButtons.Right) ClearConditionColors(captured); };

            row.RegionButton.MouseEnter += (_, _) => ShowRegionOutline(captured.Condition);
            row.RegionButton.MouseLeave += (_, _) => HideRegionOutline();
            row.RegionButton.Click      += (_, _) => HideRegionOutline();

            foreach (Control c in new Control[] { row.Enabled, minLabel, row.MinPercent, pctLabel, row.RegionButton, row.ColorButton, row.Readout })
                card.Controls.Add(c);
            _conditionRows.Add(row);
        }

        var tolLabel = new Label { Text = "Tolerance", Location = new Point(164, 13), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _screenToleranceNumeric = Theme.CreateNumeric(244, 8, 72, 40, 0, 255, 5);
        _screenModeCombo = Theme.CreateCombo(0, 0, 10);
        _screenModeCombo.Items.AddRange(new object[] { "Wait until met", "Stop if not met" });
        _screenModeCombo.SelectedIndex = 0;

        card.Controls.Add(tolLabel);
        card.Controls.Add(_screenToleranceNumeric);

        parent.Controls.Add(card);
        my += card.Height + 8;

        _screenReadoutTimer.Tick += (_, _) => UpdateConditionReadouts();
        _screenReadoutTimer.Start();
    }

    private RegionOutlineForm? _regionOutline;

    private void ShowRegionOutline(ScreenCondition c)
    {
        HideRegionOutline();
        if (c.RegionWidth <= 0 || c.RegionHeight <= 0) return;
        _regionOutline = new RegionOutlineForm(c.Region, Theme.AccentYellow);
        _regionOutline.Show();
    }

    private void HideRegionOutline()
    {
        _regionOutline?.Close();
        _regionOutline?.Dispose();
        _regionOutline = null;
    }

    // Paints the button in the picked colour, with text colour chosen for contrast
    private static void ApplyPickedColor(Button button, ScreenCondition c)
    {
        if (!c.HasColor) return;
        var fill = c.FillColor;
        bool lightFill = (fill.R * 299 + fill.G * 587 + fill.B * 114) / 1000 > 140;
        var text = lightFill ? Color.Black : Color.White;
        if (button.BackColor == fill && button.ForeColor == text) return;

        button.BackColor = fill;
        button.ForeColor = text;
        button.FlatAppearance.BorderColor = ControlPaint.Light(fill, 0.4f);
        button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(fill, 0.2f);
        button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(fill, 0.15f);
    }

    // Shows the primary color's hex, plus a count of any extra colors picked for recoloring bars
    private static string ColorButtonText(ScreenCondition c)
    {
        if (!c.HasColor) return "Pick color";
        string hex = $"#{c.FillColor.R:X2}{c.FillColor.G:X2}{c.FillColor.B:X2}";
        return c.ExtraColorsArgb.Count == 0 ? $"◉ {hex}" : $"◉ {hex}+{c.ExtraColorsArgb.Count}";
    }

    private static string ColorButtonTip(ScreenCondition c)
    {
        const string hint = "Click to add a fill color - click again for each shade the bar uses " +
                             "(e.g. its low-health yellow/red stage). Right-click to clear.";
        if (!c.HasColor) return hint;
        var hexes = c.AllColors.Select(col => $"#{col.R:X2}{col.G:X2}{col.B:X2}");
        return $"Colors: {string.Join(", ", hexes)}\n{hint}";
    }

    private void PickConditionRegion(ConditionRow row)
    {
        using var picker = new RegionPickerForm();
        if (picker.ShowDialog(this) == DialogResult.OK)
        {
            row.Condition.Region = picker.SelectedRegion;
            UpdateConditionReadouts();
        }
    }

    private void PickConditionColor(ConditionRow row)
    {
        using var picker = new CoordinatePickerForm();
        if (picker.ShowDialog(this) == DialogResult.OK && picker.SelectedPoint.HasValue)
        {
            // Give the overlay time to disappear before sampling the real screen
            Application.DoEvents();
            Thread.Sleep(120);
            // Adds rather than replaces, so bars that recolor as they deplete (e.g. a health bar
            // that goes green -> yellow -> red) can have every stage's color picked in turn.
            row.Condition.AddColor(ScreenCondition.SamplePixel(picker.SelectedPoint.Value));
            UpdateConditionReadouts();
        }
    }

    private void ClearConditionColors(ConditionRow row)
    {
        row.Condition.ClearColors();
        UpdateConditionReadouts();
    }

    private void UpdateConditionReadouts()
    {
        if (!_routineContainerPanel.Visible || WindowState == FormWindowState.Minimized) return;

        int tol = (int)_screenToleranceNumeric.Value;
        foreach (var row in _conditionRows)
        {
            var c = row.Condition;
            row.RegionButton.Text = c.RegionWidth > 0 ? $"▭ {c.RegionWidth}×{c.RegionHeight}" : "Set region";
            row.ColorButton.Text  = ColorButtonText(c);
            ApplyPickedColor(row.ColorButton, c);
            _conditionColorTip.SetToolTip(row.ColorButton, ColorButtonTip(c));

            double level = c.Measure(tol);
            if (level < 0)
            {
                row.Readout.Text = "Not set";
                row.Readout.ForeColor = Theme.TextMuted;
            }
            else
            {
                bool met = level >= c.MinPercent;
                row.Readout.Text = $"{level:F0}% {(met ? "✓ Met" : "✗ Low")}";
                row.Readout.ForeColor = met ? Theme.AccentGreen : Theme.SignalRed;
            }
        }
    }

    private ScreenGate? BuildScreenGate()
    {
        var active = _conditionRows
            .Select(r => r.Condition)
            .Where(c => c.Enabled && c.IsConfigured)
            .Select(c => c.Clone())
            .ToList();
        if (active.Count == 0) return null;

        return new ScreenGate
        {
            Conditions   = active,
            Tolerance    = (int)_screenToleranceNumeric.Value,
            WaitUntilMet = _screenModeCombo.SelectedIndex == 0,
        };
    }

    private void OnMacroWaitingChanged(string? conditionName)
    {
        if (IsDisposed || Disposing) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (!_macroPlayer.IsPlaying) return;
                if (conditionName is null)
                {
                    _statusLabel.SetStatus(StatusKind.Running, "Playing macro…");
                }
                else
                {
                    _statusLabel.SetStatus(StatusKind.Waiting, $"Waiting · {conditionName} too low");
                }
            }));
        }
        catch
        {
            // Form may be closing
        }
    }

    private void LoadScreenSettings(AppSettings s)
    {
        SetClamped(_screenToleranceNumeric, s.ScreenTolerance);
        _screenModeCombo.SelectedIndex = s.ScreenWaitUntilMet ? 0 : 1;

        for (int i = 0; i < _conditionRows.Count && i < s.ScreenConditions.Count; i++)
        {
            var row = _conditionRows[i];
            var saved = s.ScreenConditions[i];
            row.Condition = saved;
            row.Enabled.Checked = saved.Enabled;
            SetClamped(row.MinPercent, saved.MinPercent);
        }
    }

    private void SaveScreenSettings(AppSettings s)
    {
        s.ScreenTolerance = (int)_screenToleranceNumeric.Value;
        s.ScreenWaitUntilMet = _screenModeCombo.SelectedIndex == 0;
        s.ScreenConditions = _conditionRows.Select(r => r.Condition).ToList();
    }
}
