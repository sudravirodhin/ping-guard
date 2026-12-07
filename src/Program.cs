using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PingGuard
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\PingGuard_SingleInstance";
        private const int STD_OUTPUT_HANDLE = -11;
        private const uint FILE_TYPE_UNKNOWN = 0x0000;
        private const uint FILE_TYPE_CHAR = 0x0002;

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern bool FreeConsole();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll")]
        private static extern uint GetFileType(IntPtr hFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

        [STAThread]
        private static int Main(string[] args)
        {
            bool openSettings = false;

            if (args != null && args.Length > 0)
            {
                string flag = args[0].Trim().ToLowerInvariant();
                if (flag == "--help" || flag == "-h" || flag == "/?")
                {
                    return RunWithConsole(PrintHelp);
                }
                if (flag == "--version" || flag == "-v")
                {
                    return RunWithConsole(PrintVersion);
                }
                if (flag == "--status")
                {
                    return RunWpnCli(PrintStatus);
                }
                if (flag == "--list-recent")
                {
                    return RunWpnCli(ListRecentWpnToasts);
                }
                if (flag == "--check-config")
                {
                    return RunWithConsole(CheckConfig);
                }
                if (flag == "--silence-chrome")
                {
                    return RunWpnCli(SilenceChromeNotifications);
                }
                if (flag == "--restore-chrome")
                {
                    return RunWpnCli(RestoreChromeNotifications);
                }
                if (flag == "--clear-chrome-tray")
                {
                    return RunWpnCli(ClearChromeTray);
                }
                if (flag == "--self-test")
                {
                    return RunWithConsole(RunSelfTest);
                }
                if (flag == "--test-sound")
                {
                    string kind = args.Length > 1 ? args[1].Trim().ToLowerInvariant() : "prompt";
                    return RunWithConsole(delegate { return RunTestSound(kind); });
                }
                if (flag == "--settings")
                {
                    openSettings = true;
                }
                else
                {
                    return RunWithConsole(delegate
                    {
                        Console.Error.WriteLine("Unknown option: " + args[0]);
                        PrintHelp();
                        return 2;
                    });
                }
            }

            string compatError;
            if (!WpnSqliteReader.CheckCompatibility(out compatError))
            {
                MessageBox.Show(
                    compatError,
                    "PingGuard - Unsupported System",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (openSettings)
                    {
                        MessageBox.Show(
                            "PingGuard is already running in your system tray (click the blue bell icon for Settings or pending alerts).",
                            "PingGuard",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                AppConfig cfg = ConfigStore.LoadOrCreate();
                string exePath = Assembly.GetExecutingAssembly().Location;

                using (PingEngine engine = new PingEngine(cfg))
                {
                    engine.Start();
                    using (TrayApp tray = new TrayApp(engine, exePath, openSettings))
                    {
                        Application.Run(tray);
                    }
                }
            }

            return 0;
        }

        private static bool IsStdoutRedirected()
        {
            IntPtr hOut = GetStdHandle(STD_OUTPUT_HANDLE);
            if (hOut == IntPtr.Zero || hOut == new IntPtr(-1))
            {
                return false;
            }
            uint fileType = GetFileType(hOut);
            if (fileType == FILE_TYPE_UNKNOWN)
            {
                return false;
            }
            if (fileType == FILE_TYPE_CHAR)
            {
                uint mode;
                return !GetConsoleMode(hOut, out mode);
            }
            return true;
        }

        private static int RunWpnCli(Func<int> action)
        {
            return RunWithConsole(delegate
            {
                string compatError;
                if (!WpnSqliteReader.CheckCompatibility(out compatError))
                {
                    Console.Error.WriteLine(compatError);
                    return 1;
                }
                return action();
            });
        }

        private static int RunWithConsole(Func<int> action)
        {
            bool attached = false;
            if (!IsStdoutRedirected())
            {
                attached = AttachConsole(-1);
            }
            try
            {
                return action();
            }
            finally
            {
                Console.Out.Flush();
                Console.Error.Flush();
                if (attached)
                {
                    FreeConsole();
                }
            }
        }

        private static int PrintVersion()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string version = asm.GetName().Version.ToString();
            object[] attrs = asm.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
            if (attrs != null && attrs.Length > 0)
            {
                AssemblyInformationalVersionAttribute infoAttr = attrs[0] as AssemblyInformationalVersionAttribute;
                if (infoAttr != null && !string.IsNullOrEmpty(infoAttr.InformationalVersion))
                {
                    version = infoAttr.InformationalVersion;
                }
            }
            string arch = IntPtr.Size == 8 ? "64-bit" : "32-bit";
            Console.WriteLine(string.Format("PingGuard {0} ({1}, Windows NT {2}, .NET CLR {3})",
                version, arch, Environment.OSVersion.Version, Environment.Version));
            return 0;
        }

        private static int PrintHelp()
        {
            Console.WriteLine("PingGuard - Chrome Windows Notification Coalescer, Smart Chime & Popup Guard");
            Console.WriteLine();
            Console.WriteLine("Usage: PingGuard.exe [option]");
            Console.WriteLine("  (no args)                      Launch system tray watcher (single-instance)");
            Console.WriteLine("  --settings                     Launch tray watcher and open Settings window");
            Console.WriteLine("  --status                       Print WPN DB readability, Chrome handlers, and config");
            Console.WriteLine("  --list-recent                  List current Chrome toast entries in wpndatabase.db");
            Console.WriteLine("  --check-config                 Validate, save, and summarize config.json");
            Console.WriteLine("  --silence-chrome               Turn off Chrome banners & sounds in Windows Settings (keeps Notification Center ON)");
            Console.WriteLine("  --restore-chrome               Restore default Chrome Windows notification banner & sound settings");
            Console.WriteLine("  --clear-chrome-tray            Clear stacked Chrome notifications from Windows Notification Center");
            Console.WriteLine("  --self-test                    Run non-destructive parser/filter/audio/SQLite checks");
            Console.WriteLine("  --test-sound <prompt|update|repeat>  Play configured alert chime and exit");
            Console.WriteLine("  -v, --version                  Show version and platform details");
            Console.WriteLine("  -h, --help                     Show this help text");
            return 0;
        }

        private static int PrintStatus()
        {
            string dbPath = WpnSqliteReader.GetDefaultDbPath();
            string sqliteVer = WpnSqliteReader.GetSqliteVersion();
            string readErr;
            bool readable = WpnSqliteReader.TestReadability(dbPath, out readErr);
            List<WpnHandlerInfo> handlers = readable ? WpnSqliteReader.GetChromeHandlers(dbPath) : new List<WpnHandlerInfo>();
            AppConfig cfg = ConfigStore.LoadOrCreate();

            Console.WriteLine("=== PingGuard Status ===");
            Console.WriteLine("winsqlite3:    " + sqliteVer);
            Console.WriteLine("WPN DB Path:   " + dbPath);
            Console.WriteLine("WPN DB Read:   " + (readable ? "OK" : ("FAILED - " + readErr)));
            Console.WriteLine("Chrome Handlers (" + handlers.Count + "):");
            for (int i = 0; i < handlers.Count; i++)
            {
                WpnHandlerInfo h = handlers[i];
                Console.WriteLine(string.Format("  [{0}] {1} ({2})", h.RecordId, h.PrimaryId, h.HandlerType));
            }
            Console.WriteLine("Config Path:   " + ConfigStore.GetConfigPath());
            Console.WriteLine(string.Format("Enabled={0} | WatchAll={1} | WatchPWAs={2} | Coalesce={3}s",
                cfg.Enabled, cfg.AllowAllChromeSites, cfg.WatchChromePwas, cfg.CoalesceWindowSec));
            Console.WriteLine("AllowedOrigins: " + (cfg.AllowedOrigins.Count > 0 ? string.Join(", ", cfg.AllowedOrigins.ToArray()) : "(none)"));
            Console.WriteLine("MutedOrigins:   " + (cfg.MutedOrigins.Count > 0 ? string.Join(", ", cfg.MutedOrigins.ToArray()) : "(none)"));
            Console.WriteLine(string.Format("SoundEnabled={0} | Vol={1}% | PromptRepeat={2}s/{3}x | UpdateRepeat={4}s/{5}x | Popup={6} ({7}) | AutoClearWinTray={8}",
                cfg.SoundEnabled, cfg.SoundVolumePercent, cfg.PromptRepeatIntervalSec, cfg.PromptMaxRepeats,
                cfg.UpdateRepeatIntervalSec, cfg.UpdateMaxRepeats, cfg.ShowPopupCard, cfg.PopupCorner, cfg.AutoClearWindowsNotification));
            Guid activatorClsid;
            bool hasClsid = ChromeToastBridge.TryResolveChromeActivatorClsid("Chrome", out activatorClsid);
            Console.WriteLine("Chrome Activator: " + (hasClsid ? activatorClsid.ToString("B") : "(not found; will use chrome.exe fallback)"));
            return readable ? 0 : 1;
        }

        private static int ListRecentWpnToasts()
        {
            string dbPath = WpnSqliteReader.GetDefaultDbPath();
            AppConfig cfg = ConfigStore.LoadOrCreate();
            string err;
            List<WpnNotificationRow> rows = WpnSqliteReader.ReadChromeToasts(dbPath, cfg.WatchChromePwas, out err);
            if (!string.IsNullOrEmpty(err))
            {
                Console.Error.WriteLine("Error reading WPN DB: " + err);
                return 1;
            }

            Console.WriteLine(string.Format("Active Chrome toasts in WPN DB: {0}", rows.Count));
            for (int i = 0; i < rows.Count; i++)
            {
                ParsedToast toast = ChromeToastParser.Parse(rows[i]);
                AlertCategory cat = PingEngine.Classify(toast.Title, toast.Body, cfg);
                bool matched = PingEngine.MatchesOriginFilter(toast.OriginHost, cfg);
                Console.WriteLine(string.Format("[{0:yyyy-MM-dd HH:mm:ss}] Id={1} Origin={2} Cat={3} Match={4} Title={5}",
                    toast.ArrivalUtc.ToLocalTime(), toast.NotificationId, toast.OriginHost, cat, matched, toast.Title));
            }
            return 0;
        }

        private static int CheckConfig()
        {
            AppConfig cfg = ConfigStore.LoadOrCreate();
            ConfigStore.Save(cfg);
            Console.WriteLine("Config OK: " + ConfigStore.GetConfigPath());
            Console.WriteLine("AllowedOrigins=" + string.Join(",", cfg.AllowedOrigins.ToArray()));
            Console.WriteLine("CoalesceWindowSec=" + cfg.CoalesceWindowSec);
            return 0;
        }

        private static int SilenceChromeNotifications()
        {
            ConfigStore.SilenceChromeWindowsToasts();
            Console.WriteLine("Configured Windows notification settings for Chrome: banners OFF, sound OFF, Notification Center ON.");
            return 0;
        }

        private static int RestoreChromeNotifications()
        {
            ConfigStore.RestoreChromeWindowsToasts();
            Console.WriteLine("Restored default Windows notification banner and sound settings for Chrome.");
            return 0;
        }

        private static int ClearChromeTray()
        {
            AppConfig cfg = ConfigStore.LoadOrCreate();
            using (PingEngine engine = new PingEngine(cfg))
            {
                int cleared = engine.ClearWindowsChromeNotifications();
                Console.WriteLine(string.Format("Cleared Chrome Windows Notification Center ({0} handler(s)).", cleared));
            }
            return 0;
        }

        private static int RunTestSound(string kind)
        {
            AppConfig cfg = ConfigStore.LoadOrCreate();
            using (SoundEngine engine = new SoundEngine())
            {
                if (kind == "update")
                {
                    engine.PlayPresetOrCustom(cfg.UpdateSoundPreset, cfg.UpdateCustomWavPath, cfg.SoundVolumePercent, false);
                }
                else if (kind == "repeat")
                {
                    engine.PlayPresetOrCustom(cfg.RepeatSoundPreset, string.Empty, cfg.SoundVolumePercent, true);
                }
                else
                {
                    engine.PlayPresetOrCustom(cfg.PromptSoundPreset, cfg.PromptCustomWavPath, cfg.SoundVolumePercent, false);
                }
                Thread.Sleep(450);
            }
            Console.WriteLine("Played sound: " + kind);
            return 0;
        }

        private static int RunSelfTest()
        {
            List<string> failures = new List<string>();

            // 1. OS & winsqlite3 compatibility check
            string compatErr;
            if (!WpnSqliteReader.CheckCompatibility(out compatErr))
            {
                failures.Add("Compatibility check failed: " + compatErr);
            }
            else
            {
                Console.WriteLine("PASS: Windows 10/11 + winsqlite3 compatibility");
            }

            // 2. Chrome toast XML parsing (real 7-token launch format + Tag/Group/LaunchArgs)
            string launchPayload = "0|0|Profile 1|Chrome|0|https://chat.example.com/app|p#https://chat.example.com/#1agent-finished-abc";
            string xml = "<toast launch=\"" + launchPayload + "\"><visual><binding template=\"ToastGeneric\"><text>WebAssistant</text><text>Action required: Approve command?</text><text>Line two details</text><text placement=\"attribution\">via chat.example.com</text></binding></visual></toast>";
            WpnNotificationRow row = new WpnNotificationRow();
            row.Order = 7;
            row.Id = 42;
            row.PrimaryId = "Chrome";
            row.Type = "toast";
            row.Tag = "tag_sample_42";
            row.Group = "Notifications";
            row.ArrivalTime = DateTime.UtcNow.ToFileTimeUtc();
            row.DataVersion = 1;
            row.Payload = Encoding.UTF8.GetBytes(xml);

            ParsedToast parsed = ChromeToastParser.Parse(row);
            if (!string.Equals(parsed.OriginHost, "chat.example.com", StringComparison.OrdinalIgnoreCase))
            {
                failures.Add("XML OriginHost mismatch: " + parsed.OriginHost);
            }
            if (parsed.ProfileName != "Profile 1")
            {
                failures.Add("XML ProfileName mismatch (expected 'Profile 1'): " + parsed.ProfileName);
            }
            if (parsed.LaunchArgs != launchPayload || parsed.Tag != "tag_sample_42" || parsed.Group != "Notifications")
            {
                failures.Add("LaunchArgs/Tag/Group preservation failed");
            }
            if (parsed.Attribution != "chat.example.com")
            {
                failures.Add("XML Attribution mismatch: " + parsed.Attribution);
            }
            if (parsed.Title != "WebAssistant" || parsed.Body != "Action required: Approve command?\nLine two details")
            {
                failures.Add("XML Title/Body mismatch: " + parsed.Title + " / " + parsed.Body);
            }
            if (string.IsNullOrEmpty(parsed.DedupeKey))
            {
                failures.Add("Empty DedupeKey");
            }
            Console.WriteLine("PASS: Chrome Toast XML parser (LaunchArgs/Tag/Group/Profile)");

            // 3. Prompt vs Update classification
            AppConfig cfg = AppConfig.CreateDefault();
            if (PingEngine.Classify("WebAssistant", "Approval needed to run script", cfg) != AlertCategory.Prompt)
            {
                failures.Add("Classifier failed to mark 'Approval needed' as Prompt");
            }
            if (PingEngine.Classify("Why did the build fail?", "Turn complete and summarized.", cfg) != AlertCategory.Update)
            {
                failures.Add("Classifier falsely marked bare '?' title without keyword as Prompt");
            }
            if (PingEngine.Classify("Assistant - Turn complete", "Task finished and summary is ready.", cfg) != AlertCategory.Update)
            {
                failures.Add("Classifier falsely escalated Test Update sample text to Prompt");
            }
            Console.WriteLine("PASS: Prompt vs Update classifier");

            // 4. Origin allow / mute / wildcard rules
            AppConfig filterCfg = AppConfig.CreateDefault();
            filterCfg.AllowAllChromeSites = false;
            filterCfg.AllowedOrigins.Add("chat.example.com");
            filterCfg.AllowedOrigins.Add("*.example.org");
            filterCfg.MutedOrigins.Add("noisy.example.org");
            if (!PingEngine.MatchesOriginFilter("chat.example.com", filterCfg))
            {
                failures.Add("Allowed origin chat.example.com rejected");
            }
            if (!PingEngine.MatchesOriginFilter("sub.chat.example.com", filterCfg))
            {
                failures.Add("Subdomain sub.chat.example.com rejected");
            }
            if (!PingEngine.MatchesOriginFilter("alerts.example.org", filterCfg))
            {
                failures.Add("Wildcard *.example.org failed for alerts.example.org");
            }
            if (PingEngine.MatchesOriginFilter("noisy.example.org", filterCfg))
            {
                failures.Add("Muted origin noisy.example.org was not blocked");
            }
            if (PingEngine.MatchesOriginFilter("other.site.net", filterCfg))
            {
                failures.Add("Unlisted origin other.site.net was not filtered");
            }
            filterCfg.AllowAllChromeSites = true;
            if (!PingEngine.MatchesOriginFilter("other.site.net", filterCfg) ||
                PingEngine.MatchesOriginFilter("noisy.example.org", filterCfg))
            {
                failures.Add("AllowAllChromeSites + MutedOrigins precedence failed");
            }
            Console.WriteLine("PASS: Origin allow/mute/wildcard matching");

            // 4. WAV synthesis & volume scaling
            byte[] wavFull = SoundEngine.BuildPresetWavBytes("Rise", 100, false);
            byte[] wavHalf = SoundEngine.BuildPresetWavBytes("Rise", 50, false);
            byte[] wavScaled;
            if (wavFull.Length < 100 || Encoding.ASCII.GetString(wavFull, 0, 4) != "RIFF" ||
                Encoding.ASCII.GetString(wavFull, 8, 4) != "WAVE")
            {
                failures.Add("Invalid RIFF/WAVE header on synthesized preset");
            }
            else if (!SoundEngine.TryScalePcm16Wav(wavFull, 50, out wavScaled))
            {
                failures.Add("TryScalePcm16Wav returned false on synthesized PCM WAV");
            }
            else
            {
                int peakFull = PeakPcm16(wavFull, 44);
                int peakHalf = PeakPcm16(wavHalf, 44);
                int peakScaled = PeakPcm16(wavScaled, 44);
                if (peakFull <= 0 || peakHalf >= peakFull || peakScaled >= peakFull)
                {
                    failures.Add(string.Format("Volume scaling invalid: full={0} half={1} scaled={2}",
                        peakFull, peakHalf, peakScaled));
                }
            }
            Console.WriteLine("PASS: WAV synthesis & PCM volume scaling");

            // 5. In-memory SQLite full schema + live wpndatabase.db read check
            string memDetail;
            if (!WpnSqliteReader.RunInMemoryQuerySelfTest(out memDetail))
            {
                failures.Add("In-memory SQLite self-test failed: " + memDetail);
            }
            else
            {
                Console.WriteLine("PASS: " + memDetail);
            }

            string liveErr;
            string liveDb = WpnSqliteReader.GetDefaultDbPath();
            if (!WpnSqliteReader.TestReadability(liveDb, out liveErr))
            {
                failures.Add("Live wpndatabase.db readability failed: " + liveErr);
            }
            else
            {
                Console.WriteLine("PASS: Live wpndatabase.db readable (" + WpnSqliteReader.GetSqliteVersion() + ")");
            }

            // 6. WinRT ToastNotificationManager.History COM factory & Chrome activator check (non-destructive)
            string winRtDetail;
            if (!ChromeToastBridge.VerifyWinRtHistoryAvailable(out winRtDetail))
            {
                failures.Add("WinRT ToastNotificationManager.History check failed: " + winRtDetail);
            }
            else
            {
                Console.WriteLine("PASS: " + winRtDetail);
            }

            Guid chromeClsid;
            if (!ChromeToastBridge.TryResolveChromeActivatorClsid("Chrome", out chromeClsid))
            {
                failures.Add("Chrome ToastActivator CLSID not found in registry");
            }
            else
            {
                Console.WriteLine("PASS: Chrome ToastActivator CLSID resolved (" + chromeClsid.ToString("B") + ")");
            }

            if (failures.Count > 0)
            {
                for (int i = 0; i < failures.Count; i++)
                {
                    Console.Error.WriteLine("FAIL: " + failures[i]);
                }
                return 1;
            }

            Console.WriteLine("ALL SELF-TESTS PASSED.");
            return 0;
        }

        private static int PeakPcm16(byte[] wav, int dataOffset)
        {
            int peak = 0;
            for (int i = dataOffset; i + 1 < wav.Length; i += 2)
            {
                short s = (short)(wav[i] | (wav[i + 1] << 8));
                int abs = Math.Abs((int)s);
                if (abs > peak)
                {
                    peak = abs;
                }
            }
            return peak;
        }
    }
}
