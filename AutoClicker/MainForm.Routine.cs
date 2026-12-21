using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace AutoClicker;

public partial class MainForm
{
    private Panel _routineContainerPanel = null!;
    private ListBox _routineList = null!;
    private NumericUpDown _routineRepeatNumeric = null!;
    private RadioButton _tabRoutineRadio = null!;
    private readonly List<RoutineStep> _routineSteps = new();
    private readonly RoutineRunner _routineRunner = new();

    private void AddRoutinePanel(int pad, int innerPad, int cardWidth)
    {
        int ry = 0;
        _routineContainerPanel = CreatePage();

        // --- Steps card ---
        var stepsCard = Theme.CreateCard(pad, ry, cardWidth, 168);
        stepsCard.Controls.Add(Theme.CreateTagLabel("ROUTINE STEPS", innerPad, 6, Theme.AccentOrange));

        _routineList = new ListBox
        {
            Location      = new Point(innerPad, 30),
            Size          = new Size(cardWidth - innerPad * 2, 92),
            BackColor     = Theme.BgCard,
            ForeColor     = Theme.TextPrimary,
            BorderStyle   = BorderStyle.None,
            Font          = Theme.BodyFont,
            DrawMode      = DrawMode.OwnerDrawFixed,
            ItemHeight    = 23,
            IntegralHeight = false,
        };
        _routineList.HandleCreated += (_, _) => NativeMethods.SetWindowTheme(_routineList.Handle, "DarkMode_Explorer", null);
        _routineList.DrawItem += DrawRoutineItem;
        _routineList.DoubleClick += (_, _) => EditRoutineStep();

        var addBtn  = Theme.CreateButton("+ Add",  innerPad,       130, 70, Theme.AccentGreen, height: 28, isOutline: true);
        var editBtn = Theme.CreateButton("Edit",  innerPad + 76,  130, 70, Theme.AccentBlue,  height: 28, isOutline: true);
        var upBtn   = Theme.CreateButton("▲",       innerPad + 152, 130, 40, Theme.BgCard, height: 28, isOutline: true);
        var downBtn = Theme.CreateButton("▼",       innerPad + 198, 130, 40, Theme.BgCard, height: 28, isOutline: true);
        var delBtn  = Theme.CreateButton("Delete",  innerPad + 244, 130, 60, Theme.SignalRed, height: 28, isOutline: true);

        addBtn.Click  += (_, _) => AddRoutineStep();
        editBtn.Click += (_, _) => EditRoutineStep();
        upBtn.Click   += (_, _) => MoveRoutineStep(-1);
        downBtn.Click += (_, _) => MoveRoutineStep(1);
        delBtn.Click  += (_, _) => DeleteRoutineStep();

        stepsCard.Controls.Add(_routineList);
        foreach (var b in new Control[] { addBtn, editBtn, upBtn, downBtn, delBtn }) stepsCard.Controls.Add(b);
        _routineContainerPanel.Controls.Add(stepsCard);
        ry = stepsCard.Bottom + 8;

        // --- Bars card ---
        AddScreenConditionsCard(_routineContainerPanel, pad, innerPad, cardWidth, ref ry);

        // --- Run card ---
        var runCard = Theme.CreateCard(pad, ry, cardWidth, 76);
        runCard.Controls.Add(Theme.CreateTagLabel("Repeat", innerPad, 12, Theme.TextPrimary));
        _routineRepeatNumeric = Theme.CreateNumeric(88, 8, 84, 0, 0, 100000, 1);
        runCard.Controls.Add(_routineRepeatNumeric);
        runCard.Controls.Add(new Label
        {
            Text = "times (0 = forever)", Location = new Point(innerPad + 168, 13), AutoSize = true,
            ForeColor = Theme.TextMuted, Font = Theme.BodyFont,
        });

        var openBtn = Theme.CreateButton("Open routine…", innerPad, 42, 148, Theme.BgCard, height: 26, isOutline: true);
        var saveBtn = Theme.CreateButton("Save routine…", innerPad + 156, 42, 148, Theme.BgCard, height: 26, isOutline: true);
        openBtn.Click += (_, _) => LoadRoutineFromFile();
        saveBtn.Click += (_, _) => SaveRoutineToFile();
        runCard.Controls.Add(openBtn);
        runCard.Controls.Add(saveBtn);

        _routineContainerPanel.Controls.Add(runCard);
        Controls.Add(_routineContainerPanel);

        _routineRunner.StepChanged += OnRoutineStepChanged;
        _routineRunner.Finished    += OnRoutineFinished;
        RefreshRoutineList();
    }

