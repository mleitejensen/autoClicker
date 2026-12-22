using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;

namespace AutoClicker;

/// <summary>
/// Main application window. Lets the user choose a mouse button or keyboard key,
/// set a repeat interval, then start or stop the selected mode with the global toggle.
/// </summary>
public partial class MainForm : Form
{
    private const int HOTKEY_START_ID = 1;

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AutoClicker", "settings.json");

    public enum AppMode { AutoClicker, Macro, Routine, Settings }
    private AppMode _currentMode = AppMode.AutoClicker;

    #region UI Controls

    // Tabs & views
    private RadioButton   _tabClickerRadio = null!;
    private RadioButton   _tabMacroRadio = null!;
    private Panel         _clickerContainerPanel = null!;
    private Panel         _macroContainerPanel = null!;

    // Input card
    private RadioButton   _mouseRadio = null!;
    private RadioButton   _keyboardRadio = null!;
    private ComboBox      _mouseButtonCombo = null!;
    private ComboBox      _mouseClickTypeCombo = null!;
    private ComboBox      _keyCombo = null!;
    private CheckBox      _keyCtrlCheck = null!;
    private CheckBox      _keyShiftCheck = null!;
    private CheckBox      _keyAltCheck = null!;
    private Panel         _mouseOptionsPanel = null!;
    private Panel         _keyboardOptionsPanel = null!;

    // Location card
    private RadioButton   _locationCursorRadio = null!;
    private RadioButton   _locationFixedRadio = null!;
    private Panel         _fixedLocationPanel = null!;
    private NumericUpDown _fixedXNumeric = null!;
    private NumericUpDown _fixedYNumeric = null!;
    private Button        _pickCoordsButton = null!;
    private CheckBox      _jitterCheck = null!;
    private NumericUpDown _jitterNumeric = null!;

    // Interval card
    private NumericUpDown _intervalNumeric = null!;
    private CheckBox      _randomIntervalCheckBox = null!;
    private Panel         _intervalRangePanel = null!;
    private NumericUpDown _minimumIntervalNumeric = null!;
    private NumericUpDown _maximumIntervalNumeric = null!;
    private Panel         _intervalCard = null!;

    // Limits & timing card
    private NumericUpDown _startDelayNumeric = null!;
    private CheckBox      _holdCheckBox = null!;
    private CheckBox      _limitCheckBox = null!;
    private NumericUpDown _limitNumeric = null!;
    private ComboBox      _limitUnitCombo = null!;

    // Hotkeys & window settings card
    private ComboBox      _hotkeyStartCombo = null!;
    private CheckBox      _alwaysOnTopCheck = null!;
    private CheckBox      _pauseOnMoveCheck = null!;
    private CheckBox      _closeToTrayCheck = null!;

    // Action buttons & status
    private StatusBadgeLabel _statusLabel = null!;

    // Macro controls
    private Button        _macroRecButton = null!;
    private Label         _macroInfoLabel = null!;
    private Button        _macroClearButton = null!;
    private ComboBox      _macroSpeedCombo = null!;
    private ComboBox      _macroRepeatCombo = null!;
    private CheckBox      _macroMouseMoveCheck = null!;
    private CheckBox      _macroPauseOnMoveCheck = null!;
    private Button        _macroLoadButton = null!;
    private Button        _macroSaveButton = null!;
    private Label         _macroFileLabel = null!;

    // Tray icon
    private NotifyIcon    _trayIcon = null!;

    #endregion

    private enum Phase { Idle, Countdown, Running }

    private Phase  _phase = Phase.Idle;
    private long   _countdownEndTicks;
    private long   _runStartTicks;
    private int    _clickCount;
    private Action? _releaseHeld;

    // Movement monitoring
    private Point  _lastTrackedMousePoint;

