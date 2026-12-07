using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Microsoft.Win32;

namespace PingGuard
{
    [DataContract]
    public sealed class AppConfig
    {
        [DataMember(Order = 1)]
        public bool Enabled { get; set; }

        [DataMember(Order = 2)]
        public bool WatchChromePwas { get; set; }

        [DataMember(Order = 3)]
        public bool AllowAllChromeSites { get; set; }

        [DataMember(Order = 4)]
        public List<string> AllowedOrigins { get; set; }

        [DataMember(Order = 5)]
        public List<string> MutedOrigins { get; set; }

        [DataMember(Order = 6)]
        public List<string> PromptKeywords { get; set; }

        [DataMember(Order = 7)]
        public int CoalesceWindowSec { get; set; }

        [DataMember(Order = 8)]
        public bool SuppressWhenChromeFocused { get; set; }

        [DataMember(Order = 9)]
        public int ActiveIdleThresholdSec { get; set; }

        [DataMember(Order = 10)]
        public bool AutoAcknowledgeOnChromeFocus { get; set; }

        [DataMember(Order = 11)]
        public bool SoundEnabled { get; set; }

        [DataMember(Order = 12)]
        public int SoundVolumePercent { get; set; }

        [DataMember(Order = 13)]
        public string PromptSoundPreset { get; set; }

        [DataMember(Order = 14)]
        public string PromptCustomWavPath { get; set; }

        [DataMember(Order = 15)]
        public string UpdateSoundPreset { get; set; }

        [DataMember(Order = 16)]
        public string UpdateCustomWavPath { get; set; }

        [DataMember(Order = 17)]
        public string RepeatSoundPreset { get; set; }

        [DataMember(Order = 18)]
        public int PromptRepeatIntervalSec { get; set; }

        [DataMember(Order = 19)]
        public int PromptMaxRepeats { get; set; }

        [DataMember(Order = 20)]
        public int UpdateRepeatIntervalSec { get; set; }

        [DataMember(Order = 21)]
        public int UpdateMaxRepeats { get; set; }

        [DataMember(Order = 22)]
        public int DefaultSnoozeMinutes { get; set; }

        [DataMember(Order = 23)]
        public bool ShowPopupCard { get; set; }

        [DataMember(Order = 24)]
        public bool FlashChromeTaskbar { get; set; }

        [DataMember(Order = 25)]
        public string PopupCorner { get; set; }

        [DataMember(Order = 26)]
        public int PopupMaxItems { get; set; }

        [DataMember(Order = 27)]
        public bool AutoClearWindowsNotification { get; set; }

        public AppConfig()
        {
            SetDefaults();
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            SetDefaults();
        }

        private void SetDefaults()
        {
            Enabled = true;
            WatchChromePwas = true;
            AllowAllChromeSites = true;
            AllowedOrigins = new List<string>();
            MutedOrigins = new List<string>();
            PromptKeywords = new List<string>(new string[]
            {
                "approval",
                "approve",
                "permission",
                "needs input",
                "needs your",
                "waiting for",
                "action required",
                "confirm",
                "question",
                "review",
                "proceed",
                "plan ready",
                "blocked",
                "input required"
            });
            CoalesceWindowSec = 10;
            SuppressWhenChromeFocused = true;
            ActiveIdleThresholdSec = 30;
            AutoAcknowledgeOnChromeFocus = true;
            SoundEnabled = true;
            SoundVolumePercent = 55;
            PromptSoundPreset = "Rise";
            PromptCustomWavPath = string.Empty;
            UpdateSoundPreset = "SoftChime";
            UpdateCustomWavPath = string.Empty;
            RepeatSoundPreset = "GentleTap";
            PromptRepeatIntervalSec = 90;
            PromptMaxRepeats = 10;
            UpdateRepeatIntervalSec = 0;
            UpdateMaxRepeats = 3;
            DefaultSnoozeMinutes = 5;
            ShowPopupCard = true;
            FlashChromeTaskbar = true;
            PopupCorner = "BottomRight";
            PopupMaxItems = 4;
            AutoClearWindowsNotification = true;
        }

        public static AppConfig CreateDefault()
        {
            return new AppConfig();
        }