    private int _routineActiveIndex = -1;

    private void DrawRoutineItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _routineSteps.Count) return;

        bool selected = (e.State & DrawItemState.Selected) != 0;
        bool active = e.Index == _routineActiveIndex;
        using var back = new SolidBrush(selected ? Theme.BgHover : Theme.BgCard);
        e.Graphics.FillRectangle(back, e.Bounds);

        var numColor  = active ? Theme.AccentGreen : Theme.TextMuted;
        var textColor = active ? Theme.AccentGreen : (selected ? Theme.TextPrimary : Theme.TextTertiary);
        using var numBrush  = new SolidBrush(numColor);
        using var textBrush = new SolidBrush(textColor);
        using var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };

        e.Graphics.DrawString($"{e.Index + 1}", Theme.ButtonFont, numBrush, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, 22, e.Bounds.Height), sf);
        e.Graphics.DrawString(_routineSteps[e.Index].Describe(), e.Font ?? Font, textBrush,
            new Rectangle(e.Bounds.X + 28, e.Bounds.Y, e.Bounds.Width - 32, e.Bounds.Height), sf);
    }

    private void RefreshRoutineList(int? select = null)
    {
        _routineList.BeginUpdate();
        _routineList.Items.Clear();
        foreach (var s in _routineSteps) _routineList.Items.Add(s.Describe());
        _routineList.EndUpdate();
        if (select.HasValue && select.Value >= 0 && select.Value < _routineSteps.Count)
            _routineList.SelectedIndex = select.Value;
    }

    private void AddRoutineStep()
    {
        using var dlg = new RoutineStepForm(null, _routineSteps.Count);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        int at = _routineList.SelectedIndex >= 0 ? _routineList.SelectedIndex + 1 : _routineSteps.Count;
        _routineSteps.Insert(at, dlg.Result);
        RefreshRoutineList(at);
    }

    private void EditRoutineStep()
    {
        int i = _routineList.SelectedIndex;
        if (i < 0) return;

        using var dlg = new RoutineStepForm(_routineSteps[i], _routineSteps.Count);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        _routineSteps[i] = dlg.Result;
        RefreshRoutineList(i);
    }

    private void MoveRoutineStep(int delta)
    {
        int i = _routineList.SelectedIndex;
        int j = i + delta;
        if (i < 0 || j < 0 || j >= _routineSteps.Count) return;

        (_routineSteps[i], _routineSteps[j]) = (_routineSteps[j], _routineSteps[i]);
        RefreshRoutineList(j);
    }

    private void DeleteRoutineStep()
    {
        int i = _routineList.SelectedIndex;
        if (i < 0) return;

        _routineSteps.RemoveAt(i);
        RefreshRoutineList(Math.Min(i, _routineSteps.Count - 1));
    }

    private MacroSequence? LoadRoutineMacro(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return _currentMacro;
        try
        {
            return JsonSerializer.Deserialize<MacroSequence>(File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
    }

    private void StartRoutine()
    {
        if (_routineRunner.IsRunning) return;
        if (_routineSteps.Count == 0)
        {
            _statusLabel.SetStatus(StatusKind.Warning, "Add at least one routine step");
            return;
        }

        StopAll();
        SetRoutineRunningStatus();

        var bars = _conditionRows.Select(r => r.Condition.Clone()).ToList();
        _routineRunner.Start(_routineSteps, bars, (int)_screenToleranceNumeric.Value, (int)_routineRepeatNumeric.Value, LoadRoutineMacro);
        RefreshToggle();
    }

    private void SetRoutineRunningStatus()
    {
        _statusLabel.SetStatus(StatusKind.Running, "Routine running…");
    }

    private void StopRoutine()
    {
        if (!_routineRunner.IsRunning) return;
        _routineRunner.Stop();
    }

    private void OnRoutineStepChanged(int index, int total, int loop, string description)
    {
        if (IsDisposed || Disposing) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (!_routineRunner.IsRunning) return;
                _routineActiveIndex = index;
                _routineList.Invalidate();
                _statusLabel.SetStatus(StatusKind.Running, $"Step {index + 1}/{total} · {description}");
            }));
        }
        catch
        {
            // Form may be closing
        }
    }

    private void OnRoutineFinished(bool completed, string? error)
    {
        if (IsDisposed || Disposing) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                _routineActiveIndex = -1;
                _routineList.Invalidate();

                RefreshToggle();
                if (error != null)
                {
                    _statusLabel.SetStatus(StatusKind.Warning, $"Routine stopped · {error}");
                }
                else if (completed)
                {
                    _statusLabel.SetStatus(StatusKind.Success, "Routine finished");
                }
                else
                {
                    _statusLabel.SetStatus(StatusKind.Idle, "Routine stopped");
                }
            }));
        }
        catch
        {
            // Form may be closing
        }
    }

    private sealed class RoutineFile
    {
        public List<RoutineStep> Steps { get; set; } = new();
        public int Repeat { get; set; }
        public int Tolerance { get; set; } = 40;
        public List<ScreenCondition> Bars { get; set; } = new();
    }

    private void SaveRoutineToFile()
    {
        if (_routineSteps.Count == 0)
        {
            MessageBox.Show(this, "Add at least one step before saving.", "Save Routine", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var sfd = new SaveFileDialog
        {
            Filter = "Routine Files (*.routine.json)|*.routine.json|JSON Files (*.json)|*.json",
            Title = "Save Routine",
            FileName = "routine.routine.json",
        };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var data = new RoutineFile
            {
                Steps = _routineSteps.Select(x => x.Clone()).ToList(),
                Repeat = (int)_routineRepeatNumeric.Value,
                Tolerance = (int)_screenToleranceNumeric.Value,
                Bars = _conditionRows.Select(r => r.Condition.Clone()).ToList(),
            };
            File.WriteAllText(sfd.FileName, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            _statusLabel.SetStatus(StatusKind.Success, "Routine saved");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save routine: {ex.Message}", "Save Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void LoadRoutineFromFile()
    {
        if (_routineRunner.IsRunning) return;

        using var ofd = new OpenFileDialog
        {
            Filter = "Routine Files (*.routine.json)|*.routine.json|JSON Files (*.json)|*.json|All Files (*.*)|*.*",
            Title = "Open Routine",
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var data = JsonSerializer.Deserialize<RoutineFile>(File.ReadAllText(ofd.FileName));
            if (data == null) throw new InvalidDataException("Empty routine file");

            _routineSteps.Clear();
            _routineSteps.AddRange(data.Steps);
            SetClamped(_routineRepeatNumeric, data.Repeat);
            SetClamped(_screenToleranceNumeric, data.Tolerance);

            for (int i = 0; i < _conditionRows.Count && i < data.Bars.Count; i++)
            {
                var row = _conditionRows[i];
                row.Condition = data.Bars[i];
                row.Enabled.Checked = data.Bars[i].Enabled;
                SetClamped(row.MinPercent, data.Bars[i].MinPercent);
            }

            RefreshRoutineList(0);
            _statusLabel.SetStatus(StatusKind.Success, $"Loaded routine ({_routineSteps.Count} steps)");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not load routine: {ex.Message}", "Load Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void LoadRoutineSettings(AppSettings s)
    {
        _routineSteps.Clear();
        _routineSteps.AddRange(s.RoutineSteps);
        SetClamped(_routineRepeatNumeric, s.RoutineRepeat);
        RefreshRoutineList();
    }

    private void SaveRoutineSettings(AppSettings s)
    {
        s.RoutineSteps = _routineSteps.Select(x => x.Clone()).ToList();
        s.RoutineRepeat = (int)_routineRepeatNumeric.Value;
    }
}
