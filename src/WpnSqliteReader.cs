using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;

namespace PingGuard
{
    public sealed class WpnHandlerInfo
    {
        public long RecordId;
        public string PrimaryId;
        public string HandlerType;
    }

    public sealed class WpnNotificationRow
    {
        public long Order;
        public long Id;
        public string PrimaryId;
        public string Type;
        public long ArrivalTime;
        public long DataVersion;
        public string Tag;
        public string Group;
        public byte[] Payload;
    }

    public sealed class ParsedToast
    {
        public long Order;
        public long NotificationId;
        public string PrimaryId;
        public string OriginUrl;
        public string OriginHost;
        public string ProfileName;
        public string Attribution;
        public string Title;
        public string Body;
        public DateTime ArrivalUtc;
        public long DataVersion;
        public string DedupeKey;
        public string LaunchArgs;
        public string Tag;
        public string Group;
    }

    public static class WpnSqliteReader
    {
        private const int SQLITE_OK = 0;
        private const int SQLITE_ROW = 100;
        private const int SQLITE_DONE = 101;
        private const int SQLITE_OPEN_READONLY = 1;
        private const int SQLITE_OPEN_READWRITE = 2;
        private const int SQLITE_OPEN_CREATE = 4;

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern IntPtr sqlite3_libversion();

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr zVfs);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern int sqlite3_close(IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern int sqlite3_busy_timeout(IntPtr db, int ms);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] zSql, int nByte, out IntPtr ppStmt, IntPtr pzTail);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern int sqlite3_step(IntPtr stmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern int sqlite3_finalize(IntPtr stmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern long sqlite3_column_int64(IntPtr stmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern IntPtr sqlite3_column_blob(IntPtr stmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern int sqlite3_column_bytes(IntPtr stmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Winapi)]
        private static extern IntPtr sqlite3_errmsg(IntPtr db);

        public static string GetDefaultDbPath()
        {
            string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrEmpty(localAppData))
            {
                localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
            return Path.Combine(localAppData, @"Microsoft\Windows\Notifications\wpndatabase.db");
        }

        public static bool CheckCompatibility(out string error)
        {
            error = string.Empty;
            if (Environment.OSVersion.Version.Major < 10)
            {
                error = "PingGuard requires Windows 10 (1803+) or Windows 11 with built-in winsqlite3.dll and Windows Push Notifications.";
                return false;
            }
            string ver = GetSqliteVersion();
            if (string.IsNullOrEmpty(ver) || ver.StartsWith("unavailable", StringComparison.OrdinalIgnoreCase))
            {
                error = "Windows built-in winsqlite3.dll failed to load (" + (ver ?? "unknown") + "). PingGuard requires Windows 10 (1803+) or Windows 11.";
                return false;
            }
            return true;
        }

        public static string GetSqliteVersion()
        {
            try
            {
                IntPtr ptr = sqlite3_libversion();
                return ReadNullTerminatedUtf8(ptr);
            }
            catch (Exception ex)
            {
                return "unavailable (" + ex.Message + ")";
            }
        }

        public static bool TestReadability(string dbPath, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrEmpty(dbPath) || !File.Exists(dbPath))
            {
                error = "Database file does not exist: " + (dbPath ?? string.Empty);
                return false;
            }

            IntPtr db = IntPtr.Zero;
            IntPtr stmt = IntPtr.Zero;
            try
            {
                int rc = sqlite3_open_v2(ToUtf8Null(dbPath), out db, SQLITE_OPEN_READONLY, IntPtr.Zero);
                if (rc != SQLITE_OK || db == IntPtr.Zero)
                {
                    error = string.Format("sqlite3_open_v2 failed (rc={0}): {1}", rc, ReadDbError(db));
                    return false;
                }
                sqlite3_busy_timeout(db, 250);
                rc = sqlite3_prepare_v2(db, ToUtf8Null("SELECT COUNT(*) FROM [Notification]"), -1, out stmt, IntPtr.Zero);
                if (rc != SQLITE_OK)
                {
                    error = string.Format("sqlite3_prepare_v2 failed (rc={0}): {1}", rc, ReadDbError(db));
                    return false;
                }
                rc = sqlite3_step(stmt);
                if (rc != SQLITE_ROW && rc != SQLITE_DONE)
                {
                    error = string.Format("sqlite3_step failed (rc={0}): {1}", rc, ReadDbError(db));
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (stmt != IntPtr.Zero) sqlite3_finalize(stmt);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
        }

        public static List<WpnHandlerInfo> GetChromeHandlers(string dbPath)
        {
            List<WpnHandlerInfo> list = new List<WpnHandlerInfo>();
            if (string.IsNullOrEmpty(dbPath) || !File.Exists(dbPath))
            {
                return list;
            }

            IntPtr db = IntPtr.Zero;
            IntPtr stmt = IntPtr.Zero;
            try
            {
                int rc = sqlite3_open_v2(ToUtf8Null(dbPath), out db, SQLITE_OPEN_READONLY, IntPtr.Zero);
                if (rc != SQLITE_OK || db == IntPtr.Zero)
                {
                    return list;
                }
                sqlite3_busy_timeout(db, 250);

                string sql = "SELECT [RecordId], [PrimaryId], [HandlerType] " +
                             "FROM [NotificationHandler] " +
                             "WHERE [PrimaryId] = 'Chrome' OR [PrimaryId] LIKE 'Chrome.%' " +
                             "ORDER BY [RecordId] ASC";
                rc = sqlite3_prepare_v2(db, ToUtf8Null(sql), -1, out stmt, IntPtr.Zero);
                if (rc != SQLITE_OK)
                {
                    return list;
                }

                while (sqlite3_step(stmt) == SQLITE_ROW)
                {
                    WpnHandlerInfo info = new WpnHandlerInfo();
                    info.RecordId = sqlite3_column_int64(stmt, 0);
                    info.PrimaryId = ReadColumnUtf8(stmt, 1);
                    info.HandlerType = ReadColumnUtf8(stmt, 2);
                    list.Add(info);
                }
            }
            finally
            {
                if (stmt != IntPtr.Zero) sqlite3_finalize(stmt);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
            return list;
        }

        public static List<WpnNotificationRow> ReadChromeToasts(string dbPath, bool includePwas, out string error)
        {
            error = string.Empty;
            List<WpnNotificationRow> rows = new List<WpnNotificationRow>();
            if (string.IsNullOrEmpty(dbPath) || !File.Exists(dbPath))
            {
                error = "WPN database not found.";
                return rows;
            }

            IntPtr db = IntPtr.Zero;
            try
            {
                int rc = sqlite3_open_v2(ToUtf8Null(dbPath), out db, SQLITE_OPEN_READONLY, IntPtr.Zero);
                if (rc != SQLITE_OK || db == IntPtr.Zero)
                {
                    error = string.Format("sqlite3_open_v2 failed (rc={0}): {1}", rc, ReadDbError(db));
                    return rows;
                }
                sqlite3_busy_timeout(db, 250);
                return ReadChromeToastsFromConnection(db, includePwas, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return rows;
            }
            finally
            {
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
        }

        internal static List<WpnNotificationRow> ReadChromeToastsFromConnection(IntPtr db, bool includePwas, out string error)
        {
            error = string.Empty;
            List<WpnNotificationRow> rows = new List<WpnNotificationRow>();
            IntPtr stmt = IntPtr.Zero;
            try
            {
                string filter = includePwas
                    ? "(h.[PrimaryId] = 'Chrome' OR h.[PrimaryId] LIKE 'Chrome.%')"
                    : "h.[PrimaryId] = 'Chrome'";

                string sql =
                    "SELECT n.[Order], n.[Id], h.[PrimaryId], n.[Type], n.[ArrivalTime], " +
                    "       n.[DataVersion], n.[Tag], n.[Group], n.[Payload] " +
                    "FROM [Notification] n " +
                    "INNER JOIN [NotificationHandler] h ON n.[HandlerId] = h.[RecordId] " +
                    "WHERE n.[Type] = 'toast' AND " + filter + " " +
                    "ORDER BY n.[ArrivalTime] ASC, n.[Order] ASC";

                int rc = sqlite3_prepare_v2(db, ToUtf8Null(sql), -1, out stmt, IntPtr.Zero);
                if (rc != SQLITE_OK)
                {
                    error = string.Format("sqlite3_prepare_v2 failed (rc={0}): {1}", rc, ReadDbError(db));
                    return rows;
                }

                while (true)
                {
                    rc = sqlite3_step(stmt);
                    if (rc == SQLITE_ROW)
                    {
                        WpnNotificationRow row = new WpnNotificationRow();
                        row.Order = sqlite3_column_int64(stmt, 0);
                        row.Id = sqlite3_column_int64(stmt, 1);
                        row.PrimaryId = ReadColumnUtf8(stmt, 2);
                        row.Type = ReadColumnUtf8(stmt, 3);
                        row.ArrivalTime = sqlite3_column_int64(stmt, 4);
                        row.DataVersion = sqlite3_column_int64(stmt, 5);
                        row.Tag = ReadColumnUtf8(stmt, 6);
                        row.Group = ReadColumnUtf8(stmt, 7);
                        row.Payload = ReadColumnBlob(stmt, 8);
                        rows.Add(row);
                    }
                    else if (rc == SQLITE_DONE)
                    {
                        break;
                    }
                    else
                    {
                        error = string.Format("sqlite3_step failed (rc={0}): {1}", rc, ReadDbError(db));
                        break;
                    }
                }
            }
            finally
            {
                if (stmt != IntPtr.Zero) sqlite3_finalize(stmt);
            }
            return rows;
        }

        internal static bool RunInMemoryQuerySelfTest(out string detail)
        {
            IntPtr db = IntPtr.Zero;
            try
            {
                int rc = sqlite3_open_v2(ToUtf8Null(":memory:"), out db, SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE, IntPtr.Zero);
                if (rc != SQLITE_OK || db == IntPtr.Zero)
                {
                    detail = "open :memory: failed rc=" + rc;
                    return false;
                }

                string[] setupSql = new string[]
                {
                    "CREATE TABLE [NotificationHandler] ([RecordId] INTEGER PRIMARY KEY, [PrimaryId] TEXT NOT NULL, [HandlerType] TEXT)",
                    "CREATE TABLE [Notification] ([Order] INTEGER NOT NULL PRIMARY KEY, [Id] INTEGER NOT NULL, [HandlerId] INTEGER, [Type] TEXT NOT NULL, [Payload] BLOB, [Tag] TEXT, [Group] TEXT, [ArrivalTime] INT64, [DataVersion] INT64 DEFAULT '0')",
                    "INSERT INTO [NotificationHandler] ([RecordId], [PrimaryId], [HandlerType]) VALUES (269, 'Chrome', 'app:desktop')",
                    "INSERT INTO [NotificationHandler] ([RecordId], [PrimaryId], [HandlerType]) VALUES (270, 'Chrome._crx_testapp', 'app:desktop')",
                    "INSERT INTO [NotificationHandler] ([RecordId], [PrimaryId], [HandlerType]) VALUES (999, 'OtherApp', 'app:desktop')"
                };

                for (int i = 0; i < setupSql.Length; i++)
                {
                    string err;
                    if (!ExecuteNonQuery(db, setupSql[i], out err))
                    {
                        detail = "setup step " + i + ": " + err;
                        return false;
                    }
                }

                string sampleXml1 = "<toast launch=\"0|Default|0|https://chat.example.com/|n1\"><visual><binding template=\"ToastGeneric\"><text>WebAssistant</text><text>Approval needed for command</text><text placement=\"attribution\">via chat.example.com</text></binding></visual></toast>";
                string sampleXml2 = "<toast launch=\"https://example.org/app\"><visual><binding template=\"ToastGeneric\"><text>PWA</text><text>Build done</text></binding></visual></toast>";
                string sampleOther = "<toast><visual><binding template=\"ToastGeneric\"><text>Ignore</text></binding></visual></toast>";

                long ft = DateTime.UtcNow.ToFileTimeUtc();
                string ins1 = "INSERT INTO [Notification] ([Order], [Id], [HandlerId], [Type], [Payload], [Tag], [Group], [ArrivalTime], [DataVersion]) VALUES (1, 101, 269, 'toast', X'" + ToHex(Encoding.UTF8.GetBytes(sampleXml1)) + "', 't1', 'g1', " + ft + ", 1)";
                string ins2 = "INSERT INTO [Notification] ([Order], [Id], [HandlerId], [Type], [Payload], [Tag], [Group], [ArrivalTime], [DataVersion]) VALUES (2, 102, 270, 'toast', X'" + ToHex(Encoding.UTF8.GetBytes(sampleXml2)) + "', 't2', 'g2', " + (ft + 10) + ", 1)";
                string ins3 = "INSERT INTO [Notification] ([Order], [Id], [HandlerId], [Type], [Payload], [Tag], [Group], [ArrivalTime], [DataVersion]) VALUES (3, 103, 999, 'toast', X'" + ToHex(Encoding.UTF8.GetBytes(sampleOther)) + "', 't3', 'g3', " + (ft + 20) + ", 1)";
                string ins4 = "INSERT INTO [Notification] ([Order], [Id], [HandlerId], [Type], [Payload], [Tag], [Group], [ArrivalTime], [DataVersion]) VALUES (4, 104, 269, 'badge', X'00', '', '', " + (ft + 30) + ", 1)";

                string[] inserts = new string[] { ins1, ins2, ins3, ins4 };
                for (int i = 0; i < inserts.Length; i++)
                {
                    string err;
                    if (!ExecuteNonQuery(db, inserts[i], out err))
                    {
                        detail = "insert " + i + ": " + err;
                        return false;
                    }
                }

                string qErr;
                List<WpnNotificationRow> withPwas = ReadChromeToastsFromConnection(db, true, out qErr);
                if (!string.IsNullOrEmpty(qErr) || withPwas.Count != 2)
                {
                    detail = "withPwas expected 2 rows, got " + withPwas.Count + " err=" + qErr;
                    return false;
                }

                List<WpnNotificationRow> chromeOnly = ReadChromeToastsFromConnection(db, false, out qErr);
                if (!string.IsNullOrEmpty(qErr) || chromeOnly.Count != 1 || chromeOnly[0].Id != 101)
                {
                    detail = "chromeOnly expected 1 row (Id=101), got " + chromeOnly.Count + " err=" + qErr;
                    return false;
                }

                ParsedToast parsed = ChromeToastParser.Parse(withPwas[0]);
                if (!string.Equals(parsed.OriginHost, "chat.example.com", StringComparison.OrdinalIgnoreCase) ||
                    parsed.Title != "WebAssistant" ||
                    parsed.Body != "Approval needed for command")
                {
                    detail = "parsed mismatch: host=" + parsed.OriginHost + " title=" + parsed.Title + " body=" + parsed.Body;
                    return false;
                }

                detail = "in-memory schema + winsqlite3 query + parser verified";
                return true;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return false;
            }
            finally
            {
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
        }

        private static bool ExecuteNonQuery(IntPtr db, string sql, out string error)
        {
            error = string.Empty;
            IntPtr stmt = IntPtr.Zero;
            try
            {
                int rc = sqlite3_prepare_v2(db, ToUtf8Null(sql), -1, out stmt, IntPtr.Zero);
                if (rc != SQLITE_OK)
                {
                    error = ReadDbError(db);
                    return false;
                }
                rc = sqlite3_step(stmt);
                if (rc != SQLITE_DONE && rc != SQLITE_ROW)
                {
                    error = ReadDbError(db);
                    return false;
                }
                return true;
            }
            finally
            {
                if (stmt != IntPtr.Zero) sqlite3_finalize(stmt);
            }
        }

        private static string ToHex(byte[] data)
        {
            StringBuilder sb = new StringBuilder(data.Length * 2);
            for (int i = 0; i < data.Length; i++)
            {
                sb.Append(data[i].ToString("X2"));
            }
            return sb.ToString();
        }

        private static byte[] ToUtf8Null(string value)
        {
            if (value == null)
            {
                value = string.Empty;
            }
            byte[] utf8 = Encoding.UTF8.GetBytes(value);
            byte[] withNull = new byte[utf8.Length + 1];
            Buffer.BlockCopy(utf8, 0, withNull, 0, utf8.Length);
            withNull[utf8.Length] = 0;
            return withNull;
        }

        private static string ReadColumnUtf8(IntPtr stmt, int col)
        {
            IntPtr ptr = sqlite3_column_text(stmt, col);
            if (ptr == IntPtr.Zero)
            {
                return string.Empty;
            }
            int len = sqlite3_column_bytes(stmt, col);
            if (len <= 0)
            {
                return string.Empty;
            }
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        private static byte[] ReadColumnBlob(IntPtr stmt, int col)
        {
            IntPtr ptr = sqlite3_column_blob(stmt, col);
            int len = sqlite3_column_bytes(stmt, col);
            if (ptr == IntPtr.Zero || len <= 0)
            {
                return new byte[0];
            }
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return buf;
        }

        private static string ReadDbError(IntPtr db)
        {
            if (db == IntPtr.Zero)
            {
                return string.Empty;
            }
            return ReadNullTerminatedUtf8(sqlite3_errmsg(db));
        }

        private static string ReadNullTerminatedUtf8(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero)
            {
                return string.Empty;
            }
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0 && len < 4096)
            {
                len++;
            }
            if (len == 0)
            {
                return string.Empty;
            }
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }
    }

    public static class ChromeToastParser
    {
        public static ParsedToast Parse(WpnNotificationRow row)
        {
            ParsedToast result = new ParsedToast();
            if (row == null)
            {
                result.OriginHost = "Chrome";
                result.ArrivalUtc = DateTime.UtcNow;
                result.DedupeKey = string.Empty;
                result.LaunchArgs = string.Empty;
                result.Tag = string.Empty;
                result.Group = string.Empty;
                return result;
            }

            result.Order = row.Order;
            result.NotificationId = row.Id;
            result.PrimaryId = row.PrimaryId ?? "Chrome";
            result.DataVersion = row.DataVersion;
            result.ArrivalUtc = SafeFileTimeToUtc(row.ArrivalTime);
            result.Tag = row.Tag ?? string.Empty;
            result.Group = row.Group ?? string.Empty;
            result.LaunchArgs = string.Empty;
            result.DedupeKey = string.Format("{0}|{1}|{2}|{3}",
                row.Id,
                row.ArrivalTime,
                row.DataVersion,
                ComputeFnv1a64Hex(row.Payload));

            result.OriginUrl = string.Empty;
            result.OriginHost = string.Empty;
            result.ProfileName = string.Empty;
            result.Attribution = string.Empty;
            result.Title = string.Empty;
            result.Body = string.Empty;

            string xmlText = DecodePayloadXml(row.Payload);
            if (!string.IsNullOrEmpty(xmlText))
            {
                try
                {
                    XmlDocument doc = new XmlDocument();
                    doc.XmlResolver = null;
                    doc.LoadXml(xmlText);

                    XmlNode toastNode = doc.SelectSingleNode("/toast");
                    if (toastNode != null && toastNode.Attributes != null)
                    {
                        XmlAttribute launchAttr = toastNode.Attributes["launch"];
                        if (launchAttr != null && !string.IsNullOrEmpty(launchAttr.Value))
                        {
                            result.LaunchArgs = launchAttr.Value;
                            ParseLaunchAttribute(launchAttr.Value, result);
                        }
                    }

                    XmlNodeList textNodes = doc.GetElementsByTagName("text");
                    List<string> lines = new List<string>();
                    for (int i = 0; i < textNodes.Count; i++)
                    {
                        XmlNode node = textNodes[i];
                        string text = node.InnerText == null ? string.Empty : node.InnerText.Trim();
                        string placement = string.Empty;
                        if (node.Attributes != null && node.Attributes["placement"] != null)
                        {
                            placement = node.Attributes["placement"].Value ?? string.Empty;
                        }

                        if (string.Equals(placement, "attribution", StringComparison.OrdinalIgnoreCase))
                        {
                            if (string.IsNullOrEmpty(result.Attribution) && !string.IsNullOrEmpty(text))
                            {
                                result.Attribution = StripLeadingVia(text);
                            }
                            continue;
                        }

                        if (!string.IsNullOrEmpty(text))
                        {
                            lines.Add(text);
                        }
                    }

                    if (lines.Count > 0)
                    {
                        result.Title = lines[0];
                    }
                    if (lines.Count > 1)
                    {
                        StringBuilder bodySb = new StringBuilder();
                        for (int i = 1; i < lines.Count; i++)
                        {
                            if (i > 1)
                            {
                                bodySb.Append('\n');
                            }
                            bodySb.Append(lines[i]);
                        }
                        result.Body = bodySb.ToString();
                    }
                }
                catch
                {
                    // Ignore malformed XML gracefully; keep fallback metadata.
                }
            }

            if (string.IsNullOrEmpty(result.OriginHost) && !string.IsNullOrEmpty(result.Attribution))
            {
                result.OriginHost = ExtractHostFromText(result.Attribution);
            }
            if (string.IsNullOrEmpty(result.OriginHost))
            {
                result.OriginHost = !string.IsNullOrEmpty(result.PrimaryId) ? result.PrimaryId : "Chrome";
            }
            if (string.IsNullOrEmpty(result.Title))
            {
                result.Title = result.OriginHost;
            }

            return result;
        }

        private static string DecodePayloadXml(byte[] payload)
        {
            if (payload == null || payload.Length == 0)
            {
                return string.Empty;
            }

            int start = 0;
            if (payload.Length >= 3 && payload[0] == 0xEF && payload[1] == 0xBB && payload[2] == 0xBF)
            {
                start = 3;
            }
            int end = payload.Length;
            while (end > start && payload[end - 1] == 0)
            {
                end--;
            }
            if (end <= start)
            {
                return string.Empty;
            }
            return Encoding.UTF8.GetString(payload, start, end - start).Trim();
        }

        private static void ParseLaunchAttribute(string launch, ParsedToast target)
        {
            if (string.IsNullOrEmpty(launch))
            {
                return;
            }

            string[] pipeTokens = launch.Split('|');
            if (pipeTokens.Length >= 6 && (pipeTokens[1] == "0" || pipeTokens[1] == "1") && string.IsNullOrEmpty(target.ProfileName))
            {
                string candidateProfile = pipeTokens[2].Trim();
                if (!string.IsNullOrEmpty(candidateProfile) &&
                    !candidateProfile.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !candidateProfile.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                    candidateProfile.Length <= 64)
                {
                    target.ProfileName = candidateProfile;
                }
            }
            if (pipeTokens.Length >= 2 && string.IsNullOrEmpty(target.ProfileName))
            {
                string candidateProfile = pipeTokens[1].Trim();
                if (!string.IsNullOrEmpty(candidateProfile) &&
                    candidateProfile != "0" &&
                    candidateProfile != "1" &&
                    !candidateProfile.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !candidateProfile.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                    candidateProfile.Length <= 64)
                {
                    target.ProfileName = candidateProfile;
                }
            }

            for (int i = 0; i < pipeTokens.Length; i++)
            {
                if (TryExtractHttpUri(pipeTokens[i], target))
                {
                    return;
                }
            }

            string[] extraTokens = launch.Split(new char[] { ' ', '\t', ';', '&' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < extraTokens.Length; i++)
            {
                string tok = extraTokens[i];
                int eq = tok.IndexOf('=');
                if (eq >= 0 && eq < tok.Length - 1)
                {
                    string val = Uri.UnescapeDataString(tok.Substring(eq + 1));
                    if (TryExtractHttpUri(val, target))
                    {
                        return;
                    }
                }
                if (TryExtractHttpUri(tok, target))
                {
                    return;
                }
            }
        }

        private static bool TryExtractHttpUri(string token, ParsedToast target)
        {
            if (string.IsNullOrEmpty(token))
            {
                return false;
            }
            string candidate = token.Trim();
            if (!candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            Uri uri;
            if (Uri.TryCreate(candidate, UriKind.Absolute, out uri) && !string.IsNullOrEmpty(uri.Host))
            {
                target.OriginUrl = uri.AbsoluteUri;
                target.OriginHost = uri.Host.ToLowerInvariant();
                return true;
            }
            return false;
        }

        private static string StripLeadingVia(string text)
        {
            string s = text.Trim();
            if (s.StartsWith("via ", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(4).Trim();
            }
            return s;
        }

        private static string ExtractHostFromText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            string s = text.Trim();
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Uri u;
                if (Uri.TryCreate(s, UriKind.Absolute, out u) && !string.IsNullOrEmpty(u.Host))
                {
                    return u.Host.ToLowerInvariant();
                }
            }
            string cleaned = AppConfig.CleanOriginEntry(s);
            if (cleaned.IndexOf('.') >= 0 && cleaned.IndexOf(' ') < 0)
            {
                return cleaned;
            }
            return s;
        }

        private static DateTime SafeFileTimeToUtc(long fileTime)
        {
            if (fileTime <= 0)
            {
                return DateTime.UtcNow;
            }
            try
            {
                return DateTime.FromFileTimeUtc(fileTime);
            }
            catch
            {
                return DateTime.UtcNow;
            }
        }

        private static string ComputeFnv1a64Hex(byte[] data)
        {
            ulong hash = 14695981039346656037UL;
            if (data != null)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    hash ^= data[i];
                    hash *= 1099511628211UL;
                }
            }
            return hash.ToString("x16");
        }
    }
}
