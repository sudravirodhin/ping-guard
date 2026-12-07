using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PingGuard
{
    public sealed class TrayApp : ApplicationContext
    {
        private readonly PingEngine _engine;
        private readonly string _exePath;
        private readonly NotifyIcon _notifyIcon;
        private readonly Control _uiMarshaler;

        private readonly Icon _watchingIcon;
        private readonly Icon _updateIcon;
        private readonly Icon _promptIcon;
        private readonly Icon _pausedIcon;

        private ToolStripMenuItem _ackItem;
        private ToolStripMenuItem _focusChromeItem;
        private ToolStripMenuItem _cancelSnoozeItem;
        private ToolStripMenuItem _pauseItem;
        private ToolStripMenuItem _muteSoundItem;
        private ToolStripMenuItem _autoStartItem;
        private Font _boldMenuFont;

        private PopupForm _popupForm;
        private SettingsForm _settingsForm;

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        public TrayApp(PingEngine engine, string exePath, bool openSettingsOnStart)
        {
            _engine = engine;
            _exePath = exePath;

            _uiMarshaler = new Control();
            _uiMarshaler.CreateControl();

            _watchingIcon = BuildTrayIcon(Color.FromArgb(56, 189, 248), false); // Sky blue
            _updateIcon = BuildTrayIcon(Color.FromArgb(245, 158, 11), true);    // Amber + dot
            _promptIcon = BuildTrayIcon(Color.FromArgb(239, 68, 68), true);     // Coral red + dot
            _pausedIcon = BuildTrayIcon(Color.FromArgb(148, 163, 184), false);  // Slate gray

            _popupForm = new PopupForm(_engine);

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Visible = true;
            _notifyIcon.ContextMenuStrip = BuildContextMenu();
            _notifyIcon.MouseClick += OnNotifyIconMouseClick;
            _notifyIcon.DoubleClick += OnNotifyIconDoubleClick;

            _engine.AlertsChanged += delegate { InvokeOnUi(RefreshVisualsAndExistingPopup); };
            _engine.PopupRequested += delegate { InvokeOnUi(ShowPopupIfEnabled); };
            _engine.StateChanged += delegate { InvokeOnUi(RefreshTrayVisuals); };

            RefreshTrayVisuals();

            if (openSettingsOnStart)
            {
                ShowSettings();
            }
        }

        private ContextMenuStrip BuildContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();

            _ackItem = new ToolStripMenuItem("Acknowledge Pending (0)");
            _ackItem.Click += delegate { _engine.AcknowledgeAll("Tray menu"); };

            ToolStripMenuItem clearTrayItem = new ToolStripMenuItem("Clear Chrome Notification Tray");
            clearTrayItem.Click += delegate { _engine.ClearWindowsChromeNotifications(); };

            _focusChromeItem = new ToolStripMenuItem("Focus Chrome");
            _focusChromeItem.Click += delegate { _engine.ActivateAlertAndAcknowledge(null); };

            ToolStripMenuItem snoozeRoot = new ToolStripMenuItem("Snooze");
            ToolStripMenuItem snooze5 = new ToolStripMenuItem("5 minutes");
            snooze5.Click += delegate { _engine.Snooze(5); };
            ToolStripMenuItem snooze15 = new ToolStripMenuItem("15 minutes");
            snooze15.Click += delegate { _engine.Snooze(15); };
            ToolStripMenuItem snooze30 = new ToolStripMenuItem("30 minutes");
            snooze30.Click += delegate { _engine.Snooze(30); };
            _cancelSnoozeItem = new ToolStripMenuItem("Cancel Snooze");
            _cancelSnoozeItem.Click += delegate { _engine.CancelSnooze(); };

            snoozeRoot.DropDownItems.Add(snooze5);
            snoozeRoot.DropDownItems.Add(snooze15);
            snoozeRoot.DropDownItems.Add(snooze30);
            snoozeRoot.DropDownItems.Add(new ToolStripSeparator());
            snoozeRoot.DropDownItems.Add(_cancelSnoozeItem);

            ToolStripMenuItem testPromptItem = new ToolStripMenuItem("Test Prompt Ping");
            testPromptItem.Click += delegate
            {
                _engine.SimulateAlert("example.com", "Assistant - Input needed", "Waiting for your approval on command.", true);
            };

            ToolStripMenuItem testUpdateItem = new ToolStripMenuItem("Test Update Ping");
            testUpdateItem.Click += delegate
            {
                _engine.SimulateAlert("example.com", "Assistant - Turn complete", "Task finished and summary is ready.", false);
            };

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("Settings...");
            _boldMenuFont = new Font(settingsItem.Font, FontStyle.Bold);
            settingsItem.Font = _boldMenuFont;
            settingsItem.Click += delegate { ShowSettings(); };

            _pauseItem = new ToolStripMenuItem("Pause Watching");
            _pauseItem.Click += delegate
            {
                AppConfig cfg = _engine.Config;
                cfg.Enabled = !cfg.Enabled;
                _engine.UpdateConfig(cfg, true);
            };

            _muteSoundItem = new ToolStripMenuItem("Mute Sounds");
            _muteSoundItem.Click += delegate
            {
                AppConfig cfg = _engine.Config;
                cfg.SoundEnabled = !cfg.SoundEnabled;
                _engine.UpdateConfig(cfg, true);
            };

            _autoStartItem = new ToolStripMenuItem("Start with Windows");
            _autoStartItem.Checked = ConfigStore.IsAutoStartEnabled();
            _autoStartItem.Click += delegate
            {
                bool next = !ConfigStore.IsAutoStartEnabled();
                try
                {
                    ConfigStore.SetAutoStartEnabled(next, _exePath);
                }
                catch
                {
                }
                _autoStartItem.Checked = ConfigStore.IsAutoStartEnabled();
            };

            ToolStripMenuItem openFolderItem = new ToolStripMenuItem("Open Config && Log Folder");
            openFolderItem.Click += delegate
            {
                try
                {
                    System.Diagnostics.Process.Start("explorer.exe", ConfigStore.GetConfigDir());
                }
                catch
                {
                }
            };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate { ExitThread(); };

            menu.Opening += delegate
            {
                _autoStartItem.Checked = ConfigStore.IsAutoStartEnabled();
                RefreshTrayVisuals();
            };

            menu.Items.Add(_ackItem);
            menu.Items.Add(clearTrayItem);
            menu.Items.Add(_focusChromeItem);
            menu.Items.Add(snoozeRoot);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(testPromptItem);
            menu.Items.Add(testUpdateItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(settingsItem);
            menu.Items.Add(_pauseItem);
            menu.Items.Add(_muteSoundItem);
            menu.Items.Add(_autoStartItem);
            menu.Items.Add(openFolderItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            return menu;
        }

        private void OnNotifyIconMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            EngineSnapshot snap = _engine.GetSnapshot();
            if (snap.PendingCount > 0)
            {
                _popupForm.ShowOrUpdate(snap, _engine.Config, true);
            }
            else
            {
                ShowSettings();
            }
        }

        private void OnNotifyIconDoubleClick(object sender, EventArgs e)
        {
            EngineSnapshot snap = _engine.GetSnapshot();
            if (snap.PendingCount > 0)
            {
                _engine.ActivateAlertAndAcknowledge(null);
                if (_engine.GetSnapshot().PendingCount == 0)
                {
                    _popupForm.HideCard();
                }
            }
            else
            {
                ShowSettings();
            }
        }

        private void ShowPopupIfEnabled()
        {
            AppConfig cfg = _engine.Config;
            if (!cfg.ShowPopupCard)
            {
                return;
            }
            _popupForm.ShowOrUpdate(_engine.GetSnapshot(), cfg, true);
        }

        private void RefreshVisualsAndExistingPopup()
        {
            RefreshTrayVisuals();
            _popupForm.ShowOrUpdate(_engine.GetSnapshot(), _engine.Config, false);
        }

        internal void ShowSettings()
        {
            if (_settingsForm == null || _settingsForm.IsDisposed)
            {
                _settingsForm = new SettingsForm(_engine, _exePath);
            }
            else
            {
                _settingsForm.LoadCurrentState();
            }

            if (!_settingsForm.Visible)
            {
                _settingsForm.Show();
            }
            if (_settingsForm.WindowState == FormWindowState.Minimized)
            {
                _settingsForm.WindowState = FormWindowState.Normal;
            }
            _settingsForm.Activate();
        }

        private void RefreshTrayVisuals()
        {
            EngineSnapshot snap = _engine.GetSnapshot();

            Icon chosenIcon;
            if (!snap.Enabled || snap.IsSnoozed)
            {
                chosenIcon = _pausedIcon;
            }
            else if (snap.PendingCount > 0)
            {
                chosenIcon = snap.HighestCategory == AlertCategory.Prompt ? _promptIcon : _updateIcon;
            }
            else
            {
                chosenIcon = _watchingIcon;
            }
            _notifyIcon.Icon = chosenIcon;

            _ackItem.Text = string.Format("Acknowledge Pending ({0})", snap.PendingCount);
            _ackItem.Enabled = snap.PendingCount > 0;
            _cancelSnoozeItem.Enabled = snap.IsSnoozed;
            _pauseItem.Checked = !snap.Enabled;
            _muteSoundItem.Checked = !snap.SoundEnabled;

            string tip;
            if (!snap.Enabled)
            {
                tip = "PingGuard: Paused";
            }
            else if (snap.IsSnoozed)
            {
                tip = string.Format("PingGuard: Snoozed until {0:HH:mm} ({1} pending)",
                    snap.SnoozeUntilLocal, snap.PendingCount);
            }
            else if (snap.PendingCount > 0)
            {
                string kind = snap.HighestCategory == AlertCategory.Prompt ? "PROMPT" : "update";
                tip = string.Format("PingGuard: {0} pending ({1})", snap.PendingCount, kind);
            }
            else
            {
                tip = snap.SoundEnabled
                    ? "PingGuard: Watching Chrome alerts"
                    : "PingGuard: Watching (sound muted)";
            }

            if (tip.Length > 63)
            {
                tip = tip.Substring(0, 63);
            }
            _notifyIcon.Text = tip;

            if (_settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible)
            {
                _settingsForm.RefreshStatusOnly(snap);
            }
        }

        private void InvokeOnUi(Action action)
        {
            if (_uiMarshaler.IsDisposed || !_uiMarshaler.IsHandleCreated)
            {
                return;
            }
            if (_uiMarshaler.InvokeRequired)
            {
                try
                {
                    _uiMarshaler.BeginInvoke(action);
                }
                catch
                {
                }
            }
            else
            {
                action();
            }
        }

        internal static Icon BuildTrayIcon(Color accentColor, bool showBadgeDot)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);

                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(24, 24, 27)))
                    using (Pen border = new Pen(accentColor, 2.2f))
                    {
                        g.FillEllipse(bg, 2, 2, 28, 28);
                        g.DrawEllipse(border, 2, 2, 28, 28);
                    }

                    // Bell silhouette
                    using (SolidBrush bellBrush = new SolidBrush(Color.White))
                    using (Pen bellPen = new Pen(Color.White, 1.8f))
                    using (SolidBrush clapperBrush = new SolidBrush(accentColor))
                    {
                        GraphicsPath path = new GraphicsPath();
                        path.AddArc(10, 7, 12, 11, 180, 180);
                        path.AddLine(22, 13, 24, 21);
                        path.AddLine(24, 21, 8, 21);
                        path.AddLine(8, 21, 10, 13);
                        path.CloseFigure();

                        g.FillPath(bellBrush, path);
                        g.DrawLine(bellPen, 16, 5, 16, 7);
                        g.FillEllipse(clapperBrush, 13.5f, 21.5f, 5f, 4f);
                        path.Dispose();
                    }

                    if (showBadgeDot)
                    {
                        using (SolidBrush dotBrush = new SolidBrush(accentColor))
                        using (Pen dotBorder = new Pen(Color.FromArgb(24, 24, 27), 1.5f))
                        {
                            g.FillEllipse(dotBrush, 20, 2, 10, 10);
                            g.DrawEllipse(dotBorder, 20, 2, 10, 10);
                        }
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        protected override void ExitThreadCore()
        {
            _notifyIcon.Visible = false;
            if (_notifyIcon.ContextMenuStrip != null)
            {
                _notifyIcon.ContextMenuStrip.Dispose();
            }
            _notifyIcon.Dispose();
            if (_boldMenuFont != null)
            {
                _boldMenuFont.Dispose();
                _boldMenuFont = null;
            }
            _watchingIcon.Dispose();
            _updateIcon.Dispose();
            _promptIcon.Dispose();
            _pausedIcon.Dispose();

            if (_popupForm != null && !_popupForm.IsDisposed)
            {
                _popupForm.Close();
                _popupForm.Dispose();
            }
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Close();
                _settingsForm.Dispose();
            }
            _uiMarshaler.Dispose();
            base.ExitThreadCore();
        }
    }
}