    // High-resolution click timer + lightweight UI update timer
    private readonly HighResTimer _highResTimer = new();
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 100 };

    // Macro recorder and player
    private readonly InputRecorder _inputRecorder = new();
    private readonly MacroPlayer   _macroPlayer   = new();
    private MacroSequence          _currentMacro  = new();
    private string?                _lastLoadedMacroPath;

    public MainForm()
    {
        Text            = "Reflex";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox     = false;
        StartPosition   = FormStartPosition.CenterScreen;

        Icon = Theme.AppIcon;

        BuildUI();
        BuildTrayIcon(Theme.AppIcon);

        _statusTimer.Tick += OnStatusTick;

        _inputRecorder.ActionRecorded += OnMacroActionRecorded;
        _macroPlayer.ProgressChanged += OnMacroPlaybackProgress;
        _macroPlayer.PlaybackFinished += OnMacroPlaybackFinished;
        _macroPlayer.WaitingChanged += OnMacroWaitingChanged;

        LoadSettings();

        Load += (_, _) =>
        {
            RegisterConfiguredHotkeys();
            UpdateMacroButtonLabels();
            UpdateMacroInfo();
        };
        // WinForms raises ResizeEnd when a title-bar drag finishes, too.
        ResizeEnd += (_, _) => SaveSettings();
        FormClosing += OnFormClosing;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyTitleBar(Handle);
    }

    // -------------------------------------------------------------------------
    // Global Hotkeys
    // -------------------------------------------------------------------------

    private Button _toggleButton = null!;
    private Label _keyLabel = null!;
    private bool _keyRegistered;
    private string ToggleKey => _hotkeyStartCombo.SelectedItem?.ToString() ?? "F6";

    private void RegisterConfiguredHotkeys()
    {
        UnregisterHotkeys();
        const uint noRepeat = 0x4000;
        _keyRegistered = KeyRegistry.HotkeyKeys.TryGetValue(ToggleKey, out var key)
            && NativeMethods.RegisterHotKey(Handle, HOTKEY_START_ID, noRepeat, (uint)key);
        _keyLabel.Text = _keyRegistered ? "Global toggle" : "Key unavailable";
        _keyLabel.ForeColor = _keyRegistered ? Theme.TextPrimary : Theme.AccentOrange;
        RefreshToggle();
    }

    private void UnregisterHotkeys() => NativeMethods.UnregisterHotKey(Handle, HOTKEY_START_ID);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_START_ID)
            ToggleSelected();
        base.WndProc(ref m);
    }

    private bool Busy => _phase != Phase.Idle || _inputRecorder.IsRecording ||
        _macroPlayer.IsPlaying || _routineRunner.IsRunning;

    private void ToggleSelected()
    {
        if (Busy) StopAll();
        else if (_currentMode == AppMode.Macro) StartMacroPlayback();
        else if (_currentMode == AppMode.Routine) StartRoutine();
        else StartClicking();
    }

    private void RefreshToggle()
    {
        bool busy = Busy;
        _toggleButton.Text = _inputRecorder.IsRecording ? "Stop recording" :
            _macroPlayer.IsPlaying ? "Stop playback" :
            _routineRunner.IsRunning ? "Stop routine" :
            _phase != Phase.Idle ? "Stop clicker" :
            _currentMode == AppMode.Macro ? "Play macro" :
            _currentMode == AppMode.Routine ? "Start routine" : "Start clicker";
        if (_keyRegistered) _toggleButton.Text += $"  ·  {ToggleKey}";
        _toggleButton.BackColor = _toggleButton.FlatAppearance.BorderColor = busy ? Theme.Danger : Theme.AccentGreen;
        _toggleButton.ForeColor = busy ? Color.White : Theme.BgDeep;
        _toggleButton.FlatAppearance.MouseOverBackColor = busy ? Theme.DangerHover : ControlPaint.Light(Theme.AccentGreen);
        _toggleButton.FlatAppearance.MouseDownBackColor = busy ? Theme.DangerPress : ControlPaint.Dark(Theme.AccentGreen);
        _hotkeyStartCombo.Enabled = !busy;
        _macroRecButton.Enabled = !busy || _inputRecorder.IsRecording;
    }

    private void StopAll()
    {
        if (_phase != Phase.Idle)
            StopClicking();

        if (_inputRecorder.IsRecording)
            StopMacroRecording();

        if (_macroPlayer.IsPlaying)
            StopMacroPlayback();

        if (_routineRunner.IsRunning)
            StopRoutine();
    }

    // -------------------------------------------------------------------------
    // Start / Stop logic
    // -------------------------------------------------------------------------

    private void StartClicking()
    {
        if (_phase != Phase.Idle) return;

        _clickCount          = 0;

        int delaySeconds = (int)_startDelayNumeric.Value;
        if (delaySeconds > 0)
        {
            _phase             = Phase.Countdown;
            RefreshToggle();
            _countdownEndTicks = Environment.TickCount64 + delaySeconds * 1000L;
            _statusTimer.Start();
            UpdateStatus();
        }
        else
        {
            BeginRunning();
        }
    }

    private void BeginRunning()
    {
        _phase         = Phase.Running;
        RefreshToggle();
        _runStartTicks = Environment.TickCount64;

        if (NativeMethods.GetCursorPos(out var pt))
            _lastTrackedMousePoint = new Point(pt.x, pt.y);

        if (_holdCheckBox.Checked)
        {
            _releaseHeld = PressAndHold();
        }
        else
        {
            _highResTimer.Start(OnHighResTick, GetNextInterval);
        }

        _statusTimer.Start();
        UpdateStatus();
    }

    private void StopClicking(bool finished = false, string? reason = null)
    {
        if (_phase == Phase.Idle) return;

        _highResTimer.Stop();
        _statusTimer.Stop();
        _releaseHeld?.Invoke();
        _releaseHeld = null;

        bool hadRun = _phase == Phase.Running;
        _phase               = Phase.Idle;
        RefreshToggle();

        string summary = hadRun && _clickCount > 0 ? $" · {_clickCount} clicks" : string.Empty;
        if (reason is not null)
        {
            _statusLabel.SetStatus(StatusKind.Paused, $"Paused ({reason}){summary}");
        }
        else
        {
            _statusLabel.SetStatus(finished ? StatusKind.Success : StatusKind.Idle, (finished ? "Finished" : "Stopped") + summary);
        }
    }

    private void UpdateStatus()
    {
        switch (_phase)
        {
            case Phase.Countdown:
                long remainingMs = _countdownEndTicks - Environment.TickCount64;
                _statusLabel.SetStatus(StatusKind.Waiting, $"Starting in {Math.Max(1, (remainingMs + 999) / 1000)} s…");
                break;
            case Phase.Running:
                _statusLabel.SetStatus(StatusKind.Running, _releaseHeld is not null
                    ? "Holding"
                    : $"Running · {_clickCount} clicks");
                break;
        }
    }

    private void OnStatusTick(object? sender, EventArgs e)
    {
        if (_inputRecorder.IsRecording)
        {
            long ms = _inputRecorder.CurrentDurationMs;
            int count = _inputRecorder.CurrentActionCount;
            _statusLabel.SetStatus(StatusKind.Recording, $"Recording · {count} actions ({ms / 1000.0:F1} s)");
            _macroInfoLabel.Text = $"{count} actions recorded ({ms / 1000.0:F1} s)";
            return;
        }

        if (_phase == Phase.Countdown)
        {
            if (Environment.TickCount64 >= _countdownEndTicks) BeginRunning();
            else UpdateStatus();
            return;
        }

        if (_phase != Phase.Running) return;

        // Safety check: pause on mouse move
        if (_pauseOnMoveCheck.Checked && NativeMethods.GetCursorPos(out var currentPt))
        {
            int dx = Math.Abs(currentPt.x - _lastTrackedMousePoint.X);
            int dy = Math.Abs(currentPt.y - _lastTrackedMousePoint.Y);
            if (dx > 15 || dy > 15)
            {
                StopClicking(finished: false, reason: "mouse moved");
                return;
            }
        }

        // Duration limit check
        if (_limitCheckBox.Checked && _limitUnitCombo.SelectedItem?.ToString() == "seconds"
            && Environment.TickCount64 - _runStartTicks >= (long)_limitNumeric.Value * 1000)
        {
            StopClicking(finished: true);
            return;
        }

        UpdateStatus();
    }

    // -------------------------------------------------------------------------
    // Execution (called from high-res timer thread)
    // -------------------------------------------------------------------------

    private void OnHighResTick()
    {
        ExecuteSingleAction();

        _clickCount++;

        if (NativeMethods.GetCursorPos(out var pt))
            _lastTrackedMousePoint = new Point(pt.x, pt.y);

        if (_limitCheckBox.Checked && _limitUnitCombo.SelectedItem?.ToString() == "clicks"
            && _clickCount >= (int)_limitNumeric.Value)
        {
            BeginInvoke(new Action(() => StopClicking(finished: true)));
        }
    }

    private void ExecuteSingleAction()
    {
        if (_mouseRadio.Checked)
        {
            string button     = _mouseButtonCombo.SelectedItem?.ToString() ?? "Left";
            string clickType  = _mouseClickTypeCombo.SelectedItem?.ToString() ?? "Single";
            string locMode    = _locationFixedRadio.Checked ? "Fixed" : "Cursor";
            int fixedX        = (int)_fixedXNumeric.Value;
            int fixedY        = (int)_fixedYNumeric.Value;
            bool jitter       = _jitterCheck.Checked;
            int jitterRadius  = (int)_jitterNumeric.Value;

            InputSimulator.ClickMouse(button, clickType, locMode, fixedX, fixedY, jitter, jitterRadius);
        }
        else
        {
            string key   = _keyCombo.SelectedItem?.ToString() ?? "Space";
            bool ctrl    = _keyCtrlCheck.Checked;
            bool shift   = _keyShiftCheck.Checked;
            bool alt     = _keyAltCheck.Checked;

            InputSimulator.PressKey(key, ctrl, shift, alt);
        }
    }

    private Action PressAndHold()
    {
        if (_mouseRadio.Checked)
        {
            string button    = _mouseButtonCombo.SelectedItem?.ToString() ?? "Left";
            string locMode   = _locationFixedRadio.Checked ? "Fixed" : "Cursor";
            int fixedX       = (int)_fixedXNumeric.Value;
            int fixedY       = (int)_fixedYNumeric.Value;
            bool jitter      = _jitterCheck.Checked;
            int jitterRadius = (int)_jitterNumeric.Value;

            return InputSimulator.HoldMouse(button, locMode, fixedX, fixedY, jitter, jitterRadius);
        }
        else
        {
            string key = _keyCombo.SelectedItem?.ToString() ?? "Space";
            bool ctrl  = _keyCtrlCheck.Checked;
            bool shift = _keyShiftCheck.Checked;
            bool alt   = _keyAltCheck.Checked;

            return InputSimulator.HoldKey(key, ctrl, shift, alt);
        }
    }

    private int GetNextInterval()
    {
        if (!_randomIntervalCheckBox.Checked)
            return (int)_intervalNumeric.Value;

        int minimum = (int)_minimumIntervalNumeric.Value;
        int maximum = (int)_maximumIntervalNumeric.Value;
        return Random.Shared.Next(minimum, maximum + 1);
    }

    // -------------------------------------------------------------------------
    // Macro Recording & Playback (TinyTask style)
    // -------------------------------------------------------------------------

    private void ToggleMacroRecording()
    {
        if (_inputRecorder.IsRecording)
        {
            StopMacroRecording();
        }
        else
        {
            StartMacroRecording();
        }
    }

    private void StartMacroRecording()
    {
        if (_inputRecorder.IsRecording) return;
        if (_phase != Phase.Idle) StopClicking();
        if (_macroPlayer.IsPlaying) StopMacroPlayback();

        var excluded = new List<Keys>();
        if (KeyRegistry.HotkeyKeys.TryGetValue(ToggleKey, out var key)) excluded.Add(key);

        bool recMouseMove = _macroMouseMoveCheck?.Checked ?? true;
        _inputRecorder.Start(recMouseMove, excluded);

        UpdateMacroButtonLabels();

        _statusLabel.SetStatus(StatusKind.Recording, "Recording macro…");

        _statusTimer.Start();

        if (WindowState == FormWindowState.Minimized || !Visible)
        {
            _trayIcon.ShowBalloonTip(1000, "Reflex", $"Recording started. Press {ToggleKey} to stop.", ToolTipIcon.Info);
        }
    }

    private void StopMacroRecording()
    {
        if (!_inputRecorder.IsRecording) return;

        _currentMacro = _inputRecorder.Stop();
        _statusTimer.Stop();

        UpdateMacroButtonLabels();

        UpdateMacroInfo();

        _statusLabel.SetStatus(StatusKind.Success, $"Recorded {_currentMacro.Actions.Count} actions ({_currentMacro.TotalDurationMs / 1000.0:F1} s)");

        if (WindowState == FormWindowState.Minimized || !Visible)
        {
            _trayIcon.ShowBalloonTip(1000, "Reflex", $"Recording finished: {_currentMacro.Actions.Count} actions.", ToolTipIcon.Info);
        }
    }

    private void StartMacroPlayback()
    {
        if (_macroPlayer.IsPlaying) return;
        if (_currentMacro == null || _currentMacro.Actions.Count == 0)
        {
            MessageBox.Show("No macro recorded yet. Click Record or open a macro file first.", "Macro Playback", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_phase != Phase.Idle) StopClicking();
        if (_inputRecorder.IsRecording) StopMacroRecording();

        double speed = ParseSpeedMultiplier(_macroSpeedCombo?.SelectedItem?.ToString());
        int repeat   = ParseRepeatCount(_macroRepeatCombo?.SelectedItem?.ToString());
        bool pauseOnMove = _macroPauseOnMoveCheck?.Checked ?? true;

        _macroRecButton.Enabled = false;

        _statusLabel.SetStatus(StatusKind.Running, "Playing macro…");

        if (WindowState == FormWindowState.Minimized || !Visible)
        {
            _trayIcon.ShowBalloonTip(1000, "Reflex", $"Playback started. Press {ToggleKey} to stop.", ToolTipIcon.Info);
        }

        _macroPlayer.Play(_currentMacro, speed, repeat, pauseOnMove);
        RefreshToggle();
    }

    private void StopMacroPlayback(string? reason = null)
    {
        if (!_macroPlayer.IsPlaying) return;
        _macroPlayer.Stop(reason);
    }

    private void OnMacroActionRecorded(int count, long durationMs)
    {
        // Continuous updates handled in OnStatusTick
    }

    private void OnMacroPlaybackProgress(int current, int total, int loop)
    {
        if (IsDisposed || Disposing) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (!_macroPlayer.IsPlaying) return;
                _statusLabel.SetStatus(StatusKind.Running, $"Playing · Loop {loop} ({current}/{total})");
            }));
        }
        catch
        {
            // Form may be closing
        }
    }

    private void OnMacroPlaybackFinished(bool completed, string? reason)
    {
        if (IsDisposed || Disposing) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                UpdateMacroButtonLabels();
                _macroRecButton.Enabled = true;

                if (reason == "mouse moved")
                {
                    _statusLabel.SetStatus(StatusKind.Paused, "Playback paused (mouse moved)");
                }
                else if (completed)
                {
                    _statusLabel.SetStatus(StatusKind.Success, "Playback finished");
                }
                else
                {
                    _statusLabel.SetStatus(StatusKind.Idle, "Playback stopped");
                }
            }));
        }
        catch
        {
            // Form may be closing
        }
    }

    private void ClearMacro()
    {
        if (_macroPlayer.IsPlaying) StopMacroPlayback();
        if (_inputRecorder.IsRecording) StopMacroRecording();
        _currentMacro = new MacroSequence();
        _lastLoadedMacroPath = null;
        _macroFileLabel.Text = "No file loaded";
        UpdateMacroInfo();
        _statusLabel.SetStatus(StatusKind.Idle, "Macro cleared");
    }

    private void LoadMacroFromFile()
    {
        using var ofd = new OpenFileDialog
        {
            Filter = "Macro Files (*.macro.json;*.json)|*.macro.json;*.json|All Files (*.*)|*.*",
            Title  = "Open Recorded Macro"
        };
        if (ofd.ShowDialog(this) == DialogResult.OK)
        {
            try
            {
                string json = File.ReadAllText(ofd.FileName);
                var macro = JsonSerializer.Deserialize<MacroSequence>(json);
                if (macro != null && macro.Actions.Count > 0)
                {
                    _currentMacro = macro;
                    _lastLoadedMacroPath = ofd.FileName;
                    _macroFileLabel.Text = Path.GetFileName(ofd.FileName);
                    UpdateMacroInfo();
                    _statusLabel.SetStatus(StatusKind.Success, $"Loaded {_currentMacro.Actions.Count} actions ({_currentMacro.TotalDurationMs / 1000.0:F1} s)");
                }
                else
                {
                    MessageBox.Show("The selected file contains no actions.", "Open Macro", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not load macro: {ex.Message}", "Load Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void SaveMacroToFile()
    {
        if (_currentMacro.Actions.Count == 0)
        {
            MessageBox.Show("No actions recorded to save.", "Save Macro", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var sfd = new SaveFileDialog
        {
            Filter = "Macro Files (*.macro.json)|*.macro.json|JSON Files (*.json)|*.json",
            Title  = "Save Recorded Macro",
            FileName = $"{_currentMacro.Name.Replace(" ", "_").Replace(":", "-")}.macro.json"
        };
        if (sfd.ShowDialog(this) == DialogResult.OK)
        {
            try
            {
                string json = JsonSerializer.Serialize(_currentMacro, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(sfd.FileName, json);
                _lastLoadedMacroPath = sfd.FileName;
                _macroFileLabel.Text = Path.GetFileName(sfd.FileName);
                _statusLabel.SetStatus(StatusKind.Success, "Macro saved");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not save macro: {ex.Message}", "Save Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void UpdateMacroButtonLabels()
    {
        RefreshToggle();
        Theme.SetButtonActiveState(_macroRecButton, _inputRecorder.IsRecording, Theme.Danger,
            "Stop recording", "Record macro", idleOutline: false);
    }

    private void UpdateMacroInfo()
    {
        if (_currentMacro == null || _currentMacro.Actions.Count == 0)
        {
            _macroInfoLabel.Text      = "No macro recorded yet";
            _macroInfoLabel.ForeColor = Theme.TextMuted;
            _macroSaveButton.Enabled  = false;
            _macroClearButton.Enabled = false;
        }
        else
        {
            _macroInfoLabel.Text      = _currentMacro.Summary.Replace(" · ", Environment.NewLine);
            _macroInfoLabel.ForeColor = Theme.TextPrimary;
            _macroSaveButton.Enabled  = true;
            _macroClearButton.Enabled = true;
            UpdateMacroButtonLabels();
        }
    }

    private static double ParseSpeedMultiplier(string? speed) => speed switch
    {
        "0.5x" => 0.5,
        "1.0x" => 1.0,
        "2.0x" => 2.0,
        "5.0x" => 5.0,
        "10.0x" => 10.0,
        "Max"  => 50.0,
        _      => 1.0
    };

    private static int ParseRepeatCount(string? repeat) => repeat switch
    {
        "1x"         => 1,
        "2x"         => 2,
        "3x"         => 3,
        "5x"         => 5,
        "10x"        => 10,
        "Continuous" => 0,
        _            => 1
    };
}