        public AppConfig Clone()
        {
            AppConfig copy = new AppConfig();
            copy.Enabled = Enabled;
            copy.WatchChromePwas = WatchChromePwas;
            copy.AllowAllChromeSites = AllowAllChromeSites;
            copy.AllowedOrigins = CloneStringList(AllowedOrigins);
            copy.MutedOrigins = CloneStringList(MutedOrigins);
            copy.PromptKeywords = CloneStringList(PromptKeywords);
            copy.CoalesceWindowSec = CoalesceWindowSec;
            copy.SuppressWhenChromeFocused = SuppressWhenChromeFocused;
            copy.ActiveIdleThresholdSec = ActiveIdleThresholdSec;
            copy.AutoAcknowledgeOnChromeFocus = AutoAcknowledgeOnChromeFocus;
            copy.SoundEnabled = SoundEnabled;
            copy.SoundVolumePercent = SoundVolumePercent;
            copy.PromptSoundPreset = PromptSoundPreset;
            copy.PromptCustomWavPath = PromptCustomWavPath;
            copy.UpdateSoundPreset = UpdateSoundPreset;
            copy.UpdateCustomWavPath = UpdateCustomWavPath;
            copy.RepeatSoundPreset = RepeatSoundPreset;
            copy.PromptRepeatIntervalSec = PromptRepeatIntervalSec;
            copy.PromptMaxRepeats = PromptMaxRepeats;
            copy.UpdateRepeatIntervalSec = UpdateRepeatIntervalSec;
            copy.UpdateMaxRepeats = UpdateMaxRepeats;
            copy.DefaultSnoozeMinutes = DefaultSnoozeMinutes;
            copy.ShowPopupCard = ShowPopupCard;
            copy.FlashChromeTaskbar = FlashChromeTaskbar;
            copy.PopupCorner = PopupCorner;
            copy.PopupMaxItems = PopupMaxItems;
            copy.AutoClearWindowsNotification = AutoClearWindowsNotification;
            return copy;
        }

        public void Normalize()
        {
            AllowedOrigins = NormalizeOriginList(AllowedOrigins);
            MutedOrigins = NormalizeOriginList(MutedOrigins);
            PromptKeywords = NormalizeKeywordList(PromptKeywords);

            CoalesceWindowSec = Clamp(CoalesceWindowSec, 0, 300);
            ActiveIdleThresholdSec = Clamp(ActiveIdleThresholdSec, 5, 600);
            SoundVolumePercent = Clamp(SoundVolumePercent, 0, 100);
            PromptRepeatIntervalSec = Clamp(PromptRepeatIntervalSec, 0, 3600);
            PromptMaxRepeats = Clamp(PromptMaxRepeats, 0, 100);
            UpdateRepeatIntervalSec = Clamp(UpdateRepeatIntervalSec, 0, 3600);
            UpdateMaxRepeats = Clamp(UpdateMaxRepeats, 0, 100);
            DefaultSnoozeMinutes = Clamp(DefaultSnoozeMinutes, 1, 120);
            PopupMaxItems = Clamp(PopupMaxItems, 1, 8);

            PromptSoundPreset = NormalizePreset(PromptSoundPreset, "Rise");
            UpdateSoundPreset = NormalizePreset(UpdateSoundPreset, "SoftChime");
            RepeatSoundPreset = NormalizePreset(RepeatSoundPreset, "GentleTap");
            PromptCustomWavPath = PromptCustomWavPath == null ? string.Empty : PromptCustomWavPath.Trim();
            UpdateCustomWavPath = UpdateCustomWavPath == null ? string.Empty : UpdateCustomWavPath.Trim();
            PopupCorner = NormalizeCorner(PopupCorner);
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min)
            {
                return min;
            }
            if (value > max)
            {
                return max;
            }
            return value;
        }

