using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PingGuard
{
    public static class ChromeToastBridge
    {
        private const uint CLSCTX_LOCAL_SERVER = 0x4;
        private const uint CLSCTX_ACTIVATE_64_BIT_SERVER = 0x80000;
        private const uint ASFW_ANY = 0xFFFFFFFF;
        private const int RO_INIT_MULTITHREADED = 1;
        private const int S_OK = 0;
        private const int S_FALSE = 1;
        private const int RPC_E_CHANGED_MODE = unchecked((int)0x80010106);

        private static readonly Guid IID_INotificationActivationCallback =
            new Guid("53E31837-6600-4A81-9395-75CFFE746F94");

        private static readonly Guid IID_IToastNotificationManagerStatics2 =
            new Guid("7AB93C52-0E48-4750-BA9D-1A4113981847");

        private static readonly string[] ChromeChannelClsids = new string[]
        {
            "{A2C6CB58-C076-425C-ACB7-6D19D64428CD}", // Chrome Stable
            "{B89B137F-96AA-4AE2-98C4-6373EAA1EA4D}", // Chrome Beta
            "{F01C03EB-D431-4C83-8D7A-902771E732FA}", // Chrome Dev
            "{708860E0-F641-4611-8895-7D867DD3675B}"  // Chrome Canary
        };

        [ComImport]
        [Guid("53E31837-6600-4A81-9395-75CFFE746F94")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface INotificationActivationCallback
        {
            [PreserveSig]
            int Activate(
                [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
                [MarshalAs(UnmanagedType.LPWStr)] string invokedArgs,
                IntPtr data,
                uint count);
        }

        [ComImport]
        [Guid("7AB93C52-0E48-4750-BA9D-1A4113981847")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IToastNotificationManagerStatics2
        {
            // IInspectable slots (required under .NET 4.0)
            [PreserveSig] int GetIids(out uint iidCount, out IntPtr iids);
            [PreserveSig] int GetRuntimeClassName(out IntPtr className);
            [PreserveSig] int GetTrustLevel(out int trustLevel);

            [PreserveSig]
            int get_History(out IntPtr history);
        }

        [ComImport]
        [Guid("5CADDC63-01D3-4C97-986F-0533483FEE14")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IToastNotificationHistory
        {
            // IInspectable slots (required under .NET 4.0)
            [PreserveSig] int GetIids(out uint iidCount, out IntPtr iids);
            [PreserveSig] int GetRuntimeClassName(out IntPtr className);
            [PreserveSig] int GetTrustLevel(out int trustLevel);

            [PreserveSig] int RemoveGroup(IntPtr group);
            [PreserveSig] int RemoveGroupWithId(IntPtr group, IntPtr applicationId);
            [PreserveSig] int RemoveGroupedTagWithId(IntPtr tag, IntPtr group, IntPtr applicationId);
            [PreserveSig] int RemoveGroupedTag(IntPtr tag, IntPtr group);
            [PreserveSig] int Remove(IntPtr tag);
            [PreserveSig] int Clear();
            [PreserveSig] int ClearWithId(IntPtr applicationId);
        }

        [DllImport("combase.dll")]
        private static extern int RoInitialize(int initType);

        [DllImport("combase.dll")]
        private static extern void RoUninitialize();

        [DllImport("combase.dll")]
        private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);

        [DllImport("combase.dll")]
        private static extern int WindowsCreateString(
            [MarshalAs(UnmanagedType.LPWStr)] string sourceString,
            uint length,
            out IntPtr hstring);

        [DllImport("combase.dll")]
        private static extern int WindowsDeleteString(IntPtr hstring);

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(
            ref Guid rclsid,
            IntPtr pUnkOuter,
            uint dwClsContext,
            ref Guid riid,
            out IntPtr ppv);

        [DllImport("ole32.dll")]
        private static extern int CoAllowSetForegroundWindow(
            [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
            IntPtr lpvReserved);

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(uint dwProcessId);

        public static bool TryResolveChromeActivatorClsid(string appUserModelId, out Guid clsid)
        {
            clsid = Guid.Empty;
            if (!string.IsNullOrEmpty(appUserModelId))
            {
                if (TryReadAumidCustomActivator(RegistryHive.CurrentUser, appUserModelId, out clsid) ||
                    TryReadAumidCustomActivator(RegistryHive.LocalMachine, appUserModelId, out clsid))
                {
                    return true;
                }
            }

            for (int i = 0; i < ChromeChannelClsids.Length; i++)
            {
                string raw = ChromeChannelClsids[i];
                if (HasLocalServer32(RegistryHive.LocalMachine, raw) || HasLocalServer32(RegistryHive.CurrentUser, raw))
                {
                    clsid = new Guid(raw);
                    return true;
                }
            }
            return false;
        }

        public static string FindChromeExePath()
        {
            string keyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
            RegistryHive[] hives = new RegistryHive[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser };
            RegistryView[] views = GetRegistryViews();

            for (int h = 0; h < hives.Length; h++)
            {
                for (int v = 0; v < views.Length; v++)
                {
                    try
                    {
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hives[h], views[v]))
                        using (RegistryKey sub = baseKey.OpenSubKey(keyPath, false))
                        {
                            if (sub == null)
                            {
                                continue;
                            }
                            object val = sub.GetValue(string.Empty);
                            if (val != null)
                            {
                                string path = val.ToString().Trim().Trim('"');
                                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                                {
                                    return path;
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
            return string.Empty;
        }

        public static bool ActivateChromeNotification(string appUserModelId, string launchArgs, out string methodUsed)
        {
            methodUsed = string.Empty;
            if (string.IsNullOrEmpty(launchArgs))
            {
                return false;
            }

            string appId = string.IsNullOrEmpty(appUserModelId) ? "Chrome" : appUserModelId;
            try
            {
                AllowSetForegroundWindow(ASFW_ANY);
            }
            catch
            {
            }

            Guid clsid;
            if (TryResolveChromeActivatorClsid(appId, out clsid))
            {
                if (TryComActivate(clsid, CLSCTX_LOCAL_SERVER, appId, launchArgs))
                {
                    methodUsed = "COM";
                    return true;
                }
                if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess &&
                    TryComActivate(clsid, CLSCTX_LOCAL_SERVER | CLSCTX_ACTIVATE_64_BIT_SERVER, appId, launchArgs))
                {
                    methodUsed = "COM";
                    return true;
                }
            }

            string chromeExe = FindChromeExePath();
            if (!string.IsNullOrEmpty(chromeExe))
            {
                try
                {
                    string escaped = launchArgs.Replace("\"", "\\\"");
                    ProcessStartInfo psi = new ProcessStartInfo(chromeExe, "--notification-launch-id=\"" + escaped + "\"");
                    psi.UseShellExecute = false;
                    using (Process proc = Process.Start(psi))
                    {
                    }
                    methodUsed = "CLI";
                    return true;
                }
                catch
                {
                }
            }

            return false;
        }

        private static bool TryComActivate(Guid clsid, uint clsCtx, string appId, string launchArgs)
        {
            IntPtr ppv = IntPtr.Zero;
            object rcw = null;
            try
            {
                Guid iid = IID_INotificationActivationCallback;
                int hr = CoCreateInstance(ref clsid, IntPtr.Zero, clsCtx, ref iid, out ppv);
                if (hr >= 0 && ppv != IntPtr.Zero)
                {
                    rcw = Marshal.GetObjectForIUnknown(ppv);
                    INotificationActivationCallback cb = rcw as INotificationActivationCallback;
                    if (cb != null)
                    {
                        try
                        {
                            CoAllowSetForegroundWindow(rcw, IntPtr.Zero);
                        }
                        catch
                        {
                        }
                        hr = cb.Activate(appId, launchArgs, IntPtr.Zero, 0);
                        return hr >= 0;
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (rcw != null)
                {
                    try { Marshal.FinalReleaseComObject(rcw); } catch { }
                }
                if (ppv != IntPtr.Zero)
                {
                    try { Marshal.Release(ppv); } catch { }
                }
            }
        }

        public static bool RemoveWindowsToast(string appUserModelId, string tag, string group)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return false;
            }

            string appId = string.IsNullOrEmpty(appUserModelId) ? "Chrome" : appUserModelId;
            return WithWinRtToastHistory(delegate(IToastNotificationHistory hist)
            {
                IntPtr hTag = IntPtr.Zero;
                IntPtr hGroup = IntPtr.Zero;
                IntPtr hAppId = IntPtr.Zero;
                try
                {
                    int hr1 = CreateHString(tag, out hTag);
                    int hr2 = string.IsNullOrEmpty(group) ? S_OK : CreateHString(group, out hGroup);
                    int hr3 = CreateHString(appId, out hAppId);
                    if (hr1 < 0 || hr2 < 0 || hr3 < 0)
                    {
                        return false;
                    }
                    int hr = hist.RemoveGroupedTagWithId(hTag, hGroup, hAppId);
                    return hr >= 0;
                }
                finally
                {
                    DeleteHString(hAppId);
                    DeleteHString(hGroup);
                    DeleteHString(hTag);
                }
            });
        }

        public static bool ClearAppToasts(string appUserModelId)
        {
            string appId = string.IsNullOrEmpty(appUserModelId) ? "Chrome" : appUserModelId;
            return WithWinRtToastHistory(delegate(IToastNotificationHistory hist)
            {
                IntPtr hAppId = IntPtr.Zero;
                try
                {
                    if (CreateHString(appId, out hAppId) < 0)
                    {
                        return false;
                    }
                    int hr = hist.ClearWithId(hAppId);
                    return hr >= 0;
                }
                finally
                {
                    DeleteHString(hAppId);
                }
            });
        }

        public static bool VerifyWinRtHistoryAvailable(out string detail)
        {
            string captured = string.Empty;
            bool ok = WithWinRtToastHistory(delegate(IToastNotificationHistory hist)
            {
                if (hist == null)
                {
                    captured = "IToastNotificationHistory was null";
                    return false;
                }
                captured = "WinRT ToastNotificationManager.History available";
                return true;
            });
            detail = ok ? captured : (string.IsNullOrEmpty(captured) ? "WinRT ToastNotificationManager.History unavailable" : captured);
            return ok;
        }

        private delegate bool HistoryAction(IToastNotificationHistory history);

        private static bool WithWinRtToastHistory(HistoryAction action)
        {
            int initHr = RoInitialize(RO_INIT_MULTITHREADED);
            bool needUninit = (initHr == S_OK || initHr == S_FALSE);
            if (!needUninit && initHr != RPC_E_CHANGED_MODE && initHr < 0)
            {
                return false;
            }

            IntPtr hClass = IntPtr.Zero;
            IntPtr factoryPtr = IntPtr.Zero;
            IntPtr histPtr = IntPtr.Zero;
            object factoryObj = null;
            object histObj = null;

            try
            {
                if (CreateHString("Windows.UI.Notifications.ToastNotificationManager", out hClass) < 0)
                {
                    return false;
                }
                Guid iid = IID_IToastNotificationManagerStatics2;
                int hr = RoGetActivationFactory(hClass, ref iid, out factoryPtr);
                if (hr < 0 || factoryPtr == IntPtr.Zero)
                {
                    return false;
                }
                factoryObj = Marshal.GetObjectForIUnknown(factoryPtr);
                IToastNotificationManagerStatics2 statics2 = factoryObj as IToastNotificationManagerStatics2;
                if (statics2 == null)
                {
                    return false;
                }
                hr = statics2.get_History(out histPtr);
                if (hr < 0 || histPtr == IntPtr.Zero)
                {
                    return false;
                }
                histObj = Marshal.GetObjectForIUnknown(histPtr);
                IToastNotificationHistory history = histObj as IToastNotificationHistory;
                if (history == null)
                {
                    return false;
                }
                return action(history);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (histObj != null)
                {
                    try { Marshal.FinalReleaseComObject(histObj); } catch { }
                }
                if (histPtr != IntPtr.Zero)
                {
                    try { Marshal.Release(histPtr); } catch { }
                }
                if (factoryObj != null)
                {
                    try { Marshal.FinalReleaseComObject(factoryObj); } catch { }
                }
                if (factoryPtr != IntPtr.Zero)
                {
                    try { Marshal.Release(factoryPtr); } catch { }
                }
                DeleteHString(hClass);
                if (needUninit)
                {
                    try { RoUninitialize(); } catch { }
                }
            }
        }

        private static int CreateHString(string value, out IntPtr hstring)
        {
            if (string.IsNullOrEmpty(value))
            {
                hstring = IntPtr.Zero;
                return S_OK;
            }
            return WindowsCreateString(value, (uint)value.Length, out hstring);
        }

        private static void DeleteHString(IntPtr hstring)
        {
            if (hstring != IntPtr.Zero)
            {
                try { WindowsDeleteString(hstring); } catch { }
            }
        }

        private static RegistryView[] GetRegistryViews()
        {
            if (Environment.Is64BitOperatingSystem)
            {
                return new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };
            }
            return new RegistryView[] { RegistryView.Default };
        }

        private static bool TryReadAumidCustomActivator(RegistryHive hive, string aumid, out Guid clsid)
        {
            clsid = Guid.Empty;
            RegistryView[] views = GetRegistryViews();
            for (int v = 0; v < views.Length; v++)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, views[v]))
                    using (RegistryKey key = baseKey.OpenSubKey(@"Software\Classes\AppUserModelId\" + aumid, false))
                    {
                        if (key == null)
                        {
                            continue;
                        }
                        object val = key.GetValue("CustomActivator");
                        if (val == null)
                        {
                            continue;
                        }
                        string raw = val.ToString().Trim();
                        if (string.IsNullOrEmpty(raw))
                        {
                            continue;
                        }
                        clsid = new Guid(raw);
                        if (HasLocalServer32(RegistryHive.LocalMachine, raw) || HasLocalServer32(RegistryHive.CurrentUser, raw))
                        {
                            return true;
                        }
                    }
                }
                catch
                {
                }
            }
            return false;
        }

        private static bool HasLocalServer32(RegistryHive hive, string clsidStr)
        {
            string formatted = clsidStr.StartsWith("{", StringComparison.Ordinal) ? clsidStr : ("{" + clsidStr + "}");
            RegistryView[] views = GetRegistryViews();
            for (int v = 0; v < views.Length; v++)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, views[v]))
                    using (RegistryKey key = baseKey.OpenSubKey(@"Software\Classes\CLSID\" + formatted + @"\LocalServer32", false))
                    {
                        if (key == null)
                        {
                            continue;
                        }
                        object val = key.GetValue(string.Empty);
                        if (val != null && !string.IsNullOrEmpty(val.ToString()))
                        {
                            return true;
                        }
                    }
                }
                catch
                {
                }
            }
            return false;
        }
    }
}
