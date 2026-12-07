using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PingGuard
{
    public sealed class SettingsForm : Form
    {
        private readonly PingEngine _engine;
        private readonly string _exePath;
        private float _dpiScale = 1.0f;

        private Icon _windowIcon;
        private Font _baseFont;
        private Font _boldFont;
        private Font _smallFont;
        private readonly SoundEngine _previewSound = new SoundEngine();

        private TabControl _tabs;
        private Label _statusFooterLabel;
        private Button _btnOk;
        private Button _btnApply;
        private Button _btnCancel;

        // Tab 1: Filters & Sources
        private CheckBox _chkEnabled;
        private CheckBox _chkAllowAll;
        private CheckBox _chkWatchPwas;
        private TextBox _txtAllowedOrigins;
        private TextBox _txtMutedOrigins;
        private TextBox _txtPromptKeywords;

        // Tab 2: Pings & Behavior
        private CheckBox _chkSoundEnabled;
        private TrackBar _trkVolume;
        private Label _lblVolumeVal;
        private ComboBox _cmbPromptPreset;
        private TextBox _txtPromptWav;
        private ComboBox _cmbUpdatePreset;
        private TextBox _txtUpdateWav;
        private ComboBox _cmbRepeatPreset;
        private NumericUpDown _numPromptRepeatSec;
        private NumericUpDown _numPromptMaxRepeats;
        private NumericUpDown _numUpdateRepeatSec;
        private NumericUpDown _numUpdateMaxRepeats;
        private NumericUpDown _numCoalesceSec;
        private CheckBox _chkSuppressFocused;
        private NumericUpDown _numIdleSec;
        private CheckBox _chkAutoAckFocus;
        private CheckBox _chkShowPopup;
        private ComboBox _cmbPopupCorner;
        private NumericUpDown _numPopupMaxItems;
        private CheckBox _chkFlashTaskbar;
        private CheckBox _chkAutoClearWindows;
        private NumericUpDown _numDefaultSnoozeMin;
        private CheckBox _chkAutoStart;

        // Tab 3: Recent Activity
        private ListView _recentList;
        private Button _btnAllowSelected;
        private Button _btnRefreshRecent;

        public SettingsForm(PingEngine engine, string exePath)
        {
            _engine = engine;
            _exePath = exePath;

            using (Graphics g = CreateGraphics())
            {
                _dpiScale = Math.Max(1.0f, g.DpiX / 96.0f);
            }

            _windowIcon = TrayApp.BuildTrayIcon(Color.FromArgb(56, 189, 248), false);
            Icon = _windowIcon;

            InitializeComponents();
            LoadCurrentState();
        }

        private int S(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private void InitializeComponents()
        {
            SuspendLayout();

            Text = "PingGuard - Chrome Notification & Alert Settings";
            AutoScaleMode = AutoScaleMode.None;
            _baseFont = new Font("Segoe UI", 9f);
            _boldFont = new Font("Segoe UI", 9f, FontStyle.Bold);
            _smallFont = new Font("Segoe UI", 8.25f);
            Font = _baseFont;

            ClientSize = new Size(S(820), S(620));
            MinimumSize = new Size(S(740), S(560));
            StartPosition = FormStartPosition.CenterScreen;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(S(12));
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            _tabs = new TabControl();
            _tabs.Dock = DockStyle.Fill;
            _tabs.TabPages.Add(BuildFiltersTab());
            _tabs.TabPages.Add(BuildBehaviorTab());
            _tabs.TabPages.Add(BuildRecentTab());
            root.Controls.Add(_tabs, 0, 0);

            Panel bottomBar = new Panel();
            bottomBar.Dock = DockStyle.Fill;
            bottomBar.Height = S(40);
            bottomBar.Margin = new Padding(0, S(8), 0, 0);

            _statusFooterLabel = new Label();
            _statusFooterLabel.AutoSize = false;
            _statusFooterLabel.Location = new Point(0, S(8));
            _statusFooterLabel.Size = new Size(S(480), S(24));
            _statusFooterLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusFooterLabel.ForeColor = Color.FromArgb(71, 85, 105);
            _statusFooterLabel.AutoEllipsis = true;
            _statusFooterLabel.UseMnemonic = false;
            _statusFooterLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;

            _btnOk = new Button();
            _btnOk.Text = "OK";
            _btnOk.Size = new Size(S(88), S(28));
            _btnOk.Location = new Point(S(512), S(6));
            _btnOk.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            _btnOk.Click += delegate
            {
                if (ApplySettings())
                {
                    Hide();
                }
            };

            _btnApply = new Button();
            _btnApply.Text = "Apply";
            _btnApply.Size = new Size(S(88), S(28));
            _btnApply.Location = new Point(S(606), S(6));
            _btnApply.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            _btnApply.Click += delegate { ApplySettings(); };

            _btnCancel = new Button();
            _btnCancel.Text = "Close";
            _btnCancel.Size = new Size(S(88), S(28));
            _btnCancel.Location = new Point(S(700), S(6));
            _btnCancel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            _btnCancel.Click += delegate { Hide(); };

            bottomBar.Controls.Add(_statusFooterLabel);
            bottomBar.Controls.Add(_btnOk);
            bottomBar.Controls.Add(_btnApply);
            bottomBar.Controls.Add(_btnCancel);
            root.Controls.Add(bottomBar, 0, 1);

            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                }
            };

            ResumeLayout(false);
        }

        private TabPage BuildFiltersTab()
        {
            TabPage page = new TabPage("Filters & Sources");
            page.Padding = new Padding(S(12));

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 2;
            layout.RowCount = 5;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 48f));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 52f));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(layout);

            FlowLayoutPanel topChecks = new FlowLayoutPanel();
            topChecks.Dock = DockStyle.Fill;
            topChecks.AutoSize = true;
            topChecks.WrapContents = true;
            topChecks.Margin = new Padding(0, 0, 0, S(8));

            _chkEnabled = new CheckBox();
            _chkEnabled.Text = "Enable PingGuard watcher";
            _chkEnabled.AutoSize = true;
            _chkEnabled.Font = _boldFont;
            _chkEnabled.Margin = new Padding(0, 0, S(18), S(4));

            _chkAllowAll = new CheckBox();
            _chkAllowAll.Text = "Watch ALL Chrome sites (ignore allowlist)";
            _chkAllowAll.AutoSize = true;
            _chkAllowAll.Margin = new Padding(0, 0, S(18), S(4));
            _chkAllowAll.CheckedChanged += delegate
            {
                _txtAllowedOrigins.Enabled = !_chkAllowAll.Checked;
            };

            _chkWatchPwas = new CheckBox();
            _chkWatchPwas.Text = "Include Chrome PWAs (Chrome._crx_*)";
            _chkWatchPwas.AutoSize = true;
            _chkWatchPwas.Margin = new Padding(0, 0, 0, S(4));

            topChecks.Controls.Add(_chkEnabled);
            topChecks.Controls.Add(_chkAllowAll);
            topChecks.Controls.Add(_chkWatchPwas);
            layout.Controls.Add(topChecks, 0, 0);
            layout.SetColumnSpan(topChecks, 2);

            GroupBox grpAllowed = new GroupBox();
            grpAllowed.Text = "Allowed Origins (one domain per line, supports *.domain)";
            grpAllowed.Dock = DockStyle.Fill;
            grpAllowed.Padding = new Padding(S(8));
            _txtAllowedOrigins = CreateMultilineBox();
            grpAllowed.Controls.Add(_txtAllowedOrigins);
            layout.Controls.Add(grpAllowed, 0, 1);

            GroupBox grpMuted = new GroupBox();
            grpMuted.Text = "Muted Origins (always ignored, one per line)";
            grpMuted.Dock = DockStyle.Fill;
            grpMuted.Padding = new Padding(S(8));
            _txtMutedOrigins = CreateMultilineBox();
            grpMuted.Controls.Add(_txtMutedOrigins);
            layout.Controls.Add(grpMuted, 1, 1);

            GroupBox grpKeywords = new GroupBox();
            grpKeywords.Text = "Prompt / Needs-Input Keywords (escalates Update -> Prompt, one per line)";
            grpKeywords.Dock = DockStyle.Fill;
            grpKeywords.Padding = new Padding(S(8));
            _txtPromptKeywords = CreateMultilineBox();
            grpKeywords.Controls.Add(_txtPromptKeywords);
            layout.Controls.Add(grpKeywords, 0, 3);
            layout.SetColumnSpan(grpKeywords, 2);

            Panel tipBox = new Panel();
            tipBox.Dock = DockStyle.Fill;
            tipBox.AutoSize = true;
            tipBox.BackColor = Color.FromArgb(241, 245, 249);
            tipBox.BorderStyle = BorderStyle.FixedSingle;
            tipBox.Padding = new Padding(S(10));
            tipBox.Margin = new Padding(0, S(8), 0, 0);

            Label lblTip = new Label();
            lblTip.Dock = DockStyle.Fill;
            lblTip.AutoSize = true;
            lblTip.MaximumSize = new Size(S(740), 0);
            lblTip.Font = _smallFont;
            lblTip.ForeColor = Color.FromArgb(30, 41, 59);
            lblTip.UseMnemonic = false;
            lblTip.Text =
                "Windows Handoff Tip: Run 'PingGuard.exe --silence-chrome' (or open Windows Settings -> System -> Notifications -> Google Chrome, " +
                "turn OFF 'Show notification banners' and 'Play a sound', and keep 'Show notifications in notification center' ON). " +
                "Windows still logs every Chrome toast silently so PingGuard handles chimes, coalescing, and non-focus-stealing popups without duplicate banners. " +
                "Use '--restore-chrome' to revert.";
            tipBox.Controls.Add(lblTip);
            layout.Controls.Add(tipBox, 0, 4);
            layout.SetColumnSpan(tipBox, 2);

            return page;
        }

        private TabPage BuildBehaviorTab()
        {
            TabPage page = new TabPage("Pings & Behavior");
            page.Padding = new Padding(S(10));
            page.AutoScroll = true;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Top;
            root.AutoSize = true;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            page.Controls.Add(root);

            // 1. Sounds Group
            GroupBox grpSound = new GroupBox();
            grpSound.Text = "Sound & Chimes";
            grpSound.Dock = DockStyle.Fill;
            grpSound.AutoSize = true;
            grpSound.Padding = new Padding(S(10));
            root.Controls.Add(grpSound, 0, 0);

            TableLayoutPanel sg = new TableLayoutPanel();
            sg.Dock = DockStyle.Fill;
            sg.AutoSize = true;
            sg.ColumnCount = 5;
            sg.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(120)));
            sg.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(135)));
            sg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            sg.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(78)));
            sg.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(82)));
            grpSound.Controls.Add(sg);

            Panel volRow = new Panel();
            volRow.Dock = DockStyle.Fill;
            volRow.Height = S(32);

            _chkSoundEnabled = new CheckBox();
            _chkSoundEnabled.Text = "Enable alert sounds";
            _chkSoundEnabled.AutoSize = true;
            _chkSoundEnabled.Font = _boldFont;
            _chkSoundEnabled.Location = new Point(0, S(6));

            Label lblVol = new Label();
            lblVol.Text = "Volume:";
            lblVol.AutoSize = true;
            lblVol.Location = new Point(S(210), S(7));

            _trkVolume = new TrackBar();
            _trkVolume.Minimum = 0;
            _trkVolume.Maximum = 100;
            _trkVolume.TickFrequency = 10;
            _trkVolume.AutoSize = false;
            _trkVolume.Size = new Size(S(210), S(28));
            _trkVolume.Location = new Point(S(268), S(2));

            _lblVolumeVal = new Label();
            _lblVolumeVal.Text = "55%";
            _lblVolumeVal.AutoSize = true;
            _lblVolumeVal.Location = new Point(S(486), S(7));
            _trkVolume.ValueChanged += delegate
            {
                _lblVolumeVal.Text = string.Format("{0}%", _trkVolume.Value);
            };

            volRow.Controls.Add(_chkSoundEnabled);
            volRow.Controls.Add(lblVol);
            volRow.Controls.Add(_trkVolume);
            volRow.Controls.Add(_lblVolumeVal);
            sg.Controls.Add(volRow, 0, 0);
            sg.SetColumnSpan(volRow, 5);

            // Row 1: Prompt sound
            string[] mainPresets = new string[] { "Rise", "SoftChime", "DoublePing", "GentleTap", "Custom", "None" };
            string[] repeatPresets = new string[] { "GentleTap", "SoftChime", "DoublePing", "Rise", "None" };

            sg.Controls.Add(MakeLabel("Prompt Sound:"), 0, 1);
            _cmbPromptPreset = MakeCombo(mainPresets);
            sg.Controls.Add(_cmbPromptPreset, 1, 1);
            _txtPromptWav = MakePathBox();
            sg.Controls.Add(_txtPromptWav, 2, 1);
            Button btnBrowsePrompt = MakeButton("Browse...", delegate { BrowseWav(_txtPromptWav, _cmbPromptPreset); });
            sg.Controls.Add(btnBrowsePrompt, 3, 1);
            Button btnTestPrompt = MakeButton("Test", delegate
            {
                string preset = _cmbPromptPreset.SelectedItem != null ? _cmbPromptPreset.SelectedItem.ToString() : "Rise";
                _previewSound.PlayPresetOrCustom(preset, _txtPromptWav.Text.Trim(), _trkVolume.Value, false);
            });
            sg.Controls.Add(btnTestPrompt, 4, 1);

            // Row 2: Update sound
            sg.Controls.Add(MakeLabel("Update Sound:"), 0, 2);
            _cmbUpdatePreset = MakeCombo(mainPresets);
            sg.Controls.Add(_cmbUpdatePreset, 1, 2);
            _txtUpdateWav = MakePathBox();
            sg.Controls.Add(_txtUpdateWav, 2, 2);
            Button btnBrowseUpdate = MakeButton("Browse...", delegate { BrowseWav(_txtUpdateWav, _cmbUpdatePreset); });
            sg.Controls.Add(btnBrowseUpdate, 3, 2);
            Button btnTestUpdate = MakeButton("Test", delegate
            {
                string preset = _cmbUpdatePreset.SelectedItem != null ? _cmbUpdatePreset.SelectedItem.ToString() : "SoftChime";
                _previewSound.PlayPresetOrCustom(preset, _txtUpdateWav.Text.Trim(), _trkVolume.Value, false);
            });
            sg.Controls.Add(btnTestUpdate, 4, 2);

            // Row 3: Repeat nag sound
            sg.Controls.Add(MakeLabel("Repeat Chime:"), 0, 3);
            _cmbRepeatPreset = MakeCombo(repeatPresets);
            sg.Controls.Add(_cmbRepeatPreset, 1, 3);
            Label lblRepeatHint = MakeLabel("(gentle reminder sound when unacknowledged)");
            lblRepeatHint.ForeColor = Color.FromArgb(100, 116, 139);
            sg.Controls.Add(lblRepeatHint, 2, 3);
            sg.SetColumnSpan(lblRepeatHint, 2);
            Button btnTestRepeat = MakeButton("Test", delegate
            {
                string preset = _cmbRepeatPreset.SelectedItem != null ? _cmbRepeatPreset.SelectedItem.ToString() : "GentleTap";
                _previewSound.PlayPresetOrCustom(preset, string.Empty, _trkVolume.Value, true);
            });
            sg.Controls.Add(btnTestRepeat, 4, 3);

            // 2. Timing & Focus Group
            GroupBox grpTiming = new GroupBox();
            grpTiming.Text = "Repeat Cadence, Coalescing & Focus Rules";
            grpTiming.Dock = DockStyle.Fill;
            grpTiming.AutoSize = true;
            grpTiming.Padding = new Padding(S(10));
            grpTiming.Margin = new Padding(0, S(10), 0, 0);
            root.Controls.Add(grpTiming, 0, 1);

            TableLayoutPanel tg = new TableLayoutPanel();
            tg.Dock = DockStyle.Fill;
            tg.AutoSize = true;
            tg.ColumnCount = 4;
            tg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
            tg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18f));
            tg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
            tg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18f));
            grpTiming.Controls.Add(tg);

            _numPromptRepeatSec = MakeNumeric(0, 3600);
            _numPromptMaxRepeats = MakeNumeric(0, 100);
            _numUpdateRepeatSec = MakeNumeric(0, 3600);
            _numUpdateMaxRepeats = MakeNumeric(0, 100);
            _numCoalesceSec = MakeNumeric(0, 300);
            _numIdleSec = MakeNumeric(5, 600);

            tg.Controls.Add(MakeLabel("Prompt repeat interval (sec, 0=off):"), 0, 0);
            tg.Controls.Add(_numPromptRepeatSec, 1, 0);
            tg.Controls.Add(MakeLabel("Prompt max repeats:"), 2, 0);
            tg.Controls.Add(_numPromptMaxRepeats, 3, 0);

            tg.Controls.Add(MakeLabel("Update repeat interval (sec, 0=off):"), 0, 1);
            tg.Controls.Add(_numUpdateRepeatSec, 1, 1);
            tg.Controls.Add(MakeLabel("Update max repeats:"), 2, 1);
            tg.Controls.Add(_numUpdateMaxRepeats, 3, 1);

            tg.Controls.Add(MakeLabel("Burst coalesce window (sec):"), 0, 2);
            tg.Controls.Add(_numCoalesceSec, 1, 2);
            tg.Controls.Add(MakeLabel("Chrome active idle threshold (sec):"), 2, 2);
            tg.Controls.Add(_numIdleSec, 3, 2);

            _chkSuppressFocused = new CheckBox();
            _chkSuppressFocused.Text = "Suppress pings when Chrome is already focused & active";
            _chkSuppressFocused.AutoSize = true;
            _chkSuppressFocused.Margin = new Padding(0, S(4), 0, S(2));
            tg.Controls.Add(_chkSuppressFocused, 0, 3);
            tg.SetColumnSpan(_chkSuppressFocused, 4);

            _chkAutoAckFocus = new CheckBox();
            _chkAutoAckFocus.Text = "Auto-dismiss pending alerts when you switch back to Chrome";
            _chkAutoAckFocus.AutoSize = true;
            _chkAutoAckFocus.Margin = new Padding(0, S(2), 0, 0);
            tg.Controls.Add(_chkAutoAckFocus, 0, 4);
            tg.SetColumnSpan(_chkAutoAckFocus, 4);

            // 3. Popup & Windows Group
            GroupBox grpPopup = new GroupBox();
            grpPopup.Text = "Mini Popup Card, Taskbar & Startup";
            grpPopup.Dock = DockStyle.Fill;
            grpPopup.AutoSize = true;
            grpPopup.Padding = new Padding(S(10));
            grpPopup.Margin = new Padding(0, S(10), 0, 0);
            root.Controls.Add(grpPopup, 0, 2);

            TableLayoutPanel pg = new TableLayoutPanel();
            pg.Dock = DockStyle.Fill;
            pg.AutoSize = true;
            pg.ColumnCount = 4;
            pg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
            pg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18f));
            pg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
            pg.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18f));
            grpPopup.Controls.Add(pg);

            _chkShowPopup = new CheckBox();
            _chkShowPopup.Text = "Show persistent non-focus-stealing mini popup card";
            _chkShowPopup.AutoSize = true;
            _chkShowPopup.Margin = new Padding(0, S(2), 0, S(2));
            pg.Controls.Add(_chkShowPopup, 0, 0);
            pg.SetColumnSpan(_chkShowPopup, 4);

            _chkFlashTaskbar = new CheckBox();
            _chkFlashTaskbar.Text = "Flash Chrome taskbar icon on pending alert";
            _chkFlashTaskbar.AutoSize = true;
            _chkFlashTaskbar.Margin = new Padding(0, S(2), 0, S(2));
            pg.Controls.Add(_chkFlashTaskbar, 0, 1);
            pg.SetColumnSpan(_chkFlashTaskbar, 4);

            _chkAutoClearWindows = new CheckBox();
            _chkAutoClearWindows.Text = "Auto-clear handled Chrome notifications from Windows Notification Center";
            _chkAutoClearWindows.AutoSize = true;
            _chkAutoClearWindows.Margin = new Padding(0, S(2), 0, S(6));
            pg.Controls.Add(_chkAutoClearWindows, 0, 2);
            pg.SetColumnSpan(_chkAutoClearWindows, 4);

            _cmbPopupCorner = MakeCombo(new string[] { "BottomRight", "TopRight", "BottomLeft", "TopLeft" });
            _numPopupMaxItems = MakeNumeric(1, 8);
            _numDefaultSnoozeMin = MakeNumeric(1, 120);

            pg.Controls.Add(MakeLabel("Popup corner:"), 0, 3);
            pg.Controls.Add(_cmbPopupCorner, 1, 3);
            pg.Controls.Add(MakeLabel("Max popup items:"), 2, 3);
            pg.Controls.Add(_numPopupMaxItems, 3, 3);

            pg.Controls.Add(MakeLabel("Default snooze (minutes):"), 0, 4);
            pg.Controls.Add(_numDefaultSnoozeMin, 1, 4);

            _chkAutoStart = new CheckBox();
            _chkAutoStart.Text = "Start PingGuard automatically with Windows";
            _chkAutoStart.AutoSize = true;
            _chkAutoStart.Margin = new Padding(0, S(4), 0, 0);
            pg.Controls.Add(_chkAutoStart, 0, 5);
            pg.SetColumnSpan(_chkAutoStart, 4);

            return page;
        }

        private TabPage BuildRecentTab()
        {
            TabPage page = new TabPage("Recent Activity");
            page.Padding = new Padding(S(10));

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 2;
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(layout);

            _recentList = new ListView();
            _recentList.Dock = DockStyle.Fill;
            _recentList.View = View.Details;
            _recentList.FullRowSelect = true;
            _recentList.GridLines = true;
            _recentList.MultiSelect = false;
            _recentList.Columns.Add("Time", S(85));
            _recentList.Columns.Add("Origin", S(175));
            _recentList.Columns.Add("Category", S(85));
            _recentList.Columns.Add("Action", S(95));
            _recentList.Columns.Add("Title", S(300));
            layout.Controls.Add(_recentList, 0, 0);

            FlowLayoutPanel btns = new FlowLayoutPanel();
            btns.Dock = DockStyle.Fill;
            btns.AutoSize = true;
            btns.Margin = new Padding(0, S(8), 0, 0);

            _btnAllowSelected = new Button();
            _btnAllowSelected.Text = "Allow Selected Origin";
            _btnAllowSelected.AutoSize = true;
            _btnAllowSelected.Padding = new Padding(S(8), S(4), S(8), S(4));
            _btnAllowSelected.Click += OnAllowSelectedOriginClick;

            _btnRefreshRecent = new Button();
            _btnRefreshRecent.Text = "Refresh";
            _btnRefreshRecent.AutoSize = true;
            _btnRefreshRecent.Padding = new Padding(S(8), S(4), S(8), S(4));
            _btnRefreshRecent.Click += delegate { LoadRecentActivity(); };

            btns.Controls.Add(_btnAllowSelected);
            btns.Controls.Add(_btnRefreshRecent);
            layout.Controls.Add(btns, 0, 1);

            return page;
        }

        private TextBox CreateMultilineBox()
        {
            TextBox tb = new TextBox();
            tb.Dock = DockStyle.Fill;
            tb.Multiline = true;
            tb.ScrollBars = ScrollBars.Vertical;
            tb.AcceptsReturn = true;
            return tb;
        }

        private Label MakeLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, S(5), S(6), S(5));
            l.UseMnemonic = false;
            return l;
        }

        private ComboBox MakeCombo(string[] items)
        {
            ComboBox cb = new ComboBox();
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.Width = S(124);
            cb.Items.AddRange(items);
            return cb;
        }

        private TextBox MakePathBox()
        {
            TextBox tb = new TextBox();
            tb.Dock = DockStyle.Fill;
            return tb;
        }

        private NumericUpDown MakeNumeric(int min, int max)
        {
            NumericUpDown nud = new NumericUpDown();
            nud.Minimum = min;
            nud.Maximum = max;
            nud.Width = S(90);
            return nud;
        }

        private Button MakeButton(string text, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Size = new Size(S(72), S(24));
            btn.Click += onClick;
            return btn;
        }

        private void BrowseWav(TextBox targetBox, ComboBox presetCombo)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "WAV Audio (*.wav)|*.wav|All Files (*.*)|*.*";
                ofd.Title = "Select Custom Alert WAV";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    targetBox.Text = ofd.FileName;
                    SelectComboItem(presetCombo, "Custom");
                }
            }
        }

        public void LoadCurrentState()
        {
            AppConfig cfg = _engine.Config;

            _chkEnabled.Checked = cfg.Enabled;
            _chkAllowAll.Checked = cfg.AllowAllChromeSites;
            _chkWatchPwas.Checked = cfg.WatchChromePwas;
            _txtAllowedOrigins.Text = string.Join(Environment.NewLine, cfg.AllowedOrigins.ToArray());
            _txtAllowedOrigins.Enabled = !cfg.AllowAllChromeSites;
            _txtMutedOrigins.Text = string.Join(Environment.NewLine, cfg.MutedOrigins.ToArray());
            _txtPromptKeywords.Text = string.Join(Environment.NewLine, cfg.PromptKeywords.ToArray());

            _chkSoundEnabled.Checked = cfg.SoundEnabled;
            _trkVolume.Value = Math.Max(0, Math.Min(100, cfg.SoundVolumePercent));
            _lblVolumeVal.Text = string.Format("{0}%", _trkVolume.Value);
            SelectComboItem(_cmbPromptPreset, cfg.PromptSoundPreset);
            _txtPromptWav.Text = cfg.PromptCustomWavPath;
            SelectComboItem(_cmbUpdatePreset, cfg.UpdateSoundPreset);
            _txtUpdateWav.Text = cfg.UpdateCustomWavPath;
            SelectComboItem(_cmbRepeatPreset, cfg.RepeatSoundPreset);

            _numPromptRepeatSec.Value = cfg.PromptRepeatIntervalSec;
            _numPromptMaxRepeats.Value = cfg.PromptMaxRepeats;
            _numUpdateRepeatSec.Value = cfg.UpdateRepeatIntervalSec;
            _numUpdateMaxRepeats.Value = cfg.UpdateMaxRepeats;
            _numCoalesceSec.Value = cfg.CoalesceWindowSec;
            _chkSuppressFocused.Checked = cfg.SuppressWhenChromeFocused;
            _numIdleSec.Value = cfg.ActiveIdleThresholdSec;
            _chkAutoAckFocus.Checked = cfg.AutoAcknowledgeOnChromeFocus;

            _chkShowPopup.Checked = cfg.ShowPopupCard;
            SelectComboItem(_cmbPopupCorner, cfg.PopupCorner);
            _numPopupMaxItems.Value = cfg.PopupMaxItems;
            _chkFlashTaskbar.Checked = cfg.FlashChromeTaskbar;
            _chkAutoClearWindows.Checked = cfg.AutoClearWindowsNotification;
            _numDefaultSnoozeMin.Value = cfg.DefaultSnoozeMinutes;
            _chkAutoStart.Checked = ConfigStore.IsAutoStartEnabled();

            LoadRecentActivity();
            RefreshStatusOnly(_engine.GetSnapshot());
        }

        public void RefreshStatusOnly(EngineSnapshot snap)
        {
            if (snap == null)
            {
                return;
            }
            _statusFooterLabel.Text = string.Format("Pending: {0}  |  {1}",
                snap.PendingCount, snap.LastStatusNote ?? "Watching");
        }

        private void LoadRecentActivity()
        {
            List<RecentToastEntry> entries = _engine.GetRecentHistory();
            _recentList.BeginUpdate();
            _recentList.Items.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                RecentToastEntry entry = entries[i];
                ListViewItem item = new ListViewItem(entry.TimestampLocal.ToString("HH:mm:ss"));
                item.SubItems.Add(entry.OriginHost ?? string.Empty);
                item.SubItems.Add(entry.Category.ToString());
                item.SubItems.Add(entry.Outcome ?? string.Empty);
                item.SubItems.Add(entry.Title ?? string.Empty);
                item.Tag = entry;
                _recentList.Items.Add(item);
            }
            _recentList.EndUpdate();
        }

        private void OnAllowSelectedOriginClick(object sender, EventArgs e)
        {
            if (_recentList.SelectedItems.Count == 0)
            {
                return;
            }
            RecentToastEntry entry = _recentList.SelectedItems[0].Tag as RecentToastEntry;
            if (entry == null || string.IsNullOrEmpty(entry.OriginHost))
            {
                return;
            }

            string host = AppConfig.CleanOriginEntry(entry.OriginHost);
            if (string.IsNullOrEmpty(host))
            {
                return;
            }

            AppConfig cfg = _engine.Config;
            for (int i = cfg.MutedOrigins.Count - 1; i >= 0; i--)
            {
                if (string.Equals(cfg.MutedOrigins[i], host, StringComparison.OrdinalIgnoreCase))
                {
                    cfg.MutedOrigins.RemoveAt(i);
                }
            }
            bool exists = false;
            for (int i = 0; i < cfg.AllowedOrigins.Count; i++)
            {
                if (string.Equals(cfg.AllowedOrigins[i], host, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                cfg.AllowedOrigins.Add(host);
            }

            _engine.UpdateConfig(cfg, true);
            LoadCurrentState();
            MessageBox.Show(this, string.Format("Added '{0}' to Allowed Origins.", host), "PingGuard", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private bool ApplySettings()
        {
            AppConfig updated = new AppConfig();
            updated.Enabled = _chkEnabled.Checked;
            updated.AllowAllChromeSites = _chkAllowAll.Checked;
            updated.WatchChromePwas = _chkWatchPwas.Checked;
            updated.AllowedOrigins = SplitLines(_txtAllowedOrigins.Text);
            updated.MutedOrigins = SplitLines(_txtMutedOrigins.Text);
            updated.PromptKeywords = SplitLines(_txtPromptKeywords.Text);

            updated.SoundEnabled = _chkSoundEnabled.Checked;
            updated.SoundVolumePercent = _trkVolume.Value;
            updated.PromptSoundPreset = _cmbPromptPreset.SelectedItem != null ? _cmbPromptPreset.SelectedItem.ToString() : "Rise";
            updated.PromptCustomWavPath = _txtPromptWav.Text.Trim();
            updated.UpdateSoundPreset = _cmbUpdatePreset.SelectedItem != null ? _cmbUpdatePreset.SelectedItem.ToString() : "SoftChime";
            updated.UpdateCustomWavPath = _txtUpdateWav.Text.Trim();
            updated.RepeatSoundPreset = _cmbRepeatPreset.SelectedItem != null ? _cmbRepeatPreset.SelectedItem.ToString() : "GentleTap";

            updated.PromptRepeatIntervalSec = (int)_numPromptRepeatSec.Value;
            updated.PromptMaxRepeats = (int)_numPromptMaxRepeats.Value;
            updated.UpdateRepeatIntervalSec = (int)_numUpdateRepeatSec.Value;
            updated.UpdateMaxRepeats = (int)_numUpdateMaxRepeats.Value;
            updated.CoalesceWindowSec = (int)_numCoalesceSec.Value;
            updated.SuppressWhenChromeFocused = _chkSuppressFocused.Checked;
            updated.ActiveIdleThresholdSec = (int)_numIdleSec.Value;
            updated.AutoAcknowledgeOnChromeFocus = _chkAutoAckFocus.Checked;

            updated.ShowPopupCard = _chkShowPopup.Checked;
            updated.PopupCorner = _cmbPopupCorner.SelectedItem != null ? _cmbPopupCorner.SelectedItem.ToString() : "BottomRight";
            updated.PopupMaxItems = (int)_numPopupMaxItems.Value;
            updated.FlashChromeTaskbar = _chkFlashTaskbar.Checked;
            updated.AutoClearWindowsNotification = _chkAutoClearWindows.Checked;
            updated.DefaultSnoozeMinutes = (int)_numDefaultSnoozeMin.Value;

            try
            {
                ConfigStore.SetAutoStartEnabled(_chkAutoStart.Checked, _exePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Failed to update Windows startup setting: " + ex.Message, "PingGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            _engine.UpdateConfig(updated, true);
            LoadCurrentState();
            return true;
        }

        private static List<string> SplitLines(string text)
        {
            List<string> items = new List<string>();
            if (string.IsNullOrEmpty(text))
            {
                return items;
            }
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (!string.IsNullOrEmpty(trimmed))
                {
                    items.Add(trimmed);
                }
            }
            return items;
        }

        private static void SelectComboItem(ComboBox combo, string target)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (string.Equals(combo.Items[i].ToString(), target, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            if (combo.Items.Count > 0)
            {
                combo.SelectedIndex = 0;
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _previewSound.Dispose();
                if (_windowIcon != null) { _windowIcon.Dispose(); _windowIcon = null; }
                if (_baseFont != null) { _baseFont.Dispose(); _baseFont = null; }
                if (_boldFont != null) { _boldFont.Dispose(); _boldFont = null; }
                if (_smallFont != null) { _smallFont.Dispose(); _smallFont = null; }
            }
        }
    }
}
