using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PingGuard
{
    public sealed class PopupForm : Form
    {
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;
        private const int SW_SHOWNOACTIVATE = 4;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private readonly PingEngine _engine;
        private readonly float _dpiScale = 1.0f;

        private readonly Color _bgBody = Color.FromArgb(30, 41, 59);
        private readonly Color _bgHeader = Color.FromArgb(15, 23, 42);
        private readonly Color _bgRow = Color.FromArgb(39, 52, 73);
        private readonly Color _bgRowHover = Color.FromArgb(51, 65, 85);
        private readonly Color _fgPrimary = Color.FromArgb(248, 250, 252);
        private readonly Color _fgSecondary = Color.FromArgb(203, 213, 225);
        private readonly Color _fgMuted = Color.FromArgb(148, 163, 184);
        private readonly Color _promptAccent = Color.FromArgb(239, 68, 68);
        private readonly Color _updateAccent = Color.FromArgb(245, 158, 11);

        private Font _baseFont;
        private Font _boldFont;
        private Font _smallFont;
        private Font _badgeFont;

        private Panel _stripePanel;
        private Panel _headerPanel;
        private Label _badgeLabel;
        private Label _headerSummaryLabel;
        private Label _headerAgeLabel;
        private FlowLayoutPanel _rowsPanel;
        private Label _moreLabel;
        private Panel _footerPanel;
        private Button _btnOpenChrome;
        private Button _btnSnooze;
        private Button _btnDismiss;
        private Timer _ageTimer;

        private EngineSnapshot _lastSnapshot;

        public PopupForm(PingEngine engine)
        {
            _engine = engine;
            using (Graphics g = CreateGraphics())
            {
                _dpiScale = Math.Max(1.0f, g.DpiX / 96.0f);
            }

            InitializeLayout();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        private int S(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private void InitializeLayout()
        {
            SuspendLayout();

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = _bgBody;
            ForeColor = _fgPrimary;

            _baseFont = new Font("Segoe UI", 9f);
            _boldFont = new Font("Segoe UI", 9f, FontStyle.Bold);
            _smallFont = new Font("Segoe UI", 8.2f);
            _badgeFont = new Font("Segoe UI", 7.8f, FontStyle.Bold);
            Font = _baseFont;

            Width = S(390);
            Height = S(180);

            _stripePanel = new Panel();
            _stripePanel.Dock = DockStyle.Left;
            _stripePanel.Width = S(5);
            _stripePanel.BackColor = _updateAccent;

            Panel mainWrap = new Panel();
            mainWrap.Dock = DockStyle.Fill;
            mainWrap.BackColor = _bgBody;

            _headerPanel = new Panel();
            _headerPanel.Dock = DockStyle.Top;
            _headerPanel.Height = S(34);
            _headerPanel.BackColor = _bgHeader;
            _headerPanel.Padding = new Padding(S(10), S(6), S(10), S(6));

            _badgeLabel = new Label();
            _badgeLabel.AutoSize = false;
            _badgeLabel.Size = new Size(S(64), S(20));
            _badgeLabel.Location = new Point(S(10), S(7));
            _badgeLabel.TextAlign = ContentAlignment.MiddleCenter;
            _badgeLabel.Font = _badgeFont;
            _badgeLabel.ForeColor = Color.White;
            _badgeLabel.BackColor = _updateAccent;
            _badgeLabel.Text = "UPDATE";
            _badgeLabel.UseMnemonic = false;

            _headerSummaryLabel = new Label();
            _headerSummaryLabel.AutoSize = false;
            _headerSummaryLabel.Location = new Point(S(82), S(7));
            _headerSummaryLabel.Size = new Size(S(215), S(20));
            _headerSummaryLabel.TextAlign = ContentAlignment.MiddleLeft;
            _headerSummaryLabel.Font = _boldFont;
            _headerSummaryLabel.ForeColor = _fgPrimary;
            _headerSummaryLabel.AutoEllipsis = true;
            _headerSummaryLabel.UseMnemonic = false;

            _headerAgeLabel = new Label();
            _headerAgeLabel.AutoSize = false;
            _headerAgeLabel.Location = new Point(S(300), S(7));
            _headerAgeLabel.Size = new Size(S(74), S(20));
            _headerAgeLabel.TextAlign = ContentAlignment.MiddleRight;
            _headerAgeLabel.Font = _smallFont;
            _headerAgeLabel.ForeColor = _fgMuted;
            _headerAgeLabel.UseMnemonic = false;

            _headerPanel.Controls.Add(_badgeLabel);
            _headerPanel.Controls.Add(_headerSummaryLabel);
            _headerPanel.Controls.Add(_headerAgeLabel);

            _rowsPanel = new FlowLayoutPanel();
            _rowsPanel.Dock = DockStyle.Top;
            _rowsPanel.FlowDirection = FlowDirection.TopDown;
            _rowsPanel.WrapContents = false;
            _rowsPanel.AutoSize = true;
            _rowsPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _rowsPanel.Padding = new Padding(S(8), S(8), S(8), S(4));
            _rowsPanel.BackColor = _bgBody;

            _moreLabel = new Label();
            _moreLabel.Dock = DockStyle.Top;
            _moreLabel.Height = S(20);
            _moreLabel.Padding = new Padding(S(12), 0, S(12), S(2));
            _moreLabel.Font = _smallFont;
            _moreLabel.ForeColor = _fgMuted;
            _moreLabel.Visible = false;
            _moreLabel.UseMnemonic = false;

            _footerPanel = new Panel();
            _footerPanel.Dock = DockStyle.Bottom;
            _footerPanel.Height = S(40);
            _footerPanel.BackColor = _bgHeader;
            _footerPanel.Padding = new Padding(S(10), S(6), S(10), S(6));

            _btnOpenChrome = CreateFooterButton("Open Chrome", Color.FromArgb(37, 99, 235), S(116));
            _btnOpenChrome.Location = new Point(S(10), S(7));
            _btnOpenChrome.Click += delegate
            {
                _engine.ActivateAlertAndAcknowledge(null);
                if (_engine.GetSnapshot().PendingCount == 0)
                {
                    HideCard();
                }
            };

            _btnSnooze = CreateFooterButton("Snooze 5m", Color.FromArgb(51, 65, 85), S(96));
            _btnSnooze.Location = new Point(S(134), S(7));
            _btnSnooze.Click += delegate
            {
                AppConfig cfg = _engine.Config;
                _engine.Snooze(cfg.DefaultSnoozeMinutes);
                HideCard();
            };

            _btnDismiss = CreateFooterButton("Dismiss", Color.FromArgb(51, 65, 85), S(88));
            _btnDismiss.Location = new Point(S(286), S(7));
            _btnDismiss.Click += delegate
            {
                _engine.AcknowledgeAll("Dismissed popup");
                HideCard();
            };

            _footerPanel.Controls.Add(_btnOpenChrome);
            _footerPanel.Controls.Add(_btnSnooze);
            _footerPanel.Controls.Add(_btnDismiss);

            mainWrap.Controls.Add(_rowsPanel);
            mainWrap.Controls.Add(_moreLabel);
            mainWrap.Controls.Add(_headerPanel);
            mainWrap.Controls.Add(_footerPanel);

            Controls.Add(mainWrap);
            Controls.Add(_stripePanel);

            _ageTimer = new Timer();
            _ageTimer.Interval = 15000;
            _ageTimer.Tick += delegate
            {
                if (Visible && _lastSnapshot != null)
                {
                    RenderSnapshot(_lastSnapshot, _engine.Config, false);
                }
            };

            ResumeLayout(false);
        }

        private Button CreateFooterButton(string text, Color backColor, int widthPx)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = backColor;
            btn.ForeColor = _fgPrimary;
            btn.Font = _boldFont;
            btn.Size = new Size(widthPx, S(26));
            btn.Cursor = Cursors.Hand;
            btn.TabStop = false;
            return btn;
        }

        public void ShowOrUpdate(EngineSnapshot snapshot, AppConfig cfg, bool showIfHidden)
        {
            if (snapshot == null || snapshot.PendingCount == 0 || snapshot.IsSnoozed || !snapshot.Enabled)
            {
                HideCard();
                return;
            }

            if (!showIfHidden && !Visible)
            {
                return;
            }

            _lastSnapshot = snapshot;
            RenderSnapshot(snapshot, cfg, true);

            if (!Visible && showIfHidden)
            {
                ShowNoActivate();
            }
            if (!_ageTimer.Enabled)
            {
                _ageTimer.Start();
            }
        }

        public void HideCard()
        {
            if (_ageTimer != null && _ageTimer.Enabled)
            {
                _ageTimer.Stop();
            }
            if (Visible)
            {
                Hide();
            }
        }

        private void ShowNoActivate()
        {
            if (!IsHandleCreated)
            {
                CreateHandle();
            }
            if (!Visible)
            {
                Show();
            }
            ShowWindow(Handle, SW_SHOWNOACTIVATE);
            SetWindowPos(Handle, HWND_TOPMOST, Left, Top, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOMOVE | SWP_NOSIZE);
        }

        private void RenderSnapshot(EngineSnapshot snap, AppConfig cfg, bool reposition)
        {
            bool isPrompt = snap.HighestCategory == AlertCategory.Prompt;
            Color accent = isPrompt ? _promptAccent : _updateAccent;
            _stripePanel.BackColor = accent;
            _badgeLabel.BackColor = accent;
            _badgeLabel.Text = isPrompt ? "PROMPT" : "UPDATE";

            List<PendingAlert> alerts = snap.PendingAlerts ?? new List<PendingAlert>();
            string originText = alerts.Count > 0 ? alerts[0].OriginHost : "Chrome";
            if (alerts.Count > 1)
            {
                originText = string.Format("{0} (+{1})", originText, alerts.Count - 1);
            }
            _headerSummaryLabel.Text = string.Format("{0}  ({1})", originText, snap.TotalBurstCount);

            if (alerts.Count > 0)
            {
                _headerAgeLabel.Text = FormatRelativeAge(alerts[0].LastArrivalUtc);
            }
            else
            {
                _headerAgeLabel.Text = string.Empty;
            }

            _btnSnooze.Text = string.Format("Snooze {0}m", cfg.DefaultSnoozeMinutes);

            _rowsPanel.SuspendLayout();
            ClearRowControls();

            int maxItems = Math.Max(1, Math.Min(8, cfg.PopupMaxItems));
            int renderCount = Math.Min(maxItems, alerts.Count);
            int rowWidth = Width - _stripePanel.Width - S(18);
            int totalRowsHeight = S(12);

            for (int i = 0; i < renderCount; i++)
            {
                Panel row = BuildAlertRow(alerts[i], rowWidth);
                _rowsPanel.Controls.Add(row);
                totalRowsHeight += row.Height + S(6);
            }

            _rowsPanel.ResumeLayout(true);

            int extraMoreHeight = 0;
            if (alerts.Count > renderCount)
            {
                _moreLabel.Text = string.Format("+{0} more pending notification(s)", alerts.Count - renderCount);
                _moreLabel.Visible = true;
                extraMoreHeight = _moreLabel.Height;
            }
            else
            {
                _moreLabel.Visible = false;
            }

            int desiredHeight = _headerPanel.Height + totalRowsHeight + extraMoreHeight + _footerPanel.Height + S(4);
            Height = Math.Max(S(140), Math.Min(S(520), desiredHeight));

            if (reposition)
            {
                PositionInCorner(cfg.PopupCorner);
            }
        }

        private Panel BuildAlertRow(PendingAlert alert, int rowWidth)
        {
            Panel row = new Panel();
            row.Width = rowWidth;
            row.BackColor = _bgRow;
            row.Margin = new Padding(0, 0, 0, S(6));
            row.Cursor = Cursors.Hand;

            Color dotColor = alert.Category == AlertCategory.Prompt ? _promptAccent : _updateAccent;
            Panel dot = new Panel();
            dot.Size = new Size(S(8), S(8));
            dot.Location = new Point(S(8), S(11));
            dot.BackColor = dotColor;

            string titleText = alert.Title ?? alert.OriginHost;
            if (alert.BurstCount > 1)
            {
                titleText = string.Format("{0}  [x{1}]", titleText, alert.BurstCount);
            }

            Label lblTitle = new Label();
            lblTitle.Location = new Point(S(22), S(6));
            lblTitle.Size = new Size(rowWidth - S(82), S(18));
            lblTitle.Font = _boldFont;
            lblTitle.ForeColor = _fgPrimary;
            lblTitle.Text = titleText;
            lblTitle.AutoEllipsis = true;
            lblTitle.UseMnemonic = false;

            Label lblAge = new Label();
            lblAge.Location = new Point(rowWidth - S(60), S(6));
            lblAge.Size = new Size(S(52), S(18));
            lblAge.TextAlign = ContentAlignment.MiddleRight;
            lblAge.Font = _smallFont;
            lblAge.ForeColor = _fgMuted;
            lblAge.Text = FormatRelativeAge(alert.LastArrivalUtc);
            lblAge.UseMnemonic = false;

            string bodyPreview = string.IsNullOrEmpty(alert.Body)
                ? alert.OriginHost
                : alert.Body.Replace('\r', ' ').Replace('\n', ' ');
            if (!string.IsNullOrEmpty(alert.ProfileName) &&
                !string.Equals(alert.ProfileName, "Default", StringComparison.OrdinalIgnoreCase))
            {
                bodyPreview = string.Format("[{0}] {1}", alert.ProfileName, bodyPreview);
            }
            if (bodyPreview.Length > 130)
            {
                bodyPreview = bodyPreview.Substring(0, 127) + "...";
            }

            Label lblBody = new Label();
            lblBody.Location = new Point(S(22), S(25));
            lblBody.Size = new Size(rowWidth - S(30), S(32));
            lblBody.Font = _smallFont;
            lblBody.ForeColor = _fgSecondary;
            lblBody.Text = bodyPreview;
            lblBody.AutoEllipsis = true;
            lblBody.UseMnemonic = false;

            row.Height = string.IsNullOrEmpty(alert.Body) ? S(48) : S(62);
            row.Controls.Add(dot);
            row.Controls.Add(lblTitle);
            row.Controls.Add(lblAge);
            row.Controls.Add(lblBody);

            string targetKey = alert.AlertKey;
            EventHandler clickHandler = delegate
            {
                _engine.ActivateAlertAndAcknowledge(targetKey);
                if (_engine.GetSnapshot().PendingCount == 0)
                {
                    HideCard();
                }
            };
            EventHandler enterHandler = delegate { row.BackColor = _bgRowHover; };
            EventHandler leaveHandler = delegate { row.BackColor = _bgRow; };

            row.Click += clickHandler;
            row.MouseEnter += enterHandler;
            row.MouseLeave += leaveHandler;
            for (int i = 0; i < row.Controls.Count; i++)
            {
                row.Controls[i].Click += clickHandler;
                row.Controls[i].MouseEnter += enterHandler;
                row.Controls[i].MouseLeave += leaveHandler;
            }

            return row;
        }

        private void ClearRowControls()
        {
            while (_rowsPanel.Controls.Count > 0)
            {
                Control c = _rowsPanel.Controls[0];
                _rowsPanel.Controls.RemoveAt(0);
                c.Dispose();
            }
        }

        private void PositionInCorner(string corner)
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int margin = S(14);
            int x;
            int y;

            if (string.Equals(corner, "TopLeft", StringComparison.OrdinalIgnoreCase))
            {
                x = area.Left + margin;
                y = area.Top + margin;
            }
            else if (string.Equals(corner, "TopRight", StringComparison.OrdinalIgnoreCase))
            {
                x = area.Right - Width - margin;
                y = area.Top + margin;
            }
            else if (string.Equals(corner, "BottomLeft", StringComparison.OrdinalIgnoreCase))
            {
                x = area.Left + margin;
                y = area.Bottom - Height - margin;
            }
            else
            {
                x = area.Right - Width - margin;
                y = area.Bottom - Height - margin;
            }

            Location = new Point(x, y);
        }

        private static string FormatRelativeAge(DateTime utcTime)
        {
            if (utcTime == DateTime.MinValue)
            {
                return string.Empty;
            }
            TimeSpan diff = DateTime.UtcNow - utcTime;
            if (diff.TotalSeconds < 10)
            {
                return "just now";
            }
            if (diff.TotalSeconds < 60)
            {
                return string.Format("{0}s ago", (int)diff.TotalSeconds);
            }
            if (diff.TotalMinutes < 60)
            {
                return string.Format("{0}m ago", (int)diff.TotalMinutes);
            }
            return string.Format("{0}h ago", (int)diff.TotalHours);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                if (_ageTimer != null)
                {
                    _ageTimer.Stop();
                    _ageTimer.Dispose();
                    _ageTimer = null;
                }
                if (_baseFont != null) { _baseFont.Dispose(); _baseFont = null; }
                if (_boldFont != null) { _boldFont.Dispose(); _boldFont = null; }
                if (_smallFont != null) { _smallFont.Dispose(); _smallFont = null; }
                if (_badgeFont != null) { _badgeFont.Dispose(); _badgeFont = null; }
            }
        }
    }
}
