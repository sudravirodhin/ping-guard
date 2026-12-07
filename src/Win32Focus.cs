using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace PingGuard
{
    public sealed class ForegroundWindowInfo
    {
        public IntPtr Hwnd;
        public uint ProcessId;
        public string ProcessName;
        public string WindowTitle;
        public uint IdleMilliseconds;
    }

    internal sealed class ChromeWindowCandidate
    {
        public IntPtr Hwnd;
        public string Title;
        public bool IsMinimized;
        public int Score;
        public int ZIndex;
    }

    public static class Win32Focus
    {
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const int SW_RESTORE = 9;
        private const uint FLASHW_STOP = 0;
        private const uint FLASHW_TRAY = 2;
        private const uint FLASHW_TIMERNOFG = 12;

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll")]
        private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        public static uint GetIdleMilliseconds()
        {
            LASTINPUTINFO lii = new LASTINPUTINFO();
            lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref lii))
            {
                return 0;
            }
            return unchecked((uint)Environment.TickCount - lii.dwTime);
        }

        public static ForegroundWindowInfo GetForegroundWindowInfo()
        {
            ForegroundWindowInfo info = new ForegroundWindowInfo();
            info.IdleMilliseconds = GetIdleMilliseconds();
            info.ProcessName = string.Empty;
            info.WindowTitle = string.Empty;

            IntPtr hwnd = GetForegroundWindow();
            info.Hwnd = hwnd;
            if (hwnd == IntPtr.Zero)
            {
                return info;
            }

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            info.ProcessId = pid;
            if (pid != 0)
            {
                info.ProcessName = QueryProcessBaseName(pid);
            }
            info.WindowTitle = ReadWindowText(hwnd);
            return info;
        }

        public static bool IsChromeActivelyFocused(int activeIdleThresholdSec)
        {
            ForegroundWindowInfo info = GetForegroundWindowInfo();
            if (!string.Equals(info.ProcessName, "chrome", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            long thresholdMs = (long)activeIdleThresholdSec * 1000L;
            if (thresholdMs < 0)
            {
                thresholdMs = 0;
            }
            return info.IdleMilliseconds <= (uint)thresholdMs;
        }

        public static IntPtr FindBestChromeWindow(string originHost, string titleHint)
        {
            string siteLabel = DeriveSiteLabel(originHost);
            string normalizedHost = AppConfig.CleanOriginEntry(originHost);
            string normalizedHint = string.IsNullOrEmpty(titleHint) ? string.Empty : titleHint.Trim();

            List<ChromeWindowCandidate> candidates = new List<ChromeWindowCandidate>();
            int z = 0;

            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hwnd))
                {
                    return true;
                }
                int len = GetWindowTextLength(hwnd);
                if (len <= 0)
                {
                    return true;
                }

                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0)
                {
                    return true;
                }

                string procName = QueryProcessBaseName(pid);
                if (!string.Equals(procName, "chrome", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                string winTitle = ReadWindowText(hwnd);
                if (string.IsNullOrEmpty(winTitle))
                {
                    return true;
                }

                bool iconic = IsIconic(hwnd);
                int score = iconic ? 0 : 10;

                if (!string.IsNullOrEmpty(normalizedHost) &&
                    winTitle.IndexOf(normalizedHost, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    score += 100;
                }
                if (!string.IsNullOrEmpty(siteLabel) && siteLabel.Length >= 3 &&
                    winTitle.IndexOf(siteLabel, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    score += 80;
                }
                if (!string.IsNullOrEmpty(normalizedHint) && normalizedHint.Length >= 3)
                {
                    string shortHint = normalizedHint.Length > 32 ? normalizedHint.Substring(0, 32) : normalizedHint;
                    if (winTitle.IndexOf(shortHint, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        score += 40;
                    }
                }

                ChromeWindowCandidate cand = new ChromeWindowCandidate();
                cand.Hwnd = hwnd;
                cand.Title = winTitle;
                cand.IsMinimized = iconic;
                cand.Score = score;
                cand.ZIndex = z++;
                candidates.Add(cand);
                return true;
            }, IntPtr.Zero);

            if (candidates.Count == 0)
            {
                return IntPtr.Zero;
            }

            ChromeWindowCandidate best = candidates[0];
            for (int i = 1; i < candidates.Count; i++)
            {
                ChromeWindowCandidate c = candidates[i];
                if (c.Score > best.Score || (c.Score == best.Score && c.ZIndex < best.ZIndex))
                {
                    best = c;
                }
            }
            return best.Hwnd;
        }

        public static bool FocusWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
            {
                return false;
            }

            if (IsIconic(hwnd))
            {
                ShowWindow(hwnd, SW_RESTORE);
            }

            if (SetForegroundWindow(hwnd))
            {
                BringWindowToTop(hwnd);
                return true;
            }

            IntPtr fg = GetForegroundWindow();
            uint dummyPid;
            uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out dummyPid) : 0;
            uint targetThread = GetWindowThreadProcessId(hwnd, out dummyPid);
            uint currentThread = GetCurrentThreadId();

            bool attachedFg = false;
            bool attachedTarget = false;
            try
            {
                if (fgThread != 0 && fgThread != currentThread)
                {
                    attachedFg = AttachThreadInput(currentThread, fgThread, true);
                }
                if (targetThread != 0 && targetThread != currentThread && targetThread != fgThread)
                {
                    attachedTarget = AttachThreadInput(currentThread, targetThread, true);
                }

                bool ok = SetForegroundWindow(hwnd);
                BringWindowToTop(hwnd);
                return ok;
            }
            finally
            {
                if (attachedTarget)
                {
                    AttachThreadInput(currentThread, targetThread, false);
                }
                if (attachedFg)
                {
                    AttachThreadInput(currentThread, fgThread, false);
                }
            }
        }

        public static void FlashTaskbar(IntPtr hwnd, bool start)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
            {
                return;
            }
            FLASHWINFO fi = new FLASHWINFO();
            fi.cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO));
            fi.hwnd = hwnd;
            fi.dwFlags = start ? (FLASHW_TRAY | FLASHW_TIMERNOFG) : FLASHW_STOP;
            fi.uCount = 0;
            fi.dwTimeout = 0;
            FlashWindowEx(ref fi);
        }

        private static string DeriveSiteLabel(string originHost)
        {
            string host = AppConfig.CleanOriginEntry(originHost);
            if (string.IsNullOrEmpty(host))
            {
                return string.Empty;
            }
            string[] parts = host.Split('.');
            for (int i = 0; i < parts.Length; i++)
            {
                if (!string.Equals(parts[i], "www", StringComparison.OrdinalIgnoreCase) && parts[i].Length >= 3)
                {
                    return parts[i];
                }
            }
            return host;
        }

        private static string QueryProcessBaseName(uint pid)
        {
            IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero)
            {
                return string.Empty;
            }
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int cap = sb.Capacity;
                if (QueryFullProcessImageName(hProc, 0, sb, ref cap) && cap > 0)
                {
                    return Path.GetFileNameWithoutExtension(sb.ToString(0, cap));
                }
                return string.Empty;
            }
            catch
            {
                return string.Empty;
            }
            finally
            {
                CloseHandle(hProc);
            }
        }

        private static string ReadWindowText(IntPtr hwnd)
        {
            int len = GetWindowTextLength(hwnd);
            if (len <= 0)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder(len + 2);
            int copied = GetWindowText(hwnd, sb, sb.Capacity);
            return copied > 0 ? sb.ToString() : string.Empty;
        }
    }
}
