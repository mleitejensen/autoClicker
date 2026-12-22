using System;
using System.Drawing;
using System.Windows.Forms;

namespace AutoClicker;

public partial class MainForm
{
    private void BuildTrayIcon(Icon? appIcon)
    {
        var contextMenu = new ContextMenuStrip
        {
            Renderer        = new DarkMenuRenderer(),
            BackColor       = Theme.BgPanel,
            ShowImageMargin = false,
        };
        var itemShow       = new ToolStripMenuItem("Open Reflex", null, (_, _) => RestoreFromTray());
        var toggle = new ToolStripMenuItem("", null, (_, _) => ToggleSelected());
        contextMenu.Opening += (_, _) => toggle.Text = _toggleButton.Text;
        var itemStopAll    = new ToolStripMenuItem("Stop All", null, (_, _) => StopAll());
        var itemExit       = new ToolStripMenuItem("Exit", null, (_, _) => ForceExit());

        contextMenu.Items.Add(itemShow);
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add(toggle);
        contextMenu.Items.Add(itemStopAll);
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add(itemExit);

        _trayIcon = new NotifyIcon
        {
            Icon             = appIcon ?? SystemIcons.Application,
            Text             = "Reflex",
            Visible          = true,
            ContextMenuStrip = contextMenu,
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        RestoreWindowLocation(Location);
        BringToFront();
        Activate();
    }

    private bool _exitRequested;

    private void ForceExit()
    {
        _exitRequested = true;
        Close();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        SaveSettings();
        if (!_exitRequested && e.CloseReason == CloseReason.UserClosing && _closeToTrayCheck.Checked)
        {
            e.Cancel = true;
            Hide();
            _trayIcon.ShowBalloonTip(1200, "Reflex", "Minimized to system tray. Double-click to restore, or use the global toggle.", ToolTipIcon.Info);
            return;
        }

        StopAll();
        UnregisterHotkeys();
        _highResTimer.Dispose();
        _inputRecorder.Dispose();
        _macroPlayer.Dispose();
        _routineRunner.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
    }
}