        private static string NormalizePreset(string preset, string fallback)
        {
            if (string.IsNullOrEmpty(preset))
            {
                return fallback;
            }
            string p = preset.Trim();
            if (string.Equals(p, "Rise", StringComparison.OrdinalIgnoreCase)) return "Rise";
            if (string.Equals(p, "SoftChime", StringComparison.OrdinalIgnoreCase)) return "SoftChime";
            if (string.Equals(p, "DoublePing", StringComparison.OrdinalIgnoreCase)) return "DoublePing";
            if (string.Equals(p, "GentleTap", StringComparison.OrdinalIgnoreCase)) return "GentleTap";
            if (string.Equals(p, "Custom", StringComparison.OrdinalIgnoreCase)) return "Custom";
            if (string.Equals(p, "None", StringComparison.OrdinalIgnoreCase)) return "None";
            return fallback;
        }

        private static string NormalizeCorner(string corner)
        {
            if (string.IsNullOrEmpty(corner))
            {
                return "BottomRight";
            }
            string c = corner.Trim();
            if (string.Equals(c, "BottomRight", StringComparison.OrdinalIgnoreCase)) return "BottomRight";
            if (string.Equals(c, "TopRight", StringComparison.OrdinalIgnoreCase)) return "TopRight";
            if (string.Equals(c, "BottomLeft", StringComparison.OrdinalIgnoreCase)) return "BottomLeft";
            if (string.Equals(c, "TopLeft", StringComparison.OrdinalIgnoreCase)) return "TopLeft";
            return "BottomRight";
        }

        private static List<string> CloneStringList(List<string> source)
        {
            List<string> copy = new List<string>();
            if (source != null)
            {
                for (int i = 0; i < source.Count; i++)
                {
                    if (source[i] != null)
                    {
                        copy.Add(source[i]);
                    }
                }
            }
            return copy;
        }

        public static List<string> NormalizeOriginList(List<string> source)
        {
            List<string> result = new List<string>();
            if (source == null)
            {
                return result;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < source.Count; i++)
            {
                string raw = source[i];
                if (string.IsNullOrEmpty(raw))
                {
                    continue;
                }
                string cleaned = CleanOriginEntry(raw);
                if (!string.IsNullOrEmpty(cleaned) && seen.Add(cleaned))
                {
                    result.Add(cleaned);
                }
            }
            return result;
        }

