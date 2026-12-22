using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AutoClicker;

public partial class MainForm
{
    private const int WindowWidth = 356;
    private const int PageHeight = 424;
    private const int PageTop = 56;
    private Panel _settingsPanel = null!;
    private RadioButton _settingsTab = null!;
    private readonly ToolTip _settingsTip = new();

    private void BuildUI()
    {
        const int pad = 14;
        const int innerPad = 12;
        const int cardWidth = WindowWidth - 2 * pad;

        BackColor = Theme.BgBase;
        ForeColor = Theme.TextPrimary;
        Font      = Theme.BodyFont;

        DoubleBuffered = true;
        var navigation = Theme.CreateCard(pad, 8, cardWidth, 40);
        Controls.Add(navigation);
        RadioButton Mode(string title, int left, AppMode mode)
        {
            var tab = Theme.CreateSegment(title, left, 4, mode == AppMode.Settings ? 38 : 90, mode == AppMode.AutoClicker);
            tab.FillWhenIdle = false;
            tab.Font = Theme.HeadingFont;
            tab.CheckedChanged += (_, _) => { if (tab.Checked) SwitchTab(mode); };
            navigation.Controls.Add(tab);
            return tab;
        }

        _tabClickerRadio = Mode("Clicker", 4, AppMode.AutoClicker);
        _tabMacroRadio = Mode("Macro", 98, AppMode.Macro);
        _tabRoutineRadio = Mode("Routine", 192, AppMode.Routine);

        _settingsTab = Mode("\uE713", 286, AppMode.Settings);
        _settingsTab.Font = new Font("Segoe MDL2 Assets", 13f);
        _settingsTab.AccessibleName = "Settings";
        _settingsTip.SetToolTip(_settingsTab, "Settings");
        Disposed += (_, _) => _settingsTip.Dispose();

        _toggleButton = Theme.CreateButton("Start clicker", pad, 0, cardWidth, Theme.AccentGreen, 38);
        _toggleButton.Click += (_, _) => ToggleSelected();
        Controls.Add(_toggleButton);

        // =====================================================================
        // Container 1: Auto Clicker View
        // =====================================================================
        int cy = 0;
        _clickerContainerPanel = CreatePage();

        // --- 1. Input Card ---
        var inputCard = Theme.CreateCard(pad, cy, cardWidth, 92);

        _mouseRadio    = Theme.CreateSegment("Mouse",    innerPad,           10, 148, true,  Theme.AccentBlue);
        _keyboardRadio = Theme.CreateSegment("Keyboard", innerPad + 148 + 8, 10, 148, false, Theme.AccentBlue);
        inputCard.Controls.Add(_mouseRadio);
        inputCard.Controls.Add(_keyboardRadio);

        // Mouse options sub-panel
        _mouseOptionsPanel = new Panel
        {
            Location  = new Point(innerPad, 50),
            Size      = new Size(304, 34),
            BackColor = Theme.BgPanel,
        };
        var btnLabel = new Label { Text = "Button", Location = new Point(0, 6), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _mouseButtonCombo = Theme.CreateCombo(58, 2, 100);
        _mouseButtonCombo.Items.AddRange(new object[] { "Left", "Right", "Middle" });
        _mouseButtonCombo.SelectedIndex = 0;

        var typeLabel = new Label { Text = "Type", Location = new Point(164, 6), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _mouseClickTypeCombo = Theme.CreateCombo(208, 2, 96);
        _mouseClickTypeCombo.Items.AddRange(new object[] { "Single", "Double" });
        _mouseClickTypeCombo.SelectedIndex = 0;

        _mouseOptionsPanel.Controls.Add(btnLabel);
        _mouseOptionsPanel.Controls.Add(_mouseButtonCombo);
        _mouseOptionsPanel.Controls.Add(typeLabel);
        _mouseOptionsPanel.Controls.Add(_mouseClickTypeCombo);
        inputCard.Controls.Add(_mouseOptionsPanel);

        // Keyboard options sub-panel
        _keyboardOptionsPanel = new Panel
        {
            Location  = new Point(innerPad, 50),
            Size      = new Size(304, 34),
            BackColor = Theme.BgPanel,
            Visible   = false,
        };
        var keyLabel = new Label { Text = "Key", Location = new Point(0, 6), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _keyCombo = Theme.CreateCombo(32, 2, 104);
        foreach (var k in KeyRegistry.SimulationKeys.Keys) _keyCombo.Items.Add(k);
        _keyCombo.SelectedIndex = 0;

        _keyCtrlCheck  = Theme.CreateCheckBox("Ctrl",  144, 6);
        _keyShiftCheck = Theme.CreateCheckBox("Shift", 195, 6);
        _keyAltCheck   = Theme.CreateCheckBox("Alt",   255, 6);

        _keyboardOptionsPanel.Controls.Add(keyLabel);
        _keyboardOptionsPanel.Controls.Add(_keyCombo);
        _keyboardOptionsPanel.Controls.Add(_keyCtrlCheck);
        _keyboardOptionsPanel.Controls.Add(_keyShiftCheck);
        _keyboardOptionsPanel.Controls.Add(_keyAltCheck);
        inputCard.Controls.Add(_keyboardOptionsPanel);

        _mouseRadio.CheckedChanged += (_, _) =>
        {
            _mouseOptionsPanel.Visible    = _mouseRadio.Checked;
            _keyboardOptionsPanel.Visible = !_mouseRadio.Checked;
        };
        _clickerContainerPanel.Controls.Add(inputCard);
        cy += inputCard.Height + 8;

        // --- 2. Location Card ---
        var locationCard = Theme.CreateCard(pad, cy, cardWidth, 110);
        var locHeader = Theme.CreateTagLabel("CLICK LOCATION", innerPad, 10, Theme.AccentGreen);
        locationCard.Controls.Add(locHeader);

        _locationCursorRadio = new DarkRadioButton
        {
            Text      = "Cursor",
            Location  = new Point(innerPad + 122, 9),
            AutoSize  = true,
            Checked   = true,
            ForeColor = Theme.TextPrimary,
            Cursor    = Cursors.Hand,
            FlatStyle = FlatStyle.Flat,
            Font      = Theme.BodyFont,
        };
        _locationFixedRadio = new DarkRadioButton
        {
            Text      = "Fixed (X, Y)",
            Location  = new Point(innerPad + 204, 9),
            AutoSize  = true,
            ForeColor = Theme.TextPrimary,
            Cursor    = Cursors.Hand,
            FlatStyle = FlatStyle.Flat,
            Font      = Theme.BodyFont,
        };
        locationCard.Controls.Add(_locationCursorRadio);
        locationCard.Controls.Add(_locationFixedRadio);

        _fixedLocationPanel = new Panel
        {
            Location  = new Point(innerPad, 33),
            Size      = new Size(304, 32),
            BackColor = Theme.BgPanel,
            Visible   = false,
        };
        var xLabel = new Label { Text = "X", Location = new Point(0, 5), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _fixedXNumeric = Theme.CreateNumeric(18, 2, 80, 0, min: 0, max: 10000, increment: 10);
        var yLabel = new Label { Text = "Y", Location = new Point(104, 6), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _fixedYNumeric = Theme.CreateNumeric(122, 2, 80, 0, min: 0, max: 10000, increment: 10);
        _pickCoordsButton = Theme.CreateButton("Pick point", 210, 2, 94, Theme.BgCard, height: 28, isOutline: true);
        _pickCoordsButton.Click += (_, _) => PickFixedCoordinates();

        _fixedLocationPanel.Controls.Add(xLabel);
        _fixedLocationPanel.Controls.Add(_fixedXNumeric);
        _fixedLocationPanel.Controls.Add(yLabel);
        _fixedLocationPanel.Controls.Add(_fixedYNumeric);
        _fixedLocationPanel.Controls.Add(_pickCoordsButton);
        locationCard.Controls.Add(_fixedLocationPanel);

        var cursorHint = new Label
        {
            Text = "Clicks follow your cursor as it moves.",
            Bounds = _fixedLocationPanel.Bounds,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.TextMuted,
            Font = Theme.BodyFont,
        };
        locationCard.Controls.Add(cursorHint);

        // Jitter row
        _jitterCheck = Theme.CreateCheckBox("Position jitter (± px)", innerPad, 74);
        _jitterNumeric = Theme.CreateNumeric(224, 70, 92, 5, min: 1, max: 100, increment: 1);
        _jitterNumeric.Enabled = false;
        _jitterCheck.CheckedChanged += (_, _) => _jitterNumeric.Enabled = _jitterCheck.Checked;

        locationCard.Controls.Add(_jitterCheck);
        locationCard.Controls.Add(_jitterNumeric);

        _locationFixedRadio.CheckedChanged += (_, _) =>
        {
            _fixedLocationPanel.Visible = _locationFixedRadio.Checked;
            cursorHint.Visible = !_locationFixedRadio.Checked;
        };
        _clickerContainerPanel.Controls.Add(locationCard);
        cy = locationCard.Bottom + 8;

        // --- 3. Interval Card ---
        _intervalCard = Theme.CreateCard(pad, cy, cardWidth, 86);
        var intervalLabel = Theme.CreateTagLabel("Interval (ms)", innerPad, 14, Theme.TextPrimary);
        _intervalNumeric = Theme.CreateNumeric(108, 10, 92, 100, min: 1, max: 3_600_000, increment: 10);
        _randomIntervalCheckBox = Theme.CreateCheckBox("Random", 216, 14);

        _intervalRangePanel = new Panel
        {
            Location  = new Point(innerPad, 44),
            Size      = new Size(304, 34),
            BackColor = Theme.BgPanel,
            Visible   = false,
        };
        var minLabel = new Label { Text = "Min", Location = new Point(0, 5), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _minimumIntervalNumeric = Theme.CreateNumeric(38, 2, 102, 100, min: 1, max: 3_600_000, increment: 10);
        var maxLabel = new Label { Text = "Max", Location = new Point(158, 5), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _maximumIntervalNumeric = Theme.CreateNumeric(202, 2, 102, 300, min: 1, max: 3_600_000, increment: 10);

        _minimumIntervalNumeric.ValueChanged += (_, _) =>
        {
            if (_minimumIntervalNumeric.Value > _maximumIntervalNumeric.Value)
                _maximumIntervalNumeric.Value = _minimumIntervalNumeric.Value;
        };
        _maximumIntervalNumeric.ValueChanged += (_, _) =>
        {
            if (_maximumIntervalNumeric.Value < _minimumIntervalNumeric.Value)
                _minimumIntervalNumeric.Value = _maximumIntervalNumeric.Value;
        };

        _intervalRangePanel.Controls.Add(minLabel);
        _intervalRangePanel.Controls.Add(_minimumIntervalNumeric);
        _intervalRangePanel.Controls.Add(maxLabel);
        _intervalRangePanel.Controls.Add(_maximumIntervalNumeric);

        var randomHint = new Label
        {
            Text        = "Select Random to vary the delay.",
            Location    = new Point(innerPad, 51),
            AutoSize    = true,
            ForeColor   = Theme.TextMuted,
            Font        = Theme.BodyFont,
            UseMnemonic = false,
        };

        _randomIntervalCheckBox.CheckedChanged += (_, _) =>
        {
            bool random = _randomIntervalCheckBox.Checked;
            _intervalNumeric.Enabled     = !random;
            _intervalRangePanel.Visible  = random;
            randomHint.Visible           = !random;
        };

        _intervalCard.Controls.Add(intervalLabel);
        _intervalCard.Controls.Add(_intervalNumeric);
        _intervalCard.Controls.Add(_randomIntervalCheckBox);
        _intervalCard.Controls.Add(_intervalRangePanel);
        _intervalCard.Controls.Add(randomHint);
        _clickerContainerPanel.Controls.Add(_intervalCard);
        cy += _intervalCard.Height + 8;

        // --- 4. Limits & Timing Card ---
        var optionsCard = Theme.CreateCard(pad, cy, cardWidth, 112);
        var limitsHeader = Theme.CreateTagLabel("LIMITS & TIMING", innerPad, 10, Theme.AccentOrange);
        optionsCard.Controls.Add(limitsHeader);

        var delayLabel = new Label
        {
            Text      = "Start delay (s)",
            Location  = new Point(innerPad, 41),
            AutoSize  = true,
            ForeColor = Theme.TextMuted,
            Font      = Theme.BodyFont,
        };
        _startDelayNumeric = Theme.CreateNumeric(108, 36, 92, 0, min: 0, max: 60, increment: 1);
        _holdCheckBox      = Theme.CreateCheckBox("Hold", 216, 40);

        _limitCheckBox  = Theme.CreateCheckBox("Stop after", innerPad, 76);
        _limitNumeric   = Theme.CreateNumeric(108, 72, 92, 100, min: 1, max: 1_000_000, increment: 1);
        _limitUnitCombo = Theme.CreateCombo(210, 72, 106);
        _limitUnitCombo.Items.AddRange(new object[] { "clicks", "seconds" });
        _limitUnitCombo.SelectedIndex = 0;

        _holdCheckBox.CheckedChanged += (_, _) =>
        {
            bool hold = _holdCheckBox.Checked;
            _intervalCard.Enabled   = !hold;
            if (hold) _limitUnitCombo.SelectedIndex = 1; // seconds
            _limitUnitCombo.Enabled = !hold;
        };

        optionsCard.Controls.Add(delayLabel);
        optionsCard.Controls.Add(_startDelayNumeric);
        optionsCard.Controls.Add(_holdCheckBox);
        optionsCard.Controls.Add(_limitCheckBox);
        optionsCard.Controls.Add(_limitNumeric);
        optionsCard.Controls.Add(_limitUnitCombo);
        _clickerContainerPanel.Controls.Add(optionsCard);
        Controls.Add(_clickerContainerPanel);

        // =====================================================================
        // Container 2: TinyTask Macro View
        // =====================================================================
        int my = 0;
        _macroContainerPanel = CreatePage();

        // --- Card 1: Record & Playback ---
        var macroActionCard = Theme.CreateCard(pad, my, cardWidth, 146);
        var recPlayHeader = Theme.CreateTagLabel("RECORDING", innerPad, 10, Color.FromArgb(248, 113, 113));
        macroActionCard.Controls.Add(recPlayHeader);

        _macroRecButton  = Theme.CreateButton("Record macro", innerPad, 42, 304, Theme.Danger, height: 42, isOutline: true);

        _macroRecButton.Click  += (_, _) => ToggleMacroRecording();

        macroActionCard.Controls.Add(_macroRecButton);

        _macroInfoLabel = new Label
        {
            AutoEllipsis = true,
            Text        = "No macro recorded yet",
            Location    = new Point(innerPad, 92),
            Size        = new Size(220, 44),
            ForeColor   = Theme.TextTertiary,
            TextAlign   = ContentAlignment.MiddleLeft,
            Font        = Theme.BodyFont,
            UseMnemonic = false,
        };
        _macroClearButton = Theme.CreateButton("Clear", cardWidth - innerPad - 68, 99, 68, Theme.BgCard, height: 30, isOutline: true);
        _macroClearButton.Enabled = false;
        _macroClearButton.Click += (_, _) => ClearMacro();

        macroActionCard.Controls.Add(_macroInfoLabel);
        macroActionCard.Controls.Add(_macroClearButton);
        _macroContainerPanel.Controls.Add(macroActionCard);
        my += macroActionCard.Height + 8;

        // --- Card 2: Playback Settings ---
        var macroSettingsCard = Theme.CreateCard(pad, my, cardWidth, 138);
        var playSettingsHeader = Theme.CreateTagLabel("PLAYBACK SETTINGS", innerPad, 10, Theme.AccentOrange);
        macroSettingsCard.Controls.Add(playSettingsHeader);

        var speedLabel = new Label { Text = "Speed", Location = new Point(innerPad, 48), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _macroSpeedCombo = Theme.CreateCombo(114, 42, 202);
        _macroSpeedCombo.Items.AddRange(new object[] { "0.5x", "1.0x", "2.0x", "5.0x", "10.0x", "Max" });
        _macroSpeedCombo.SelectedIndex = 1;

        var repeatLabel = new Label { Text = "Repeat", Location = new Point(innerPad, 92), AutoSize = true, ForeColor = Theme.TextMuted, Font = Theme.BodyFont };
        _macroRepeatCombo = Theme.CreateCombo(114, 86, 202);
        _macroRepeatCombo.Items.AddRange(new object[] { "1x", "2x", "3x", "5x", "10x", "Continuous" });
        _macroRepeatCombo.SelectedIndex = 0;

        macroSettingsCard.Controls.Add(speedLabel);
        macroSettingsCard.Controls.Add(_macroSpeedCombo);
        macroSettingsCard.Controls.Add(repeatLabel);
        macroSettingsCard.Controls.Add(_macroRepeatCombo);

        _macroContainerPanel.Controls.Add(macroSettingsCard);

        my = macroSettingsCard.Bottom + 8;
        // --- Card 3: Macro File (Save / Load) ---
        var macroFileCard = Theme.CreateCard(pad, my, cardWidth, 124);
        var fileHeader = Theme.CreateTagLabel("MACRO FILE", innerPad, 10, Theme.AccentBlue);
        macroFileCard.Controls.Add(fileHeader);

        _macroLoadButton = Theme.CreateButton("Open macro…", innerPad, 40, 148, Theme.BgCard, height: 32, isOutline: true);
        _macroLoadButton.Click += (_, _) => LoadMacroFromFile();

        _macroSaveButton = Theme.CreateButton("Save macro…", innerPad + 148 + 8, 40, 148, Theme.BgCard, height: 32, isOutline: true);
        _macroSaveButton.Enabled = false;
        _macroSaveButton.Click += (_, _) => SaveMacroToFile();

        _macroFileLabel = new Label
        {
            Text        = "No file loaded",
            Location    = new Point(innerPad, 78),
            Size        = new Size(cardWidth - innerPad * 2, 38),
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor   = Theme.TextMuted,
            Font        = Theme.BodyFont,
            UseMnemonic = false,
        };

        macroFileCard.Controls.Add(_macroLoadButton);
        macroFileCard.Controls.Add(_macroSaveButton);
        macroFileCard.Controls.Add(_macroFileLabel);
        _macroContainerPanel.Controls.Add(macroFileCard);
        Controls.Add(_macroContainerPanel);

        AddRoutinePanel(pad, innerPad, cardWidth);

        AddSettingsPanel(pad, innerPad, cardWidth);

        _statusLabel = new StatusBadgeLabel
        {
            Text      = "Ready",
            Location  = new Point(pad, 0),
            Size      = new Size(cardWidth, 44),
            ForeColor = Theme.TextMuted,
        };
        Controls.Add(_statusLabel);
        _statusLabel.TextChanged += (_, _) => _settingsTip.SetToolTip(_statusLabel, _statusLabel.Text);

        LayoutPages(Screen.FromControl(this).WorkingArea);
        SwitchTab(AppMode.AutoClicker);
    }

    private void AddSettingsPanel(int pad, int inset, int width)
    {
        _settingsPanel = CreatePage();
        Controls.Add(_settingsPanel);

        var shortcut = Theme.CreateCard(pad, 0, width, 112);
        _keyLabel = Theme.CreateTagLabel("Global toggle", inset, 20, Theme.TextPrimary);
        _hotkeyStartCombo = Theme.CreateCombo(width - inset - 112, 16, 112);
        _hotkeyStartCombo.AccessibleName = "Global toggle key";
        _hotkeyStartCombo.Items.AddRange(KeyRegistry.HotkeyChoices);
        _hotkeyStartCombo.SelectedItem = "F6";
        _hotkeyStartCombo.SelectedIndexChanged += (_, _) => { if (IsHandleCreated) RegisterConfiguredHotkeys(); };
        shortcut.Controls.Add(_keyLabel);
        shortcut.Controls.Add(_hotkeyStartCombo);
        shortcut.Controls.Add(new Label
        {
            Text = "Press once to start the selected mode and again to stop it, even in another app.",
            Location = new Point(inset, 56), Size = new Size(width - inset * 2, 48), ForeColor = Theme.TextMuted,
            Font = Theme.BodyFont,
        });
        _settingsPanel.Controls.Add(shortcut);

        var window = Theme.CreateCard(pad, shortcut.Bottom + 8, width, 130);
        window.Controls.Add(Theme.CreateTagLabel("Window", inset, 14, Theme.TextPrimary));
        _alwaysOnTopCheck = Theme.CreateCheckBox("Always on top", inset, 48);
        _alwaysOnTopCheck.CheckedChanged += (_, _) => TopMost = _alwaysOnTopCheck.Checked;
        _closeToTrayCheck = Theme.CreateCheckBox("Close or minimize to tray", inset, 86, isChecked: true);
        window.Controls.Add(_alwaysOnTopCheck);
        window.Controls.Add(_closeToTrayCheck);
        _settingsPanel.Controls.Add(window);

        var mouse = Theme.CreateCard(pad, window.Bottom + 8, width, 166);
        mouse.Controls.Add(Theme.CreateTagLabel("Mouse movement", inset, 14, Theme.TextPrimary));
        _pauseOnMoveCheck = Theme.CreateCheckBox("Pause clicker when the mouse moves", inset, 48);
        _macroPauseOnMoveCheck = Theme.CreateCheckBox("Pause playback when the mouse moves", inset, 86, true);
        _macroMouseMoveCheck = Theme.CreateCheckBox("Record mouse movement in macros", inset, 124, true);
        mouse.Controls.Add(_pauseOnMoveCheck);
        mouse.Controls.Add(_macroPauseOnMoveCheck);
        mouse.Controls.Add(_macroMouseMoveCheck);
        _settingsPanel.Controls.Add(mouse);
    }

    private static Panel CreatePage() => new()
    {
        Bounds = new Rectangle(0, PageTop, WindowWidth, PageHeight),
        BackColor = Theme.BgBase,
        Visible = false,
    };

    // All tabs share one viewport. Keep the status and toggle fixed even on short screens.
    private void LayoutPages(Rectangle workingArea)
    {
        int footerHeight = _statusLabel.Height + _toggleButton.Height + 26;
        int available = workingArea.Height - (Height - ClientSize.Height) - 12;
        int height = Math.Clamp(available - PageTop - footerHeight, 100, PageHeight);
        int width = WindowWidth + (height < PageHeight ? SystemInformation.VerticalScrollBarWidth : 0);
        foreach (var page in new[] { _clickerContainerPanel, _macroContainerPanel, _routineContainerPanel, _settingsPanel })
        {
            page.Size = new Size(width, height);
            page.AutoScrollMinSize = new Size(0, PageHeight);
        }
        _statusLabel.Top = PageTop + height + 8;
        _toggleButton.Top = _statusLabel.Bottom + 6;
        ClientSize = new Size(width, PageTop + height + footerHeight);
    }

    private bool _isSwitchingTab;

    private void SwitchTab(AppMode mode)
    {
        if (_isSwitchingTab) return;
        _isSwitchingTab = true;
        try
        {
            // Settings edits the current mode without becoming a runnable action.
            bool settings = mode == AppMode.Settings;
            if (!settings) _currentMode = mode;
            _settingsTab.Checked = settings;
            _settingsPanel.Visible = settings;
            RefreshToggle();
            bool isClicker = mode == AppMode.AutoClicker;

            _tabClickerRadio.Checked = isClicker;
            _tabMacroRadio.Checked   = mode == AppMode.Macro;
            _tabRoutineRadio.Checked = mode == AppMode.Routine;

            _clickerContainerPanel.Visible = isClicker;
            _macroContainerPanel.Visible   = mode == AppMode.Macro;
            _routineContainerPanel.Visible = mode == AppMode.Routine;
        }
        finally
        {
            _isSwitchingTab = false;
        }
    }

    private void PickFixedCoordinates()
    {
        using var picker = new CoordinatePickerForm();
        if (picker.ShowDialog(this) == DialogResult.OK && picker.SelectedPoint.HasValue)
        {
            var pt = picker.SelectedPoint.Value;
            SetClamped(_fixedXNumeric, pt.X);
            SetClamped(_fixedYNumeric, pt.Y);
            _locationFixedRadio.Checked = true;
        }
    }
}

