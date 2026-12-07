using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace PingGuard
{
    public enum AlertCategory
    {
        Update = 0,
        Prompt = 1
    }

    public sealed class PendingAlert
    {
        public string AlertKey;
        public string PrimaryId;
        public string OriginHost;
        public string OriginUrl;
        public string ProfileName;
        public string Title;
        public string Body;
        public string LaunchArgs;
        public string Tag;
        public string Group;
        public AlertCategory Category;
        public DateTime FirstArrivalUtc;
        public DateTime LastArrivalUtc;
        public int BurstCount;
        public DateTime LastNagUtc;
        public int NagCount;

        public PendingAlert Clone()
        {
            PendingAlert copy = new PendingAlert();
            copy.AlertKey = AlertKey;
            copy.PrimaryId = PrimaryId;
            copy.OriginHost = OriginHost;
            copy.OriginUrl = OriginUrl;
            copy.ProfileName = ProfileName;
            copy.Title = Title;
            copy.Body = Body;
            copy.LaunchArgs = LaunchArgs;
            copy.Tag = Tag;
            copy.Group = Group;
            copy.Category = Category;
            copy.FirstArrivalUtc = FirstArrivalUtc;
            copy.LastArrivalUtc = LastArrivalUtc;
            copy.BurstCount = BurstCount;
            copy.LastNagUtc = LastNagUtc;
            copy.NagCount = NagCount;
            return copy;
        }
    }

    public sealed class RecentToastEntry
    {
        public DateTime TimestampLocal;
        public string OriginHost;
        public string Title;
        public string Body;
        public AlertCategory Category;
        public string Outcome;

        public RecentToastEntry Clone()
        {
            RecentToastEntry copy = new RecentToastEntry();
            copy.TimestampLocal = TimestampLocal;
            copy.OriginHost = OriginHost;
            copy.Title = Title;
            copy.Body = Body;
            copy.Category = Category;
            copy.Outcome = Outcome;
            return copy;
        }
    }

    public sealed class EngineSnapshot
    {
        public bool Enabled;
        public bool SoundEnabled;
        public bool IsSnoozed;
        public DateTime SnoozeUntilLocal;
        public int PendingCount;
        public int TotalBurstCount;
        public AlertCategory HighestCategory;
        public List<PendingAlert> PendingAlerts;
        public string LastStatusNote;
    }

    public sealed class PingEngine : IDisposable
    {
        private const int MaxRecentEntries = 30;
        private const long MaxLogBytes = 262144;
        private const int KeepLogLines = 300;

        private readonly object _sync = new object();
        private readonly object _scanSync = new object();
        private readonly object _logSync = new object();

        private AppConfig _config;
        private readonly string _dbPath;
        private readonly string _walPath;
        private readonly SoundEngine _soundEngine;
        private readonly HashSet<string> _seenKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<PendingAlert> _pending = new List<PendingAlert>();
        private readonly List<RecentToastEntry> _recent = new List<RecentToastEntry>();

        private bool _seeded;
        private bool _disposed;
        private DateTime _snoozeUntilUtc = DateTime.MinValue;
        private IntPtr _flashedHwnd = IntPtr.Zero;
        private string _lastStatusNote = "Initializing...";
        private long _lastDbWriteTicks = -1;
        private long _lastDbLength = -1;
        private long _lastWalWriteTicks = -1;
        private long _lastWalLength = -1;
        private int _pollSkipCount;

        private FileSystemWatcher _watcher;
        private Timer _debounceTimer;
        private Timer _pollTimer;
        private Timer _maintTimer;

        public event EventHandler AlertsChanged;
        public event EventHandler PopupRequested;
        public event EventHandler StateChanged;

        public PingEngine(AppConfig config)
        {
            _config = config != null ? config.Clone() : AppConfig.CreateDefault();
            _config.Normalize();
            _dbPath = WpnSqliteReader.GetDefaultDbPath();
            _walPath = _dbPath + "-wal";
            _soundEngine = new SoundEngine();
        }

        public AppConfig Config
        {
            get
            {
                lock (_sync)
                {
                    return _config.Clone();
                }
            }
        }

        public string DbPath
        {
            get { return _dbPath; }
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
            }

            TrySeedInitialRows();
            StartWatcher();

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
                if (_debounceTimer == null)
                {
                    _debounceTimer = new Timer(OnDebounceTick, null, Timeout.Infinite, Timeout.Infinite);
                }
                if (_pollTimer == null)
                {
                    _pollTimer = new Timer(OnPollTick, null, 1000, 1000);
                }
                if (_maintTimer == null)
                {
                    _maintTimer = new Timer(OnMaintTick, null, 1000, 1000);
                }
            }

            WriteLog("PingGuard started. Watching " + _dbPath);
            RaiseStateChanged();
        }

        public void UpdateConfig(AppConfig updated, bool save)
        {
            if (updated == null)
            {
                return;
            }
            AppConfig copy = updated.Clone();
            copy.Normalize();

            lock (_sync)
            {
                _config = copy;
            }

            if (save)
            {
                try
                {
                    ConfigStore.Save(copy);
                }
                catch (Exception ex)
                {
                    WriteLog("Config save error: " + ex.Message);
                }
            }

            RaiseStateChanged();
            RaiseAlertsChanged();
        }

        public EngineSnapshot GetSnapshot()
        {
            lock (_sync)
            {
                return BuildSnapshotLocked();
            }
        }

        public List<RecentToastEntry> GetRecentHistory()
        {
            lock (_sync)
            {
                List<RecentToastEntry> copy = new List<RecentToastEntry>(_recent.Count);
                for (int i = 0; i < _recent.Count; i++)
                {
                    copy.Add(_recent[i].Clone());
                }
                return copy;
            }
        }

        public void AcknowledgeAll(string reason)
        {
            IntPtr hwndToClear = IntPtr.Zero;
            int clearedCount = 0;
            bool autoClear = false;
            List<PendingAlert> clearedSnapshot = null;

            lock (_sync)
            {
                clearedCount = _pending.Count;
                autoClear = _config.AutoClearWindowsNotification;
                if (autoClear && clearedCount > 0)
                {
                    clearedSnapshot = new List<PendingAlert>(_pending.Count);
                    for (int i = 0; i < _pending.Count; i++)
                    {
                        clearedSnapshot.Add(_pending[i].Clone());
                    }
                }
                _pending.Clear();
                _snoozeUntilUtc = DateTime.MinValue;
                hwndToClear = _flashedHwnd;
                _flashedHwnd = IntPtr.Zero;
                if (clearedCount > 0)
                {
                    _lastStatusNote = "Dismissed (" + (reason ?? "acknowledged") + ")";
                }
            }

            if (hwndToClear != IntPtr.Zero)
            {
                Win32Focus.FlashTaskbar(hwndToClear, false);
            }

            if (clearedSnapshot != null)
            {
                for (int i = 0; i < clearedSnapshot.Count; i++)
                {
                    PendingAlert p = clearedSnapshot[i];
                    if (!string.IsNullOrEmpty(p.Tag))
                    {
                        ChromeToastBridge.RemoveWindowsToast(p.PrimaryId, p.Tag, p.Group);
                    }
                }
            }

            if (clearedCount > 0)
            {
                WriteLog(string.Format("Acknowledged {0} pending alert(s): {1}", clearedCount, reason ?? "user"));
                RaiseAlertsChanged();
                RaiseStateChanged();
            }
        }

        public void Snooze(int minutes)
        {
            if (minutes < 1)
            {
                minutes = 1;
            }
            IntPtr hwndToClear = IntPtr.Zero;
            DateTime untilUtc = DateTime.UtcNow.AddMinutes(minutes);

            lock (_sync)
            {
                _snoozeUntilUtc = untilUtc;
                hwndToClear = _flashedHwnd;
                _flashedHwnd = IntPtr.Zero;
                _lastStatusNote = string.Format("Snoozed until {0:HH:mm}", untilUtc.ToLocalTime());
            }

            if (hwndToClear != IntPtr.Zero)
            {
                Win32Focus.FlashTaskbar(hwndToClear, false);
            }

            WriteLog(string.Format("Snoozed for {0} minute(s).", minutes));
            RaiseAlertsChanged();
            RaiseStateChanged();
        }

        public void CancelSnooze()
        {
            bool changed = false;
            bool hasPending = false;
            lock (_sync)
            {
                if (_snoozeUntilUtc != DateTime.MinValue)
                {
                    _snoozeUntilUtc = DateTime.MinValue;
                    changed = true;
                    _lastStatusNote = "Snooze canceled";
                }
                hasPending = _pending.Count > 0;
            }

            if (changed)
            {
                WriteLog("Snooze canceled.");
                RaiseAlertsChanged();
                RaiseStateChanged();
                if (hasPending)
                {
                    RaisePopupRequested();
                }
            }
        }

        public void ActivateAlertAndAcknowledge(string alertKey)
        {
            PendingAlert target = null;
            IntPtr hwndToClear = IntPtr.Zero;
            bool autoClear = false;

            lock (_sync)
            {
                autoClear = _config.AutoClearWindowsNotification;
                if (_pending.Count > 0)
                {
                    if (!string.IsNullOrEmpty(alertKey))
                    {
                        for (int i = 0; i < _pending.Count; i++)
                        {
                            if (string.Equals(_pending[i].AlertKey, alertKey, StringComparison.Ordinal))
                            {
                                target = _pending[i].Clone();
                                _pending.RemoveAt(i);
                                break;
                            }
                        }
                    }
                    if (target == null)
                    {
                        PendingAlert top = PickHighestPriorityLocked();
                        if (top != null)
                        {
                            target = top.Clone();
                            _pending.Remove(top);
                        }
                    }
                }

                if (_pending.Count == 0)
                {
                    _snoozeUntilUtc = DateTime.MinValue;
                    hwndToClear = _flashedHwnd;
                    _flashedHwnd = IntPtr.Zero;
                }
                if (target != null)
                {
                    _lastStatusNote = "Opened (" + target.Title + ")";
                }
            }

            if (hwndToClear != IntPtr.Zero)
            {
                Win32Focus.FlashTaskbar(hwndToClear, false);
            }

            if (target != null)
            {
                if (autoClear && !string.IsNullOrEmpty(target.Tag))
                {
                    ChromeToastBridge.RemoveWindowsToast(target.PrimaryId, target.Tag, target.Group);
                }

                bool activated = false;
                string method = string.Empty;
                if (!string.IsNullOrEmpty(target.LaunchArgs))
                {
                    activated = ChromeToastBridge.ActivateChromeNotification(target.PrimaryId, target.LaunchArgs, out method);
                }

                if (activated)
                {
                    WriteLog(string.Format("Activated Chrome notification ({0}) [{1}] {2}",
                        method, target.OriginHost, target.Title));
                }
                else
                {
                    IntPtr hwnd = Win32Focus.FindBestChromeWindow(target.OriginHost ?? string.Empty, target.Title ?? string.Empty);
                    if (hwnd != IntPtr.Zero)
                    {
                        Win32Focus.FocusWindow(hwnd);
                    }
                    WriteLog(string.Format("Focused Chrome window (fallback) [{0}] {1}",
                        target.OriginHost, target.Title));
                }

                RaiseAlertsChanged();
                RaiseStateChanged();
            }
            else
            {
                IntPtr hwnd = Win32Focus.FindBestChromeWindow(string.Empty, string.Empty);
                if (hwnd != IntPtr.Zero)
                {
                    Win32Focus.FocusWindow(hwnd);
                }
            }
        }

        public void FocusBestChromeAndAcknowledge(string originHost, string titleHint)
        {
            bool hasPending;
            lock (_sync)
            {
                hasPending = _pending.Count > 0;
            }
            if (hasPending)
            {
                ActivateAlertAndAcknowledge(null);
                return;
            }

            IntPtr hwnd = Win32Focus.FindBestChromeWindow(originHost ?? string.Empty, titleHint ?? string.Empty);
            if (hwnd != IntPtr.Zero)
            {
                Win32Focus.FocusWindow(hwnd);
            }
        }

        public int ClearWindowsChromeNotifications()
        {
            int cleared = 0;
            if (ChromeToastBridge.ClearAppToasts("Chrome"))
            {
                cleared++;
            }
            if (Config.WatchChromePwas)
            {
                List<WpnHandlerInfo> handlers = WpnSqliteReader.GetChromeHandlers(_dbPath);
                for (int i = 0; i < handlers.Count; i++)
                {
                    string pid = handlers[i].PrimaryId;
                    if (!string.IsNullOrEmpty(pid) && !string.Equals(pid, "Chrome", StringComparison.OrdinalIgnoreCase))
                    {
                        if (ChromeToastBridge.ClearAppToasts(pid))
                        {
                            cleared++;
                        }
                    }
                }
            }
            WriteLog(string.Format("Cleared Chrome Windows Notification Center ({0} handler(s)).", cleared));
            return cleared;
        }

        public void PlayTestSound(AlertCategory category, bool isRepeat)
        {
            AppConfig cfg = Config;
            if (!cfg.SoundEnabled)
            {
                return;
            }
            if (isRepeat)
            {
                _soundEngine.PlayPresetOrCustom(cfg.RepeatSoundPreset, string.Empty, cfg.SoundVolumePercent, true);
            }
            else if (category == AlertCategory.Prompt)
            {
                _soundEngine.PlayPresetOrCustom(cfg.PromptSoundPreset, cfg.PromptCustomWavPath, cfg.SoundVolumePercent, false);
            }
            else
            {
                _soundEngine.PlayPresetOrCustom(cfg.UpdateSoundPreset, cfg.UpdateCustomWavPath, cfg.SoundVolumePercent, false);
            }
        }

        public void SimulateAlert(string originHost, string title, string body, bool forcePrompt)
        {
            ParsedToast synthetic = new ParsedToast();
            synthetic.OriginHost = string.IsNullOrEmpty(originHost) ? "example.com" : originHost;
            synthetic.OriginUrl = "https://" + synthetic.OriginHost + "/";
            synthetic.Title = string.IsNullOrEmpty(title)
                ? (forcePrompt ? "Assistant - Input needed" : "Assistant - Turn complete")
                : title;
            synthetic.Body = string.IsNullOrEmpty(body)
                ? (forcePrompt ? "Waiting for your approval on command execution." : "Finished summarizing your files.")
                : body;
            synthetic.ArrivalUtc = DateTime.UtcNow;
            synthetic.DedupeKey = "sim-" + Guid.NewGuid().ToString("N");

            IngestToast(synthetic, false, true, forcePrompt ? AlertCategory.Prompt : AlertCategory.Update);
        }

        public static bool MatchesOriginFilter(string originHost, AppConfig cfg)
        {
            if (cfg == null)
            {
                return false;
            }
            string cleanHost = AppConfig.CleanOriginEntry(originHost);
            if (string.IsNullOrEmpty(cleanHost))
            {
                cleanHost = originHost ?? string.Empty;
            }

            if (MatchesOriginList(cleanHost, cfg.MutedOrigins))
            {
                return false;
            }
            if (cfg.AllowAllChromeSites)
            {
                return true;
            }
            return MatchesOriginList(cleanHost, cfg.AllowedOrigins);
        }

        public static bool MatchesOriginList(string host, List<string> rules)
        {
            if (string.IsNullOrEmpty(host) || rules == null || rules.Count == 0)
            {
                return false;
            }

            string h = AppConfig.CleanOriginEntry(host);
            if (string.IsNullOrEmpty(h))
            {
                h = host.Trim().ToLowerInvariant();
            }

            for (int i = 0; i < rules.Count; i++)
            {
                string pat = AppConfig.CleanOriginEntry(rules[i]);
                if (string.IsNullOrEmpty(pat))
                {
                    continue;
                }
                if (pat.StartsWith("*.", StringComparison.Ordinal))
                {
                    pat = pat.Substring(2);
                }
                if (string.IsNullOrEmpty(pat))
                {
                    continue;
                }
                if (string.Equals(h, pat, StringComparison.OrdinalIgnoreCase) ||
                    h.EndsWith("." + pat, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public static AlertCategory Classify(string title, string body, AppConfig cfg)
        {
            if (cfg == null || cfg.PromptKeywords == null || cfg.PromptKeywords.Count == 0)
            {
                return AlertCategory.Update;
            }
            string t = title ?? string.Empty;
            string b = body ?? string.Empty;

            for (int i = 0; i < cfg.PromptKeywords.Count; i++)
            {
                string kw = cfg.PromptKeywords[i];
                if (string.IsNullOrEmpty(kw))
                {
                    continue;
                }
                if (t.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    b.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return AlertCategory.Prompt;
                }
            }
            return AlertCategory.Update;
        }

        private void StartWatcher()
        {
            try
            {
                string dir = Path.GetDirectoryName(_dbPath);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                {
                    return;
                }

                _watcher = new FileSystemWatcher(dir, "wpndatabase.db*");
                _watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime;
                _watcher.Changed += OnWatcherEvent;
                _watcher.Created += OnWatcherEvent;
                _watcher.Renamed += OnWatcherRenamed;
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                WriteLog("FileSystemWatcher init warning: " + ex.Message);
            }
        }

        private void OnWatcherEvent(object sender, FileSystemEventArgs e)
        {
            ScheduleDebouncedScan();
        }

        private void OnWatcherRenamed(object sender, RenamedEventArgs e)
        {
            ScheduleDebouncedScan();
        }

        private void ScheduleDebouncedScan()
        {
            lock (_sync)
            {
                if (_disposed || _debounceTimer == null)
                {
                    return;
                }
                try
                {
                    _debounceTimer.Change(120, Timeout.Infinite);
                }
                catch
                {
                }
            }
        }

        private void OnDebounceTick(object state)
        {
            ScanDatabase(true);
        }

        private void OnPollTick(object state)
        {
            ScanDatabase(false);
        }

        private void OnMaintTick(object state)
        {
            bool shouldAutoAck = false;
            bool shouldNagSound = false;
            bool shouldShowSnoozeWakeup = false;
            bool showPopupCard = true;
            bool enabled;
            int activeThreshold;
            string repeatPreset = "GentleTap";
            int volumePct = 55;
            DateTime nowUtc = DateTime.UtcNow;

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                enabled = _config.Enabled;
                showPopupCard = _config.ShowPopupCard;
                activeThreshold = _config.ActiveIdleThresholdSec;
                repeatPreset = _config.RepeatSoundPreset;
                volumePct = _config.SoundVolumePercent;

                if (_snoozeUntilUtc != DateTime.MinValue && nowUtc >= _snoozeUntilUtc)
                {
                    _snoozeUntilUtc = DateTime.MinValue;
                    _lastStatusNote = "Snooze ended";
                    if (_pending.Count > 0 && enabled)
                    {
                        for (int i = 0; i < _pending.Count; i++)
                        {
                            _pending[i].LastNagUtc = nowUtc;
                        }
                        shouldShowSnoozeWakeup = true;
                        shouldNagSound = _config.SoundEnabled;
                    }
                }

                if (_pending.Count > 0 && _config.AutoAcknowledgeOnChromeFocus)
                {
                    shouldAutoAck = true;
                }
                else if (_pending.Count > 0 && enabled && _snoozeUntilUtc == DateTime.MinValue && !shouldShowSnoozeWakeup)
                {
                    PendingAlert top = PickHighestPriorityLocked();
                    if (top != null)
                    {
                        int intervalSec = top.Category == AlertCategory.Prompt
                            ? _config.PromptRepeatIntervalSec
                            : _config.UpdateRepeatIntervalSec;
                        int maxRepeats = top.Category == AlertCategory.Prompt
                            ? _config.PromptMaxRepeats
                            : _config.UpdateMaxRepeats;

                        if (intervalSec > 0 && maxRepeats > 0 && top.NagCount < maxRepeats &&
                            (nowUtc - top.LastNagUtc).TotalSeconds >= intervalSec)
                        {
                            top.LastNagUtc = nowUtc;
                            top.NagCount++;
                            shouldNagSound = _config.SoundEnabled;
                            _lastStatusNote = string.Format("Repeat ping #{0} ({1})", top.NagCount, top.OriginHost);
                        }
                    }
                }
            }

            if (shouldAutoAck && Win32Focus.IsChromeActivelyFocused(activeThreshold))
            {
                AcknowledgeAll("Chrome active");
                return;
            }

            if (shouldShowSnoozeWakeup)
            {
                WriteLog("Snooze expired with pending alert(s).");
                RaiseAlertsChanged();
                RaiseStateChanged();
                if (showPopupCard)
                {
                    RaisePopupRequested();
                }
            }

            if (shouldNagSound)
            {
                _soundEngine.PlayPresetOrCustom(repeatPreset, string.Empty, volumePct, true);
                RaiseStateChanged();
            }
        }

        private void TrySeedInitialRows()
        {
            lock (_scanSync)
            {
                if (_seeded)
                {
                    return;
                }

                string err;
                List<WpnNotificationRow> rows = WpnSqliteReader.ReadChromeToasts(_dbPath, true, out err);
                if (!string.IsNullOrEmpty(err))
                {
                    lock (_sync)
                    {
                        _lastStatusNote = "Waiting for WPN DB: " + err;
                    }
                    return;
                }

                lock (_sync)
                {
                    for (int i = 0; i < rows.Count; i++)
                    {
                        ParsedToast parsed = ChromeToastParser.Parse(rows[i]);
                        _seenKeys.Add(parsed.DedupeKey);
                    }
                    _seeded = true;
                    _lastStatusNote = "Watching Chrome notifications";
                }
            }
        }

        private void ScanDatabase(bool forceQuery)
        {
            lock (_scanSync)
            {
                bool seeded;
                bool watchPwas;
                lock (_sync)
                {
                    if (_disposed)
                    {
                        return;
                    }
                    seeded = _seeded;
                    watchPwas = _config.WatchChromePwas;
                }

                if (!seeded)
                {
                    TrySeedInitialRows();
                    lock (_sync)
                    {
                        if (!_seeded)
                        {
                            return;
                        }
                    }
                }

                long dbWriteTicks;
                long dbLen;
                long walWriteTicks;
                long walLen;
                ReadFileStamp(_dbPath, out dbWriteTicks, out dbLen);
                ReadFileStamp(_walPath, out walWriteTicks, out walLen);

                bool stampChanged =
                    dbWriteTicks != _lastDbWriteTicks ||
                    dbLen != _lastDbLength ||
                    walWriteTicks != _lastWalWriteTicks ||
                    walLen != _lastWalLength;

                if (!forceQuery && !stampChanged && _pollSkipCount < 2)
                {
                    _pollSkipCount++;
                    return;
                }

                _pollSkipCount = 0;
                _lastDbWriteTicks = dbWriteTicks;
                _lastDbLength = dbLen;
                _lastWalWriteTicks = walWriteTicks;
                _lastWalLength = walLen;

                string err;
                List<WpnNotificationRow> rows = WpnSqliteReader.ReadChromeToasts(_dbPath, watchPwas, out err);
                if (!string.IsNullOrEmpty(err))
                {
                    return;
                }

                List<ParsedToast> freshToasts = new List<ParsedToast>();
                HashSet<string> activeKeys = new HashSet<string>(StringComparer.Ordinal);
                bool suppressFocused = false;
                int idleThreshold = 30;

                lock (_sync)
                {
                    for (int i = 0; i < rows.Count; i++)
                    {
                        ParsedToast parsed = ChromeToastParser.Parse(rows[i]);
                        activeKeys.Add(parsed.DedupeKey);
                        if (_seenKeys.Add(parsed.DedupeKey))
                        {
                            freshToasts.Add(parsed);
                        }
                    }

                    // Keep seen-set bounded over long uptimes while retaining all active rows.
                    if (_seenKeys.Count > 4096)
                    {
                        _seenKeys.Clear();
                        foreach (string k in activeKeys)
                        {
                            _seenKeys.Add(k);
                        }
                    }

                    if (freshToasts.Count > 0)
                    {
                        suppressFocused = _config.SuppressWhenChromeFocused;
                        idleThreshold = _config.ActiveIdleThresholdSec;
                    }
                }

                if (freshToasts.Count == 0)
                {
                    return;
                }

                bool chromeFocused = suppressFocused &&
                                     Win32Focus.IsChromeActivelyFocused(idleThreshold);

                for (int i = 0; i < freshToasts.Count; i++)
                {
                    IngestToast(freshToasts[i], chromeFocused, false, null);
                }
            }
        }

        private static void ReadFileStamp(string path, out long writeTicks, out long length)
        {
            writeTicks = 0;
            length = 0;
            try
            {
                if (File.Exists(path))
                {
                    FileInfo fi = new FileInfo(path);
                    writeTicks = fi.LastWriteTimeUtc.Ticks;
                    length = fi.Length;
                }
            }
            catch
            {
            }
        }

        private void IngestToast(ParsedToast toast, bool chromeFocused, bool isSimulation, AlertCategory? forcedCategory)
        {
            AppConfig cfg = Config;
            AlertCategory category = forcedCategory.HasValue
                ? forcedCategory.Value
                : Classify(toast.Title, toast.Body, cfg);

            if (!isSimulation && !cfg.Enabled)
            {
                RecordRecent(toast, category, "Paused");
                return;
            }

            if (!isSimulation && !MatchesOriginFilter(toast.OriginHost, cfg))
            {
                RecordRecent(toast, category, "Filtered");
                return;
            }

            if (!isSimulation && cfg.SuppressWhenChromeFocused && chromeFocused)
            {
                RecordRecent(toast, category, "Suppressed");
                WriteLog(string.Format("Suppressed (Chrome active) [{0}] {1}", toast.OriginHost, toast.Title));
                if (cfg.AutoClearWindowsNotification && !string.IsNullOrEmpty(toast.Tag))
                {
                    ChromeToastBridge.RemoveWindowsToast(toast.PrimaryId, toast.Tag, toast.Group);
                }
                RaiseStateChanged();
                return;
            }

            bool playSound = false;
            bool isPromptSound = false;
            bool requestPopup = false;
            bool shouldFlash = false;
            string outcome = isSimulation ? "Simulated" : "Pinged";
            string convKey = BuildConversationKey(toast);

            DateTime nowUtc = DateTime.UtcNow;

            lock (_sync)
            {
                bool isSnoozed = _snoozeUntilUtc != DateTime.MinValue && nowUtc < _snoozeUntilUtc;

                PendingAlert existing = null;
                if (cfg.CoalesceWindowSec > 0)
                {
                    for (int i = _pending.Count - 1; i >= 0; i--)
                    {
                        PendingAlert cand = _pending[i];
                        if (string.Equals(cand.AlertKey, convKey, StringComparison.Ordinal) &&
                            (nowUtc - cand.LastArrivalUtc).TotalSeconds <= cfg.CoalesceWindowSec)
                        {
                            existing = cand;
                            break;
                        }
                    }
                }

                if (existing != null)
                {
                    existing.LastArrivalUtc = nowUtc;
                    existing.BurstCount++;
                    if (!string.IsNullOrEmpty(toast.PrimaryId))
                    {
                        existing.PrimaryId = toast.PrimaryId;
                    }
                    if (!string.IsNullOrEmpty(toast.Title))
                    {
                        existing.Title = toast.Title;
                    }
                    if (!string.IsNullOrEmpty(toast.Body))
                    {
                        existing.Body = toast.Body;
                    }
                    if (!string.IsNullOrEmpty(toast.OriginUrl))
                    {
                        existing.OriginUrl = toast.OriginUrl;
                    }
                    if (!string.IsNullOrEmpty(toast.LaunchArgs))
                    {
                        existing.LaunchArgs = toast.LaunchArgs;
                    }
                    if (!string.IsNullOrEmpty(toast.Tag))
                    {
                        existing.Tag = toast.Tag;
                    }
                    if (!string.IsNullOrEmpty(toast.Group))
                    {
                        existing.Group = toast.Group;
                    }

                    if (existing.Category == AlertCategory.Update && category == AlertCategory.Prompt)
                    {
                        existing.Category = AlertCategory.Prompt;
                        existing.LastNagUtc = nowUtc;
                        existing.NagCount = 0;
                        outcome = isSimulation ? "Simulated" : "Escalated";
                        playSound = cfg.SoundEnabled && !isSnoozed;
                        isPromptSound = true;
                        requestPopup = cfg.ShowPopupCard && !isSnoozed;
                        shouldFlash = cfg.FlashChromeTaskbar && !isSnoozed;
                    }
                    else
                    {
                        outcome = isSimulation ? "Simulated" : "Coalesced";
                        requestPopup = cfg.ShowPopupCard && !isSnoozed;
                    }
                }
                else
                {
                    PendingAlert alert = new PendingAlert();
                    alert.AlertKey = convKey;
                    alert.PrimaryId = toast.PrimaryId ?? "Chrome";
                    alert.OriginHost = toast.OriginHost;
                    alert.OriginUrl = toast.OriginUrl;
                    alert.ProfileName = toast.ProfileName;
                    alert.Title = toast.Title;
                    alert.Body = toast.Body;
                    alert.LaunchArgs = toast.LaunchArgs ?? string.Empty;
                    alert.Tag = toast.Tag ?? string.Empty;
                    alert.Group = toast.Group ?? string.Empty;
                    alert.Category = category;
                    alert.FirstArrivalUtc = toast.ArrivalUtc;
                    alert.LastArrivalUtc = nowUtc;
                    alert.BurstCount = 1;
                    alert.LastNagUtc = nowUtc;
                    alert.NagCount = 0;
                    _pending.Add(alert);

                    playSound = cfg.SoundEnabled && !isSnoozed;
                    isPromptSound = category == AlertCategory.Prompt;
                    requestPopup = cfg.ShowPopupCard && !isSnoozed;
                    shouldFlash = cfg.FlashChromeTaskbar && !isSnoozed;
                }

                _lastStatusNote = string.Format("{0}: [{1}] {2}", outcome, toast.OriginHost, toast.Title);
                AddRecentLocked(toast, category, outcome);
            }

            WriteLog(string.Format("{0} [{1}] ({2}) {3}", outcome, toast.OriginHost, category, toast.Title));

            if (!isSimulation && cfg.AutoClearWindowsNotification && !string.IsNullOrEmpty(toast.Tag))
            {
                ChromeToastBridge.RemoveWindowsToast(toast.PrimaryId, toast.Tag, toast.Group);
            }

            if (playSound)
            {
                if (isPromptSound)
                {
                    _soundEngine.PlayPresetOrCustom(cfg.PromptSoundPreset, cfg.PromptCustomWavPath, cfg.SoundVolumePercent, false);
                }
                else
                {
                    _soundEngine.PlayPresetOrCustom(cfg.UpdateSoundPreset, cfg.UpdateCustomWavPath, cfg.SoundVolumePercent, false);
                }
            }

            if (shouldFlash)
            {
                IntPtr chromeHwnd = Win32Focus.FindBestChromeWindow(toast.OriginHost, toast.Title);
                if (chromeHwnd != IntPtr.Zero)
                {
                    lock (_sync)
                    {
                        _flashedHwnd = chromeHwnd;
                    }
                    Win32Focus.FlashTaskbar(chromeHwnd, true);
                }
            }

            RaiseAlertsChanged();
            RaiseStateChanged();
            if (requestPopup)
            {
                RaisePopupRequested();
            }
        }

        public static string BuildConversationKey(ParsedToast toast)
        {
            if (toast == null)
            {
                return string.Empty;
            }
            string host = (toast.OriginHost ?? string.Empty).Trim().ToLowerInvariant();
            string prof = (toast.ProfileName ?? string.Empty).Trim().ToLowerInvariant();
            string title = (toast.Title ?? string.Empty).Trim().ToLowerInvariant();
            return host + "|" + prof + "|" + title;
        }

        private void RecordRecent(ParsedToast toast, AlertCategory category, string outcome)
        {
            lock (_sync)
            {
                AddRecentLocked(toast, category, outcome);
            }
        }

        private void AddRecentLocked(ParsedToast toast, AlertCategory category, string outcome)
        {
            RecentToastEntry entry = new RecentToastEntry();
            entry.TimestampLocal = DateTime.Now;
            entry.OriginHost = toast.OriginHost;
            entry.Title = toast.Title;
            entry.Body = toast.Body;
            entry.Category = category;
            entry.Outcome = outcome;

            _recent.Insert(0, entry);
            if (_recent.Count > MaxRecentEntries)
            {
                _recent.RemoveRange(MaxRecentEntries, _recent.Count - MaxRecentEntries);
            }
        }

        private PendingAlert PickHighestPriorityLocked()
        {
            if (_pending.Count == 0)
            {
                return null;
            }
            PendingAlert best = _pending[0];
            for (int i = 1; i < _pending.Count; i++)
            {
                PendingAlert cand = _pending[i];
                if (cand.Category > best.Category ||
                    (cand.Category == best.Category && cand.LastArrivalUtc > best.LastArrivalUtc))
                {
                    best = cand;
                }
            }
            return best;
        }

        private EngineSnapshot BuildSnapshotLocked()
        {
            EngineSnapshot snap = new EngineSnapshot();
            snap.Enabled = _config.Enabled;
            snap.SoundEnabled = _config.SoundEnabled;
            snap.IsSnoozed = _snoozeUntilUtc != DateTime.MinValue && DateTime.UtcNow < _snoozeUntilUtc;
            snap.SnoozeUntilLocal = snap.IsSnoozed ? _snoozeUntilUtc.ToLocalTime() : DateTime.MinValue;
            snap.PendingCount = _pending.Count;
            snap.LastStatusNote = _lastStatusNote;

            int bursts = 0;
            AlertCategory highest = AlertCategory.Update;
            List<PendingAlert> list = new List<PendingAlert>(_pending.Count);
            for (int i = 0; i < _pending.Count; i++)
            {
                PendingAlert p = _pending[i];
                bursts += p.BurstCount;
                if (p.Category > highest)
                {
                    highest = p.Category;
                }
                list.Add(p.Clone());
            }

            // Sort newest/highest priority first for display
            list.Sort(delegate(PendingAlert a, PendingAlert b)
            {
                int cmpCat = b.Category.CompareTo(a.Category);
                if (cmpCat != 0)
                {
                    return cmpCat;
                }
                return b.LastArrivalUtc.CompareTo(a.LastArrivalUtc);
            });

            snap.TotalBurstCount = bursts;
            snap.HighestCategory = highest;
            snap.PendingAlerts = list;
            return snap;
        }

        private void WriteLog(string message)
        {
            lock (_logSync)
            {
                try
                {
                    string dir = ConfigStore.GetConfigDir();
                    if (!Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    string logPath = ConfigStore.GetLogPath();
                    if (File.Exists(logPath))
                    {
                        FileInfo fi = new FileInfo(logPath);
                        if (fi.Length > MaxLogBytes)
                        {
                            string[] lines = File.ReadAllLines(logPath);
                            int skip = Math.Max(0, lines.Length - KeepLogLines);
                            string[] kept = new string[lines.Length - skip];
                            Array.Copy(lines, skip, kept, 0, kept.Length);
                            File.WriteAllLines(logPath, kept, new UTF8Encoding(false));
                        }
                    }

                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}",
                        DateTime.Now, message, Environment.NewLine);
                    File.AppendAllText(logPath, line, new UTF8Encoding(false));
                }
                catch
                {
                }
            }
        }

        private void RaiseAlertsChanged()
        {
            EventHandler handler = AlertsChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void RaisePopupRequested()
        {
            EventHandler handler = PopupRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void RaiseStateChanged()
        {
            EventHandler handler = StateChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        public void Dispose()
        {
            Timer debounce = null;
            Timer poll = null;
            Timer maint = null;
            FileSystemWatcher watcher = null;
            IntPtr flashed = IntPtr.Zero;

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                debounce = _debounceTimer;
                _debounceTimer = null;
                poll = _pollTimer;
                _pollTimer = null;
                maint = _maintTimer;
                _maintTimer = null;
                watcher = _watcher;
                _watcher = null;
                flashed = _flashedHwnd;
                _flashedHwnd = IntPtr.Zero;
            }

            if (watcher != null)
            {
                try
                {
                    watcher.EnableRaisingEvents = false;
                    watcher.Dispose();
                }
                catch
                {
                }
            }
            if (debounce != null) debounce.Dispose();
            if (poll != null) poll.Dispose();
            if (maint != null) maint.Dispose();
            if (flashed != IntPtr.Zero) Win32Focus.FlashTaskbar(flashed, false);

            _soundEngine.Dispose();
        }
    }
}