        public static string CleanOriginEntry(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return string.Empty;
            }
            string s = raw.Trim().ToLowerInvariant();
            if (s.StartsWith("https://", StringComparison.Ordinal))
            {
                s = s.Substring(8);
            }
            else if (s.StartsWith("http://", StringComparison.Ordinal))
            {
                s = s.Substring(7);
            }
            int slash = s.IndexOf('/');
            if (slash >= 0)
            {
                s = s.Substring(0, slash);
            }
            int colon = s.IndexOf(':');
            if (colon >= 0)
            {
                s = s.Substring(0, colon);
            }
            return s.Trim();
        }

        private static List<string> NormalizeKeywordList(List<string> source)
        {
            List<string> result = new List<string>();
            if (source == null)
            {
                return result;
            }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < source.Count; i++)
            {
                string raw = source[i];
                if (string.IsNullOrEmpty(raw))
                {
                    continue;
                }
                string trimmed = raw.Trim().ToLowerInvariant();
                if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed))
                {
                    result.Add(trimmed);
                }
            }
            return result;
        }
    }

    public static class ConfigStore
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "PingGuard";
        private const string ChromeNotifSettingsKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\Chrome";

        public static string GetConfigDir()
        {
            string appData = Environment.GetEnvironmentVariable("APPDATA");
            if (string.IsNullOrEmpty(appData))
            {
                appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            }
            return Path.Combine(appData, "PingGuard");
        }

        public static string GetConfigPath()
        {
            return Path.Combine(GetConfigDir(), "config.json");
        }

        public static string GetLogPath()
        {
            return Path.Combine(GetConfigDir(), "events.log");
        }

        public static AppConfig LoadOrCreate()
        {
            string path = GetConfigPath();
            if (!File.Exists(path))
            {
                AppConfig fresh = AppConfig.CreateDefault();
                Save(fresh);
                return fresh;
            }

            try
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppConfig));
                using (FileStream fs = File.OpenRead(path))
                {
                    AppConfig loaded = (AppConfig)serializer.ReadObject(fs);
                    if (loaded == null)
                    {
                        loaded = AppConfig.CreateDefault();
                    }
                    loaded.Normalize();
                    return loaded;
                }
            }
            catch
            {
                AppConfig fallback = AppConfig.CreateDefault();
                fallback.Normalize();
                return fallback;
            }
        }

        public static void Save(AppConfig config)
        {
            if (config == null)
            {
                return;
            }
            config.Normalize();

            string dir = GetConfigDir();
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string path = GetConfigPath();
            string tmpPath = path + ".tmp";

            UTF8Encoding utf8NoBom = new UTF8Encoding(false);
            string rawJson;
            using (MemoryStream ms = new MemoryStream())
            {
                using (var writer = JsonReaderWriterFactory.CreateJsonWriter(ms, utf8NoBom, true))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(AppConfig));
                    serializer.WriteObject(writer, config);
                    writer.Flush();
                }

                rawJson = utf8NoBom.GetString(ms.ToArray());
            }

            string formattedJson = FormatJson(rawJson);
            byte[] bytes = utf8NoBom.GetBytes(formattedJson);
            using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }

            if (File.Exists(path))
            {
                File.Replace(tmpPath, path, null, true);
            }
            else
            {
                File.Move(tmpPath, path);
            }
        }

        internal static string FormatJson(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder(json.Length * 2);
            int indent = 0;
            bool inString = false;
            bool escaped = false;

            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (inString)
                {
                    sb.Append(ch);
                    if (escaped)
                    {
                        escaped = false;
                    }
                    else if (ch == '\\')
                    {
                        escaped = true;
                    }
                    else if (ch == '"')
                    {
                        inString = false;
                    }
                    continue;
                }

                if (char.IsWhiteSpace(ch))
                {
                    continue;
                }

                if (ch == '"')
                {
                    inString = true;
                    sb.Append(ch);
                }
                else if (ch == '{' || ch == '[')
                {
                    sb.Append(ch);
                    char expectedClose = ch == '{' ? '}' : ']';
                    int next = i + 1;
                    while (next < json.Length && char.IsWhiteSpace(json[next]))
                    {
                        next++;
                    }
                    if (next < json.Length && json[next] == expectedClose)
                    {
                        sb.Append(expectedClose);
                        i = next;
                    }
                    else
                    {
                        indent++;
                        sb.Append(Environment.NewLine);
                        AppendIndent(sb, indent);
                    }
                }
                else if (ch == '}' || ch == ']')
                {
                    indent = Math.Max(0, indent - 1);
                    sb.Append(Environment.NewLine);
                    AppendIndent(sb, indent);
                    sb.Append(ch);
                }
                else if (ch == ',')
                {
                    sb.Append(',');
                    sb.Append(Environment.NewLine);
                    AppendIndent(sb, indent);
                }
                else if (ch == ':')
                {
                    sb.Append(": ");
                }
                else
                {
                    sb.Append(ch);
                }
            }

            sb.Append(Environment.NewLine);
            return sb.ToString();
        }

        private static void AppendIndent(StringBuilder sb, int level)
        {
            for (int i = 0; i < level; i++)
            {
                sb.Append("  ");
            }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetAutoStartEnabled(bool enable, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null)
                {
                    return;
                }
                if (enable)
                {
                    key.SetValue(RunValueName, "\"" + exePath + "\"", RegistryValueKind.String);
                }
                else
                {
                    if (key.GetValue(RunValueName) != null)
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                }
            }
        }

        public static void SilenceChromeWindowsToasts()
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(ChromeNotifSettingsKeyPath))
            {
                if (key == null)
                {
                    return;
                }
                key.SetValue("Enabled", 1, RegistryValueKind.DWord);
                key.SetValue("ShowInActionCenter", 1, RegistryValueKind.DWord);
                key.SetValue("ShowBanner", 0, RegistryValueKind.DWord);
                key.SetValue("SoundFile", string.Empty, RegistryValueKind.String);
            }
        }

        public static void RestoreChromeWindowsToasts()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ChromeNotifSettingsKeyPath, true))
            {
                if (key == null)
                {
                    return;
                }
                key.DeleteValue("ShowBanner", false);
                key.DeleteValue("SoundFile", false);
            }
        }
    }
}
