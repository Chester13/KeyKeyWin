//
// TsfHotSwapInterop.cs
// Canonical Single Source of Truth (SSOT) for Windows 11 TSF live hot-swap,
// cross-session / AppContainer eviction signaling, and atomic Admin-ACL directory creation.
// Pure .NET Framework 4.8 BCL (mscorlib + System) so it compiles identically in:
//   - KeyKeyWin-Setup-*.exe (csc.exe)
//   - KeyKeyUninstall.exe (csc.exe)
//   - Install-KeyKeyWin.ps1 / Uninstall-KeyKeyWin.ps1 (PowerShell Add-Type -Path)
// KeyKeyWin created by Keith Li. MIT License.
//

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace KeyKeyWinNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct TF_INPUTPROCESSORPROFILE
    {
        public uint dwProfileType;
        public ushort langid;
        public Guid clsid;
        public Guid guidProfile;
        public Guid catid;
        public IntPtr hklSubstitute;
        public uint dwCaps;
        public IntPtr hkl;
        public uint dwFlags;
    }

    public sealed class TipSessionSnapshot
    {
        public int ActiveLangId;
        public bool HadHkTip;
        public bool HadTwTip;
        public bool HadGenuineTwProfile;
        public string PreferredLangTag;
        public bool ReleaseTimedOut;
    }

    public static class TsfHotSwapInterop
    {
        public const string TipClsidStr = "{B87C6A12-3D49-4B7E-9A51-7F2B4E91C101}";
        public const string TipProfileGuidStr = "{B87C6A12-3D49-4B7E-9A51-7F2B4E91C102}";
        public const string TipId = "0404:" + TipClsidStr + TipProfileGuidStr;
        public const string LegacyTipIdHk = "0C04:" + TipClsidStr + TipProfileGuidStr;
        public const string TipIdHk = LegacyTipIdHk;
        public const string TipIdTw = TipId;
        public const string MsQuickHkTipId = "0404:{531FDEBF-9B4C-4A43-A2AA-960E8FCDC732}{6024B45F-5C54-11D4-B921-0080C882687E}";
        public const string MsBopomofoTwTipId = "0404:{B115690A-EA02-48D5-A231-E3578D2FDF80}{B2F9C502-1742-11D4-9790-0080C882687E}";
        public const string EvictRuntimeEventName = @"Local\KeyKeyWin_EvictRuntimeEvent";
        public const string EvictActiveMarkerFileName = ".keykey_evict_active";

        private static readonly Regex ExperimentalRotatedClsidExactRegex = new Regex(
            @"^\{B87C6A12-3D49-4F52-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ExperimentalRotatedClsidMatchRegex = new Regex(
            @"\{B87C6A12-3D49-4F52-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Guid ClsidTfInputProcessorProfiles = new Guid("33C53A50-F456-4884-B049-85FD643ECFED");
        private static readonly Guid ClsidKeyKeyTextService = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C101");
        private static readonly Guid GuidKeyKeyProfile = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C102");
        private static readonly Guid GuidTfcatTipKeyboard = new Guid("34745C63-B2F0-4784-8B67-5E12C8701A31");

        private static bool IsExperimentalRotatedClsid(string s)
        {
            return !string.IsNullOrWhiteSpace(s) && ExperimentalRotatedClsidExactRegex.IsMatch(s.Trim());
        }

        private static bool ContainsKeyKeyOrExperimentalClsid(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            return s.IndexOf(TipClsidStr, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   ExperimentalRotatedClsidMatchRegex.IsMatch(s);
        }

        private const uint TfProfileTypeInputProcessor = 0x0001;
        private const uint TfRipFlagFreeUnusedLibraries = 0x00000001;
        private const uint TfIppmfForSession = 0x20000000;
        private const uint TfIppmfEnableProfile = 0x00000001;
        private const uint TfIppFlagEnabled = 0x00000002;
        private const uint IlotUninstall = 0x00000001;
        private const uint IlotNoApplyToCurrentSession = 0x00000020;

        [ComImport]
        [Guid("71C6E74C-0F28-11D8-A82A-00065B84435C")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITfInputProcessorProfileMgr
        {
            [PreserveSig]
            int ActivateProfile(uint dwProfileType, ushort langid, ref Guid clsid, ref Guid guidProfile, IntPtr hkl, uint dwFlags);

            [PreserveSig]
            int DeactivateProfile(uint dwProfileType, ushort langid, ref Guid clsid, ref Guid guidProfile, IntPtr hkl, uint dwFlags);

            [PreserveSig]
            int GetProfile(uint dwProfileType, ushort langid, ref Guid clsid, ref Guid guidProfile, IntPtr hkl, out TF_INPUTPROCESSORPROFILE pProfile);

            [PreserveSig]
            int EnumProfiles(ushort langid, out IntPtr ppEnum);

            [PreserveSig]
            int ReleaseInputProcessor(ref Guid rclsid, uint dwFlags);

            [PreserveSig]
            int RegisterProfile(
                ref Guid rclsid,
                ushort langid,
                ref Guid guidProfile,
                [MarshalAs(UnmanagedType.LPWStr)] string pchDesc,
                uint cchDesc,
                [MarshalAs(UnmanagedType.LPWStr)] string pchIconFile,
                uint cchFile,
                uint uIconIndex,
                IntPtr hklsubstitute,
                uint dwPreferredLayout,
                int bEnabledByDefault,
                uint dwFlags);

            [PreserveSig]
            int UnregisterProfile(ref Guid rclsid, ushort langid, ref Guid guidProfile, uint dwFlags);

            [PreserveSig]
            int GetActiveProfile(ref Guid catid, out TF_INPUTPROCESSORPROFILE pProfile);
        }

        [ComImport]
        [Guid("1F02B6C5-7842-4EE6-8A0B-9A24183A95CA")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITfInputProcessorProfiles
        {
            [PreserveSig] int Register(ref Guid rclsid);
            [PreserveSig] int Unregister(ref Guid rclsid);
            [PreserveSig] int AddLanguageProfile(ref Guid rclsid, ushort langid, ref Guid guidProfile, [MarshalAs(UnmanagedType.LPWStr)] string pchDesc, uint cchDesc, [MarshalAs(UnmanagedType.LPWStr)] string pchIconFile, uint cchFile, uint uIconIndex);
            [PreserveSig] int RemoveLanguageProfile(ref Guid rclsid, ushort langid, ref Guid guidProfile);
            [PreserveSig] int EnumInputProcessorInfo(out IntPtr ppEnum);
            [PreserveSig] int GetDefaultLanguageProfile(ushort langid, ref Guid catid, out Guid pclsid, out Guid pguidProfile);
            [PreserveSig] int SetDefaultLanguageProfile(ushort langid, ref Guid rclsid, ref Guid guidProfiles);
            [PreserveSig] int ActivateLanguageProfile(ref Guid rclsid, ushort langid, ref Guid guidProfiles);
            [PreserveSig] int GetActiveLanguageProfile(ref Guid rclsid, out ushort plangid, out Guid pguidProfile);
            [PreserveSig] int GetLanguageProfileDescription(ref Guid rclsid, ushort langid, ref Guid guidProfile, out IntPtr pbstrProfile);
            [PreserveSig] int GetCurrentLanguage(out ushort plangid);
            [PreserveSig] int ChangeCurrentLanguage(ushort langid);
            [PreserveSig] int GetLanguageList(out IntPtr ppLangId, out uint pulCount);
            [PreserveSig] int EnumLanguageProfiles(ushort langid, out IntPtr ppEnum);
            [PreserveSig] int EnableLanguageProfile(ref Guid rclsid, ushort langid, ref Guid guidProfile, int fEnable);
            [PreserveSig] int IsEnabledLanguageProfile(ref Guid rclsid, ushort langid, ref Guid guidProfile, out int pfEnable);
            [PreserveSig] int EnableLanguageProfileByDefault(ref Guid rclsid, ushort langid, ref Guid guidProfile, int fEnable);
            [PreserveSig] int SubstituteKeyboardLayout(ref Guid rclsid, ushort langid, ref Guid guidProfile, IntPtr hKL);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SECURITY_ATTRIBUTES
        {
            public int nLength;
            public IntPtr lpSecurityDescriptor;
            public int bInheritHandle;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern bool CreateDirectoryW(string lpPathName, ref SECURITY_ATTRIBUTES lpSecurityAttributes);

        [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern bool MoveFileExRename(string lpExistingFileName, string lpNewFileName, int dwFlags);

        [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern bool MoveFileExDeleteOnReboot(string lpExistingFileName, IntPtr lpNewFileName, int dwFlags);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern uint GetCurrentProcessId();

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool ProcessIdToSessionId(uint dwProcessId, out uint pSessionId);

        [DllImport("input.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool InstallLayoutOrTip(string psz, uint dwFlags);

        [DllImport("input.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool InstallLayoutOrTipUserReg(
            string pszUserReg,
            string pszSystemReg,
            string pszSoftwareReg,
            string psz,
            uint dwFlags);

        [DllImport("ole32.dll", ExactSpelling = true)]
        private static extern void CoFreeUnusedLibrariesEx(uint dwUnloadDelay, uint dwReserved);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr FindWindowExW(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        private static readonly string[] s_popupWindowClassNames = new string[]
        {
            "KeyKeyWin.TSF.FloatingBar",
            "KeyKeyWin.TSF.CandidateWindow",
            "KeyKeyWin.TSF.NotifyWindow",
            "KeyKeyWin.TSF.InputBuffer",
            "KeyKeyWin.TSF.PunctuationKeyboard",
            "KeyKeyWinSymbolWindowClass"
        };

        private static bool IsKeyKeyPopupClassName(string className)
        {
            if (string.IsNullOrEmpty(className)) return false;
            for (int i = 0; i < s_popupWindowClassNames.Length; ++i)
            {
                if (string.Equals(className, s_popupWindowClassNames[i], StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        // Cross-process async hide sweep across all desktop and higher Z-order bands (including Band 6)
        // so orphaned/zombie v1.0.4 popup windows vanish immediately on upgrade or uninstall.
        public static int DismissAllKeyKeyPopupWindows(int restrictToProcessId = 0)
        {
            int hiddenCount = 0;
            var visited = new HashSet<long>();
            try
            {
                var sb = new StringBuilder(128);
                EnumWindows((hwnd, lp) =>
                {
                    try
                    {
                        long key = hwnd.ToInt64();
                        if (!visited.Add(key)) return true;
                        sb.Length = 0;
                        int len = GetClassNameW(hwnd, sb, sb.Capacity);
                        if (len <= 0 || !IsKeyKeyPopupClassName(sb.ToString())) return true;
                        if (restrictToProcessId != 0)
                        {
                            uint pid;
                            GetWindowThreadProcessId(hwnd, out pid);
                            if (pid != (uint)restrictToProcessId) return true;
                        }
                        if (IsWindowVisible(hwnd))
                        {
                            if (ShowWindowAsync(hwnd, 0))
                            {
                                hiddenCount++;
                            }
                        }
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }

            try
            {
                for (int i = 0; i < s_popupWindowClassNames.Length; ++i)
                {
                    string cls = s_popupWindowClassNames[i];
                    IntPtr prev = IntPtr.Zero;
                    for (int guard = 0; guard < 512; ++guard)
                    {
                        IntPtr found = FindWindowExW(IntPtr.Zero, prev, cls, null);
                        if (found == IntPtr.Zero) break;
                        prev = found;
                        try
                        {
                            if (!visited.Add(found.ToInt64())) continue;
                            if (restrictToProcessId != 0)
                            {
                                uint pid;
                                GetWindowThreadProcessId(found, out pid);
                                if (pid != (uint)restrictToProcessId) continue;
                            }
                            if (IsWindowVisible(found))
                            {
                                if (ShowWindowAsync(found, 0))
                                {
                                    hiddenCount++;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            return hiddenCount;
        }

        // Non-blocking asynchronous wake for BOTH visible and hidden top-level GUI windows plus
        // HWND_MESSAGE windows (such as hidden TSF CicLoaderWndClass / MSCTFIME UI STA threads inside
        // explorer.exe and tray apps) in the current desktop session so idle message loops process
        // TSF deactivation, destroy evicted popups, and drop DllRefCount to 0 without blocking on hung apps.
        public static void WakeSessionGuiThreadsForHotSwap()
        {
            uint currentSessionId = 0;
            bool hasSession = false;
            try
            {
                hasSession = ProcessIdToSessionId(GetCurrentProcessId(), out currentSessionId);
            }
            catch { }

            var visited = new HashSet<long>();
            try
            {
                EnumWindows((hwnd, lp) =>
                {
                    try
                    {
                        if (!visited.Add(hwnd.ToInt64())) return true;
                        if (hasSession)
                        {
                            uint pid;
                            GetWindowThreadProcessId(hwnd, out pid);
                            uint winSession;
                            if (pid == 0 || !ProcessIdToSessionId(pid, out winSession) || winSession != currentSessionId)
                            {
                                return true;
                            }
                        }
                        PostMessageW(hwnd, 0x0000 /*WM_NULL*/, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }

            try
            {
                IntPtr hwndMessage = new IntPtr(-3); // HWND_MESSAGE
                IntPtr prev = IntPtr.Zero;
                for (int guard = 0; guard < 1024; ++guard)
                {
                    IntPtr found = FindWindowExW(hwndMessage, prev, null, null);
                    if (found == IntPtr.Zero) break;
                    prev = found;
                    try
                    {
                        if (!visited.Add(found.ToInt64())) continue;
                        if (hasSession)
                        {
                            uint pid;
                            GetWindowThreadProcessId(found, out pid);
                            uint winSession;
                            if (pid == 0 || !ProcessIdToSessionId(pid, out winSession) || winSession != currentSessionId)
                            {
                                continue;
                            }
                        }
                        PostMessageW(found, 0x0000 /*WM_NULL*/, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static readonly object s_tipMutationGate = new object();

        public static bool InstallLayoutOrTipSafe(string tipId, uint dwFlags)
        {
            if (string.IsNullOrWhiteSpace(tipId)) return false;
            try
            {
                lock (s_tipMutationGate)
                {
                    return InstallLayoutOrTip(tipId, dwFlags);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool InstallLayoutOrTipUserRegSafe(string userRegPath, string tipId, uint dwFlags)
        {
            if (string.IsNullOrWhiteSpace(userRegPath) || string.IsNullOrWhiteSpace(tipId)) return false;
            try
            {
                return InstallLayoutOrTipUserReg(userRegPath, "SYSTEM", "SOFTWARE", tipId, dwFlags);
            }
            catch
            {
                return false;
            }
        }

        private static void RunSta(Action action)
        {
            var t = new Thread(() =>
            {
                try { action(); } catch { }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join(5000);
        }

        public static EventWaitHandleSecurity BuildCrossSessionEvictEventSecurity()
        {
            var evSec = new EventWaitHandleSecurity();
            evSec.AddAccessRule(new EventWaitHandleAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                EventWaitHandleRights.FullControl, AccessControlType.Allow));
            evSec.AddAccessRule(new EventWaitHandleAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                EventWaitHandleRights.FullControl, AccessControlType.Allow));
            try
            {
                var curUser = WindowsIdentity.GetCurrent().User;
                if (curUser != null)
                {
                    evSec.AddAccessRule(new EventWaitHandleAccessRule(
                        curUser, EventWaitHandleRights.FullControl, AccessControlType.Allow));
                }
            }
            catch { }
            // Grant Authenticated Users FullControl so CreateEventW (EVENT_ALL_ACCESS) and
            // Over-the-Shoulder UAC callers in the same interactive session never hit ACCESS_DENIED.
            evSec.AddAccessRule(new EventWaitHandleAccessRule(
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                EventWaitHandleRights.FullControl, AccessControlType.Allow));
            evSec.AddAccessRule(new EventWaitHandleAccessRule(
                new SecurityIdentifier("S-1-15-2-1"),
                EventWaitHandleRights.Synchronize, AccessControlType.Allow));
            return evSec;
        }

        private static void BeginEvictionSignal(string userKeyKeyDir, out EventWaitHandle evictEvent, out string markerPath)
        {
            evictEvent = null;
            markerPath = null;
            try
            {
                EventWaitHandleSecurity evSec = BuildCrossSessionEvictEventSecurity();
                bool createdNew;
                evictEvent = new EventWaitHandle(
                    true, EventResetMode.ManualReset, EvictRuntimeEventName, out createdNew, evSec);
                evictEvent.Set();
            }
            catch
            {
                try
                {
                    evictEvent = EventWaitHandle.OpenExisting(
                        EvictRuntimeEventName,
                        EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize);
                    evictEvent.Set();
                }
                catch
                {
                    try
                    {
                        evictEvent = new EventWaitHandle(
                            true, EventResetMode.ManualReset, EvictRuntimeEventName);
                        evictEvent.Set();
                    }
                    catch { }
                }
            }

            // AppContainer-readable transient marker (only written if userKeyKeyDir already exists;
            // never creates %APPDATA%\KeyKey during clean-PC or -RemoveUserData uninstall).
            if (!string.IsNullOrWhiteSpace(userKeyKeyDir))
            {
                try
                {
                    if (Directory.Exists(userKeyKeyDir))
                    {
                        string candidate = Path.Combine(userKeyKeyDir, EvictActiveMarkerFileName);
                        using (var fs = new FileStream(candidate, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                        using (var sw = new StreamWriter(fs, new UTF8Encoding(false)))
                        {
                            sw.Write(DateTime.UtcNow.Ticks.ToString());
                        }
                        markerPath = candidate;
                    }
                }
                catch { }
            }
        }

        private static void EndEvictionSignal(EventWaitHandle evictEvent, string markerPath)
        {
            if (evictEvent != null)
            {
                try { evictEvent.Reset(); } catch { }
                try { evictEvent.Dispose(); } catch { }
            }
            if (!string.IsNullOrEmpty(markerPath))
            {
                try
                {
                    if (File.Exists(markerPath))
                    {
                        File.Delete(markerPath);
                    }
                }
                catch { }
            }
        }

        private static void ProbeUserProfileRegistry(TipSessionSnapshot snap)
        {
            try
            {
                using (RegistryKey upKey = Registry.CurrentUser.OpenSubKey(@"Control Panel\International\User Profile", false))
                {
                    if (upKey == null) return;
                    foreach (string subName in upKey.GetSubKeyNames())
                    {
                        bool isHk = Regex.IsMatch(subName, @"^zh-(Hant-)?(HK|MO)$", RegexOptions.IgnoreCase);
                        bool isTw = Regex.IsMatch(subName, @"^zh-(Hant-)?TW$", RegexOptions.IgnoreCase);
                        if (!isHk && !isTw) continue;
                        using (RegistryKey langSub = upKey.OpenSubKey(subName, false))
                        {
                            if (langSub == null) continue;
                            foreach (string valName in langSub.GetValueNames())
                            {
                                if (ContainsKeyKeyOrExperimentalClsid(valName))
                                {
                                    if (valName.StartsWith("0C04:", StringComparison.OrdinalIgnoreCase))
                                    {
                                        snap.HadHkTip = true;
                                    }
                                    if (valName.StartsWith("0404:", StringComparison.OrdinalIgnoreCase))
                                    {
                                        snap.HadTwTip = true;
                                    }
                                    if (isHk && !valName.StartsWith("0404:", StringComparison.OrdinalIgnoreCase))
                                    {
                                        snap.HadHkTip = true;
                                    }
                                    if (isTw)
                                    {
                                        snap.HadTwTip = true;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        public static TipSessionSnapshot SnapshotCurrentUserTipState()
        {
            var snap = new TipSessionSnapshot();
            snap.PreferredLangTag = DetectActiveTraditionalChineseLang(Registry.CurrentUser);
            snap.HadGenuineTwProfile = HasGenuineTwProfile(Registry.CurrentUser);
            ProbeUserProfileRegistry(snap);
            RunSta(() =>
            {
                object rawMgr = null;
                try
                {
                    Type comType = Type.GetTypeFromCLSID(ClsidTfInputProcessorProfiles, false);
                    if (comType == null) return;
                    rawMgr = Activator.CreateInstance(comType);
                    var profMgr = rawMgr as ITfInputProcessorProfileMgr;
                    if (profMgr == null) return;

                    Guid catKeyboard = GuidTfcatTipKeyboard;
                    TF_INPUTPROCESSORPROFILE activeProf;
                    if (profMgr.GetActiveProfile(ref catKeyboard, out activeProf) == 0 &&
                        activeProf.clsid == ClsidKeyKeyTextService)
                    {
                        int detectedLang = (activeProf.langid == 0x0404 || activeProf.langid == 0x0C04)
                            ? (int)activeProf.langid
                            : 0x0C04;
                        snap.ActiveLangId = detectedLang;
                        if (detectedLang == 0x0C04) snap.HadHkTip = true;
                        if (detectedLang == 0x0404) snap.HadTwTip = true;
                    }
                }
                catch { }
                finally
                {
                    if (rawMgr != null) { try { Marshal.ReleaseComObject(rawMgr); } catch { } }
                }
            });
            return snap;
        }

        // Safely deactivates and unloads in-process KeyKeyTSF DLLs in the interactive user's session
        // BEFORE UAC elevation (WITHOUT calling ILOT_UNINSTALL, so input.dll's process-static
        // GUID_TFCAT_TIP_KEYBOARD cache is never primed before elevated COM/CTF registration).
        public static TipSessionSnapshot PreEvictLoadedKeyKeyRuntime(string userKeyKeyDir = null)
        {
            TipSessionSnapshot snap = SnapshotCurrentUserTipState();
            EventWaitHandle evictEvent = null;
            string markerPath = null;
            try
            {
                BeginEvictionSignal(userKeyKeyDir, out evictEvent, out markerPath);
                RunSta(() =>
                {
                    object rawMgr = null;
                    try
                    {
                        Type comType = Type.GetTypeFromCLSID(ClsidTfInputProcessorProfiles, false);
                        if (comType == null) return;
                        rawMgr = Activator.CreateInstance(comType);
                        var profMgr = rawMgr as ITfInputProcessorProfileMgr;
                        if (profMgr == null) return;

                        Guid clsid = ClsidKeyKeyTextService;
                        Guid guidProfile = GuidKeyKeyProfile;
                        lock (s_tipMutationGate)
                        {
                            try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0C04, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                            try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0404, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                        }
                        DismissAllKeyKeyPopupWindows(0);
                        WakeSessionGuiThreadsForHotSwap();
                        Thread.Sleep(80);
                        lock (s_tipMutationGate)
                        {
                            try { profMgr.ReleaseInputProcessor(ref clsid, TfRipFlagFreeUnusedLibraries); } catch { }
                        }
                        try { CoFreeUnusedLibrariesEx(0, 0); } catch { }
                    }
                    catch { }
                    finally
                    {
                        if (rawMgr != null) { try { Marshal.ReleaseComObject(rawMgr); } catch { } }
                    }
                });
                DismissAllKeyKeyPopupWindows(0);
                WakeSessionGuiThreadsForHotSwap();
                Thread.Sleep(120);
            }
            finally
            {
                EndEvictionSignal(evictEvent, markerPath);
            }
            return snap;
        }

        public static void RestorePreEvictedSession(TipSessionSnapshot snap)
        {
            if (snap == null) return;
            if (snap.ActiveLangId == 0x0C04 || snap.ActiveLangId == 0x0404)
            {
                ReactivateKeyKeyTip((ushort)snap.ActiveLangId);
            }
        }

        public static TipSessionSnapshot ReleaseActiveKeyKeyTipWithSnapshot(
            string tipIdHk,
            string tipIdTw,
            string userKeyKeyDir = null,
            TipSessionSnapshot priorSnapshot = null)
        {
            var merged = new TipSessionSnapshot
            {
                ActiveLangId = priorSnapshot != null ? priorSnapshot.ActiveLangId : 0,
                HadHkTip = priorSnapshot != null && priorSnapshot.HadHkTip,
                HadTwTip = priorSnapshot != null && priorSnapshot.HadTwTip,
                HadGenuineTwProfile = (priorSnapshot != null && priorSnapshot.HadGenuineTwProfile) ||
                                      HasGenuineTwProfile(Registry.CurrentUser),
                PreferredLangTag = (priorSnapshot != null && !string.IsNullOrWhiteSpace(priorSnapshot.PreferredLangTag))
                    ? priorSnapshot.PreferredLangTag
                    : DetectActiveTraditionalChineseLang(Registry.CurrentUser)
            };
            ProbeUserProfileRegistry(merged);

            int activeLang = merged.ActiveLangId;
            EventWaitHandle evictEvent = null;
            string markerPath = null;
            try
            {
                BeginEvictionSignal(userKeyKeyDir, out evictEvent, out markerPath);

                int fallbackClaimed = 0;
                int tipHkUninstalled = 0;
                int tipTwUninstalled = 0;
                int hadHkInt = merged.HadHkTip ? 1 : 0;
                int hadTwInt = merged.HadTwTip ? 1 : 0;

                RunSta(() =>
                {
                    object rawMgr = null;
                    ITfInputProcessorProfileMgr profMgr = null;
                    try
                    {
                        try
                        {
                            Type comType = Type.GetTypeFromCLSID(ClsidTfInputProcessorProfiles, false);
                            if (comType != null)
                            {
                                rawMgr = Activator.CreateInstance(comType);
                                profMgr = rawMgr as ITfInputProcessorProfileMgr;
                            }
                        }
                        catch { }

                        if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0)
                        {
                            return;
                        }

                        Guid clsid = ClsidKeyKeyTextService;
                        Guid guidProfile = GuidKeyKeyProfile;
                        if (profMgr != null)
                        {
                            Guid catKeyboard = GuidTfcatTipKeyboard;
                            TF_INPUTPROCESSORPROFILE prof;
                            if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                            if (profMgr.GetActiveProfile(ref catKeyboard, out prof) == 0 &&
                                prof.clsid == ClsidKeyKeyTextService &&
                                Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) == 0)
                            {
                                int detectedLang = (prof.langid == 0x0404 || prof.langid == 0x0C04) ? (int)prof.langid : 0x0C04;
                                Interlocked.CompareExchange(ref activeLang, detectedLang, 0);
                                if (detectedLang == 0x0C04) Interlocked.Exchange(ref hadHkInt, 1);
                                if (detectedLang == 0x0404) Interlocked.Exchange(ref hadTwInt, 1);
                            }

                            lock (s_tipMutationGate)
                            {
                                if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                                try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0C04, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                                if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                                try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0404, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                            }
                        }

                        lock (s_tipMutationGate)
                        {
                            if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                            if (Interlocked.CompareExchange(ref tipHkUninstalled, 1, 0) == 0)
                            {
                                try { InstallLayoutOrTip(tipIdHk, IlotUninstall); } catch { }
                            }
                        }

                        lock (s_tipMutationGate)
                        {
                            if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                            if (Interlocked.CompareExchange(ref tipTwUninstalled, 1, 0) == 0)
                            {
                                try { InstallLayoutOrTip(tipIdTw, IlotUninstall); } catch { }
                            }
                        }

                        DismissAllKeyKeyPopupWindows(0);
                        WakeSessionGuiThreadsForHotSwap();
                        Thread.Sleep(80);
                        WakeSessionGuiThreadsForHotSwap();

                        if (profMgr != null)
                        {
                            lock (s_tipMutationGate)
                            {
                                if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                                try { profMgr.ReleaseInputProcessor(ref clsid, TfRipFlagFreeUnusedLibraries); } catch { }
                            }
                            try { CoFreeUnusedLibrariesEx(0, 0); } catch { }
                        }
                    }
                    catch { }
                    finally
                    {
                        if (rawMgr != null) { try { Marshal.ReleaseComObject(rawMgr); } catch { } }
                    }
                });

                // Claim fallback with a bounded 1000 ms wait on s_tipMutationGate so a hung STA uninstall
                // never stalls setup/uninstall indefinitely, while ensuring we NEVER enable 0404 if an
                // in-flight STA uninstall missed the deadline and could still complete later.
                Interlocked.Exchange(ref fallbackClaimed, 1);
                bool fallbackGateTaken = false;
                try
                {
                    Monitor.TryEnter(s_tipMutationGate, 1000, ref fallbackGateTaken);
                    if (fallbackGateTaken)
                    {
                        if (Interlocked.CompareExchange(ref tipHkUninstalled, 1, 0) == 0)
                        {
                            try { InstallLayoutOrTip(tipIdHk, IlotUninstall); } catch { }
                        }
                        if (Interlocked.CompareExchange(ref tipTwUninstalled, 1, 0) == 0)
                        {
                            try { InstallLayoutOrTip(tipIdTw, IlotUninstall); } catch { }
                        }
                    }
                    else
                    {
                        merged.ReleaseTimedOut = true;
                    }
                }
                finally
                {
                    if (fallbackGateTaken)
                    {
                        Monitor.Exit(s_tipMutationGate);
                    }
                }
                DismissAllKeyKeyPopupWindows(0);
                Thread.Sleep(120);

                merged.ActiveLangId = Interlocked.CompareExchange(ref activeLang, 0, 0);
                merged.HadHkTip = Interlocked.CompareExchange(ref hadHkInt, 0, 0) != 0;
                merged.HadTwTip = Interlocked.CompareExchange(ref hadTwInt, 0, 0) != 0;
            }
            finally
            {
                EndEvictionSignal(evictEvent, markerPath);
            }
            return merged;
        }

        public static int ReleaseActiveKeyKeyTip(string tipIdHk, string tipIdTw)
        {
            return ReleaseActiveKeyKeyTipWithSnapshot(tipIdHk, tipIdTw, null, null).ActiveLangId;
        }

        public static int ReleaseActiveKeyKeyTip(string tipIdHk, string tipIdTw, string userKeyKeyDir)
        {
            return ReleaseActiveKeyKeyTipWithSnapshot(tipIdHk, tipIdTw, userKeyKeyDir, null).ActiveLangId;
        }

        public static void FlushUninstalledTipFromLiveSession(
            string tipIdHk,
            string tipIdTw,
            string userKeyKeyDir = null)
        {
            ReleaseActiveKeyKeyTipWithSnapshot(tipIdHk, tipIdTw, userKeyKeyDir, null);
        }

        private static bool IsHkFamilyLangTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return false;
            return Regex.IsMatch(tag, @"^zh-(Hant-)?(HK|MO)$", RegexOptions.IgnoreCase) ||
                   string.Equals(tag, "zh-Hant", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTwFamilyLangTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return false;
            return Regex.IsMatch(tag, @"^zh-(Hant-)?TW$", RegexOptions.IgnoreCase);
        }

        private static bool ContainsIgnoreCase(List<string> items, string value)
        {
            foreach (string s in items)
            {
                if (string.Equals(s, value, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string DetectActiveTraditionalChineseLang(RegistryKey userHiveRoot)
        {
            try
            {
                using (RegistryKey upKey = userHiveRoot.OpenSubKey(@"Control Panel\International\User Profile", false))
                {
                    if (upKey == null) return null;
                    var langs = new List<string>();
                    object rawLangs = upKey.GetValue("Languages", null);
                    if (rawLangs is string[])
                    {
                        foreach (string s in (string[])rawLangs)
                        {
                            if (!string.IsNullOrWhiteSpace(s)) langs.Add(s);
                        }
                    }
                    else if (rawLangs is string && !string.IsNullOrWhiteSpace((string)rawLangs))
                    {
                        langs.Add((string)rawLangs);
                    }
                    string foundTw = null;
                    foreach (string l in langs)
                    {
                        if (IsHkFamilyLangTag(l)) return l;
                        if (foundTw == null && IsTwFamilyLangTag(l)) foundTw = l;
                    }
                    return foundTw;
                }
            }
            catch { }
            return null;
        }

        // One-pass cleanup of leftover experimental {B87C6A12-3D49-4F52-*} keys in a user hive.
        private static void CleanupExperimentalRotatedClsidsInUserHive(RegistryKey userHiveRoot)
        {
            if (userHiveRoot == null) return;
            string[] userCtfClsidParents = new[]
            {
                @"Software\Microsoft\CTF\TIP",
                @"Software\Microsoft\CTF\Assemblies\0x00000404\{34745C63-B2F0-4784-8B67-5E12C8701A31}",
                @"Software\Microsoft\CTF\Assemblies\0x00000c04\{34745C63-B2F0-4784-8B67-5E12C8701A31}"
            };
            for (int pi = 0; pi < userCtfClsidParents.Length; ++pi)
            {
                try
                {
                    using (RegistryKey parentKey = userHiveRoot.OpenSubKey(userCtfClsidParents[pi], true))
                    {
                        if (parentKey == null) continue;
                        foreach (string childName in parentKey.GetSubKeyNames())
                        {
                            if (IsExperimentalRotatedClsid(childName))
                            {
                                try { parentKey.DeleteSubKeyTree(childName, false); } catch { }
                            }
                        }
                    }
                }
                catch { }
            }
            try
            {
                using (RegistryKey sortKey = userHiveRoot.OpenSubKey(
                    @"Software\Microsoft\CTF\SortOrder\AssemblyItem\0x00000404\{34745C63-B2F0-4784-8B67-5E12C8701A31}", true))
                {
                    if (sortKey != null)
                    {
                        foreach (string itemSub in sortKey.GetSubKeyNames())
                        {
                            bool isExp = false;
                            using (RegistryKey itemKey = sortKey.OpenSubKey(itemSub, false))
                            {
                                if (itemKey != null)
                                {
                                    string c = itemKey.GetValue("CLSID", "") as string;
                                    isExp = IsExperimentalRotatedClsid(c);
                                }
                            }
                            if (isExp)
                            {
                                try { sortKey.DeleteSubKeyTree(itemSub, false); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        // Pure registry-hive helper for universal additive 0x0404 Traditional Chinese TIP enablement.
        // Never calls Set-WinUserLanguageList / RemoveInputsForAllLanguagesInternal() / ILOT_CLEANINSTALL,
        // preserving both Windows 11 built-in Quick (0404:{531FDEBF-...}) and modded XP Quick (0404:E0xx0404).
        // Testable hermetically on any scratch RegistryKey without touching live HKCU.
        public static void PrepareUserProfileHiveForAdditive0404(
            RegistryKey userHiveRoot,
            out bool hadLegacy0C04,
            out bool addedZhHkEntry,
            string preferredTargetSubName = null)
        {
            hadLegacy0C04 = false;
            addedZhHkEntry = false;
            if (userHiveRoot == null)
            {
                throw new ArgumentNullException("userHiveRoot");
            }

            CleanupExperimentalRotatedClsidsInUserHive(userHiveRoot);

            int? existingAddedMarker = null;
            using (RegistryKey stateKeyRead = userHiveRoot.OpenSubKey(@"Software\KeyKeyWin", false))
            {
                if (stateKeyRead != null)
                {
                    object rawMarker = stateKeyRead.GetValue("AddedZhHkLanguageEntry", null);
                    if (rawMarker != null)
                    {
                        try { existingAddedMarker = Convert.ToInt32(rawMarker); } catch { }
                    }
                }
            }

            using (RegistryKey upKey = userHiveRoot.CreateSubKey(@"Control Panel\International\User Profile"))
            {
                if (upKey == null)
                {
                    throw new IOException(@"Failed to open or create Control Panel\International\User Profile.");
                }

                string imo = upKey.GetValue("InputMethodOverride", "") as string;
                if (!string.IsNullOrWhiteSpace(imo) &&
                    ContainsKeyKeyOrExperimentalClsid(imo) &&
                    !string.Equals(imo, TipId, StringComparison.OrdinalIgnoreCase))
                {
                    if (imo.StartsWith("0C04:", StringComparison.OrdinalIgnoreCase))
                    {
                        hadLegacy0C04 = true;
                    }
                    upKey.SetValue("InputMethodOverride", TipId, RegistryValueKind.String);
                }

                var languages = new List<string>();
                object rawLangs = upKey.GetValue("Languages", null);
                if (rawLangs is string[])
                {
                    foreach (string s in (string[])rawLangs)
                    {
                        if (!string.IsNullOrWhiteSpace(s)) languages.Add(s);
                    }
                }
                else if (rawLangs is string && !string.IsNullOrWhiteSpace((string)rawLangs))
                {
                    languages.Add((string)rawLangs);
                }

                // Sweep legacy 0C04:{CLSID} and any leftover experimental 0404:{B87C6A12-3D49-4F52-*} values
                // from ALL HK/TW subkeys (primary and mirrored), preserving KeyKey's exact Win+Space slot order.
                string legacyOwnedHkSub = null;
                var migratedOrderBySub = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (string subName in upKey.GetSubKeyNames())
                {
                    bool isHk = IsHkFamilyLangTag(subName);
                    bool isTw = IsTwFamilyLangTag(subName);
                    if (!isHk && !isTw) continue;
                    using (RegistryKey langSub = upKey.OpenSubKey(subName, true))
                    {
                        if (langSub == null) continue;
                        foreach (string valName in langSub.GetValueNames())
                        {
                            if (!ContainsKeyKeyOrExperimentalClsid(valName)) continue;
                            if (string.Equals(valName, TipId, StringComparison.OrdinalIgnoreCase)) continue;

                            bool isLegacy0C04 = valName.StartsWith("0C04:", StringComparison.OrdinalIgnoreCase);
                            object rawOrd = langSub.GetValue(valName, null);
                            if (rawOrd != null)
                            {
                                try
                                {
                                    int ord = Convert.ToInt32(rawOrd);
                                    if (ord > 0)
                                    {
                                        int existingOrd;
                                        if (!migratedOrderBySub.TryGetValue(subName, out existingOrd) || ord < existingOrd)
                                        {
                                            migratedOrderBySub[subName] = ord;
                                        }
                                    }
                                }
                                catch { }
                            }
                            langSub.DeleteValue(valName, false);
                            if (isLegacy0C04)
                            {
                                hadLegacy0C04 = true;
                                if (isHk && legacyOwnedHkSub == null) legacyOwnedHkSub = subName;
                            }
                        }
                    }

                    string mirrorSubPath = @"Software\Microsoft\Windows\CurrentVersion\Control Panel\International\User Profile\" + subName;
                    try
                    {
                        using (RegistryKey mirrorSub = userHiveRoot.OpenSubKey(mirrorSubPath, true))
                        {
                            if (mirrorSub != null)
                            {
                                foreach (string valName in mirrorSub.GetValueNames())
                                {
                                    if (ContainsKeyKeyOrExperimentalClsid(valName) &&
                                        !string.Equals(valName, TipId, StringComparison.OrdinalIgnoreCase))
                                    {
                                        mirrorSub.DeleteValue(valName, false);
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }

                // Match active Traditional Chinese entries strictly from Languages (REG_MULTI_SZ) first,
                // so orphaned/unlisted empty subkeys never hijack a zh-Hant-TW user or hide a stripped Languages entry.
                string activeHkSub = null;
                string activeTwSub = null;
                foreach (string l in languages)
                {
                    if (activeHkSub == null && IsHkFamilyLangTag(l)) activeHkSub = l;
                    if (activeTwSub == null && IsTwFamilyLangTag(l)) activeTwSub = l;
                }

                string targetSubName;
                bool targetIsHkFamily;
                if (activeHkSub != null)
                {
                    targetSubName = activeHkSub;
                    targetIsHkFamily = true;
                }
                else if (!string.IsNullOrWhiteSpace(preferredTargetSubName) && IsHkFamilyLangTag(preferredTargetSubName))
                {
                    targetSubName = preferredTargetSubName;
                    targetIsHkFamily = true;
                }
                else if (activeTwSub != null)
                {
                    targetSubName = activeTwSub;
                    targetIsHkFamily = false;
                }
                else if (!string.IsNullOrWhiteSpace(preferredTargetSubName) && IsTwFamilyLangTag(preferredTargetSubName))
                {
                    targetSubName = preferredTargetSubName;
                    targetIsHkFamily = false;
                }
                else if (legacyOwnedHkSub != null)
                {
                    targetSubName = legacyOwnedHkSub;
                    targetIsHkFamily = true;
                }
                else
                {
                    targetSubName = "zh-Hant-HK";
                    targetIsHkFamily = true;
                    addedZhHkEntry = true;
                }

                if (!ContainsIgnoreCase(languages, targetSubName))
                {
                    languages.Add(targetSubName);
                    upKey.SetValue("Languages", languages.ToArray(), RegistryValueKind.MultiString);
                }

                if (!existingAddedMarker.HasValue)
                {
                    using (RegistryKey stateKeyWrite = userHiveRoot.CreateSubKey(@"Software\KeyKeyWin"))
                    {
                        if (stateKeyWrite != null)
                        {
                            stateKeyWrite.SetValue("AddedZhHkLanguageEntry", addedZhHkEntry ? 1 : 0, RegistryValueKind.DWord);
                        }
                    }
                }

                using (RegistryKey targetSub = upKey.CreateSubKey(targetSubName))
                {
                    if (targetSub != null)
                    {
                        if (targetIsHkFamily)
                        {
                            bool hasOther0C04Tip = false;
                            foreach (string valName in targetSub.GetValueNames())
                            {
                                if (valName.StartsWith("0C04:", StringComparison.OrdinalIgnoreCase))
                                {
                                    hasOther0C04Tip = true;
                                    break;
                                }
                            }
                            if (!hasOther0C04Tip)
                            {
                                targetSub.SetValue("TransientLangId", 0x0404, RegistryValueKind.DWord);
                            }
                            if (targetSub.GetValue("CachedLanguageName", null) == null &&
                                Regex.IsMatch(targetSubName, @"^zh-(Hant-)?HK$", RegexOptions.IgnoreCase))
                            {
                                targetSub.SetValue("CachedLanguageName", "@Winlangdb.dll,-1566", RegistryValueKind.String);
                            }
                        }

                        // Preserve existing TIP order if already present or migrated from a prior entry;
                        // otherwise append at maxOrder + 1 so MS Quick (=1) and XP Quick (=2) keep their exact positions.
                        int desiredOrder = 0;
                        object existingTipVal = targetSub.GetValue(TipId, null);
                        if (existingTipVal != null)
                        {
                            try
                            {
                                int parsed = Convert.ToInt32(existingTipVal);
                                if (parsed > 0) desiredOrder = parsed;
                            }
                            catch { }
                        }
                        if (desiredOrder <= 0)
                        {
                            int migratedOrd;
                            if (migratedOrderBySub.TryGetValue(targetSubName, out migratedOrd) && migratedOrd > 0)
                            {
                                desiredOrder = migratedOrd;
                            }
                        }
                        if (desiredOrder <= 0)
                        {
                            int maxOrder = 0;
                            foreach (string valName in targetSub.GetValueNames())
                            {
                                if (!Regex.IsMatch(valName, @"^[0-9A-Fa-f]{4}:")) continue;
                                if (string.Equals(valName, TipId, StringComparison.OrdinalIgnoreCase)) continue;
                                object rawOrd = targetSub.GetValue(valName, null);
                                if (rawOrd != null)
                                {
                                    try
                                    {
                                        int ord = Convert.ToInt32(rawOrd);
                                        if (ord > maxOrder) maxOrder = ord;
                                    }
                                    catch { }
                                }
                            }
                            desiredOrder = maxOrder + 1;
                        }
                        targetSub.SetValue(TipId, desiredOrder, RegistryValueKind.DWord);
                    }
                }
            }
        }

        public static bool IsFixedReadyNtfsRoot(string pathRoot)
        {
            if (string.IsNullOrWhiteSpace(pathRoot)) return false;
            try
            {
                var di = new DriveInfo(pathRoot);
                return di.IsReady &&
                       di.DriveType == DriveType.Fixed &&
                       string.Equals(di.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsCurrentProcessElevatedAdminOrSystem()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
            {
                if (id == null) return false;
                var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                if (id.User != null && id.User.Equals(system)) return true;
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        private static bool IsTrustedElevatedOrAdminOwnerSid(SecurityIdentifier ownerSid)
        {
            if (ownerSid == null) return false;
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            if (ownerSid.Equals(admins) || ownerSid.Equals(system)) return true;
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
            {
                if (id == null) return false;
                bool isElevated = (id.User != null && id.User.Equals(system)) ||
                                  new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                if (!isElevated) return false;
                return (id.User != null && ownerSid.Equals(id.User)) ||
                       (id.Owner != null && ownerSid.Equals(id.Owner));
            }
        }

        // Pure DirectorySecurity validator: requires owner in Builtin\Administrators or NT AUTHORITY\SYSTEM,
        // inheritance-protected DACL permitting exclusively those two principals (Allow-only), and
        // non-InheritOnly FullControl on the directory itself for both principals.
        public static bool IsStrictlyAdminAndSystemOwnedAndProtectedSecurity(DirectorySecurity acl, out string rejectionReason)
        {
            rejectionReason = null;
            if (acl == null)
            {
                rejectionReason = "Directory security descriptor is null.";
                return false;
            }
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var ownerSid = acl.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if (ownerSid == null || (!ownerSid.Equals(admins) && !ownerSid.Equals(system)))
            {
                rejectionReason = "Owner (" + (ownerSid != null ? ownerSid.Value : "null") + ") is neither Administrators nor SYSTEM.";
                return false;
            }
            if (!acl.AreAccessRulesProtected)
            {
                rejectionReason = "Directory DACL is not inheritance-protected.";
                return false;
            }
            AuthorizationRuleCollection rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier));
            bool hasAdminFull = false;
            bool hasSystemFull = false;
            foreach (AuthorizationRule rawRule in rules)
            {
                var rule = rawRule as FileSystemAccessRule;
                var sid = rawRule != null ? (rawRule.IdentityReference as SecurityIdentifier) : null;
                if (rule == null || sid == null ||
                    rule.AccessControlType != AccessControlType.Allow ||
                    (!sid.Equals(admins) && !sid.Equals(system)))
                {
                    rejectionReason = "Directory DACL permits or denies an unexpected principal or rule.";
                    return false;
                }
                bool appliesToThisDirectory = (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0;
                if (appliesToThisDirectory &&
                    (rule.FileSystemRights & FileSystemRights.FullControl) == FileSystemRights.FullControl)
                {
                    if (sid.Equals(admins)) hasAdminFull = true;
                    if (sid.Equals(system)) hasSystemFull = true;
                }
            }
            if (!hasAdminFull || !hasSystemFull)
            {
                rejectionReason = "Directory DACL is missing required Administrators/SYSTEM FullControl entries.";
                return false;
            }
            return true;
        }

        // Verifies that dirPath is a non-reparse directory owned by Builtin\Administrators or
        // NT AUTHORITY\SYSTEM with an inheritance-protected DACL granting access exclusively to
        // those two principals (each with non-InheritOnly FullControl). Avoids path-based SetAccessControl (CWE-282 / CWE-367).
        public static bool IsStrictlyAdminAndSystemOwnedAndProtected(string dirPath, out string rejectionReason)
        {
            rejectionReason = null;
            try
            {
                if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath))
                {
                    rejectionReason = "Directory does not exist.";
                    return false;
                }
                FileAttributes attrs = File.GetAttributes(dirPath);
                if ((attrs & FileAttributes.Directory) == 0 || (attrs & FileAttributes.ReparsePoint) != 0)
                {
                    rejectionReason = "Target is not a non-reparse directory.";
                    return false;
                }
                DirectorySecurity acl = Directory.GetAccessControl(
                    dirPath,
                    AccessControlSections.Owner | AccessControlSections.Access);
                if (!IsStrictlyAdminAndSystemOwnedAndProtectedSecurity(acl, out rejectionReason))
                {
                    return false;
                }
                if ((File.GetAttributes(dirPath) & FileAttributes.ReparsePoint) != 0)
                {
                    rejectionReason = "Target resolved to a reparse point.";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                rejectionReason = ex.Message;
                return false;
            }
        }

        private static void TryDeleteEmptyNonReparseDirectory(string dirPath)
        {
            try
            {
                if (Directory.Exists(dirPath) &&
                    (File.GetAttributes(dirPath) & FileAttributes.ReparsePoint) == 0 &&
                    Directory.GetFileSystemEntries(dirPath).Length == 0)
                {
                    Directory.Delete(dirPath, false);
                }
            }
            catch { }
        }

        private static void SweepChildQuarantineDirectories(string fullBase, string normExclude, bool requireAdminOwner)
        {
            foreach (string childDir in Directory.GetDirectories(fullBase, "KeyKeyWin-PendingDelete-*", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    string candFull = Path.GetFullPath(childDir).TrimEnd('\\', '/');
                    if (!string.IsNullOrEmpty(normExclude) &&
                        string.Equals(candFull, normExclude, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    FileAttributes childAttrs = File.GetAttributes(candFull);
                    if ((childAttrs & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    {
                        continue;
                    }
                    if (requireAdminOwner)
                    {
                        string childReason;
                        if (!IsStrictlyAdminAndSystemOwnedAndProtected(candFull, out childReason))
                        {
                            continue;
                        }
                    }
                    foreach (string filePath in Directory.GetFiles(candFull, "*", SearchOption.TopDirectoryOnly))
                    {
                        try
                        {
                            if ((File.GetAttributes(filePath) & FileAttributes.ReparsePoint) != 0)
                            {
                                continue;
                            }
                            try { File.SetAttributes(filePath, FileAttributes.Normal); } catch { }
                            File.Delete(filePath);
                        }
                        catch { }
                    }
                    TryDeleteEmptyNonReparseDirectory(candFull);
                }
                catch { }
            }
        }

        private static bool IsMissingDirectoryRetryable(string fullBase, IOException ex)
        {
            return !Directory.Exists(fullBase) ||
                   (ex != null && ex.Message != null && ex.Message.IndexOf("(Win32 3)", StringComparison.Ordinal) >= 0);
        }

        private static void CreateOrAcceptTrustedDedicatedContainer(string fullBase)
        {
            bool created = false;
            try
            {
                CreateAdminOnlyDirectory(fullBase);
                created = true;
            }
            catch (IOException)
            {
                if (!Directory.Exists(fullBase))
                {
                    throw;
                }
            }
            string reason;
            if (IsStrictlyAdminAndSystemOwnedAndProtected(fullBase, out reason))
            {
                return;
            }
            if (!Directory.Exists(fullBase))
            {
                throw new DirectoryNotFoundException("Dedicated quarantine base '" + fullBase + "' disappeared during validation.");
            }
            if (created)
            {
                TryDeleteEmptyNonReparseDirectory(fullBase);
            }
            throw new UnauthorizedAccessException("Refusing dedicated quarantine base '" + fullBase + "': " + reason);
        }

        // Creates (atomically via CreateDirectoryW) or validates an existing dedicated
        // KeyKeyWin-PendingDelete container, rejecting reparse points and any directory not
        // strictly owned by and locked to Builtin\Administrators or NT AUTHORITY\SYSTEM (CWE-282 / CWE-367).
        // Safely upgrades an empty, non-reparse, trusted-admin-owned legacy (<= 1.0.8) inherited-ACL container
        // by deleting it and atomically recreating it via CreateDirectoryW (never path-based SetAccessControl).
        public static void EnsureTrustedDedicatedQuarantineContainer(string qBase)
        {
            if (string.IsNullOrWhiteSpace(qBase))
            {
                throw new ArgumentException("Quarantine base path must not be empty.", "qBase");
            }
            string fullBase = Path.GetFullPath(qBase);
            if (File.Exists(fullBase))
            {
                throw new IOException("Refusing dedicated quarantine base '" + fullBase + "' because a file exists at that path.");
            }
            if (!Directory.Exists(fullBase))
            {
                CreateOrAcceptTrustedDedicatedContainer(fullBase);
                return;
            }
            string reason;
            if (IsStrictlyAdminAndSystemOwnedAndProtected(fullBase, out reason))
            {
                return;
            }
            if (!Directory.Exists(fullBase))
            {
                throw new DirectoryNotFoundException("Dedicated quarantine base '" + fullBase + "' disappeared during validation.");
            }
            FileAttributes legacyAttrs = File.GetAttributes(fullBase);
            if ((legacyAttrs & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory)
            {
                SecurityIdentifier legacyOwner = null;
                try
                {
                    DirectorySecurity ownerAcl = Directory.GetAccessControl(fullBase, AccessControlSections.Owner);
                    legacyOwner = ownerAcl.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
                }
                catch
                {
                    if (!Directory.Exists(fullBase))
                    {
                        throw new DirectoryNotFoundException("Dedicated quarantine base '" + fullBase + "' disappeared while inspecting owner.");
                    }
                }
                if (IsTrustedElevatedOrAdminOwnerSid(legacyOwner))
                {
                    try
                    {
                        SweepChildQuarantineDirectories(fullBase, "", true);
                        if ((File.GetAttributes(fullBase) & FileAttributes.ReparsePoint) == 0 &&
                            Directory.GetFileSystemEntries(fullBase).Length == 0)
                        {
                            Directory.Delete(fullBase, false);
                            CreateOrAcceptTrustedDedicatedContainer(fullBase);
                            return;
                        }
                    }
                    catch (UnauthorizedAccessException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        if (!Directory.Exists(fullBase))
                        {
                            if (ex is DirectoryNotFoundException)
                            {
                                throw;
                            }
                            throw new DirectoryNotFoundException("Dedicated quarantine base '" + fullBase + "' disappeared during legacy container upgrade.", ex);
                        }
                        string postReason;
                        if (IsStrictlyAdminAndSystemOwnedAndProtected(fullBase, out postReason))
                        {
                            return;
                        }
                        reason = postReason + " (legacy upgrade failed: " + ex.Message + ")";
                    }
                }
            }
            throw new UnauthorizedAccessException("Refusing dedicated quarantine base '" + fullBase + "': " + reason);
        }

        // Canonical SSOT for creating a KeyKeyWin-PendingDelete-* child directory under baseDir.
        // Retries up to 3 times if a concurrent sweep or detached cleanup worker deletes an empty
        // dedicated container before child creation, then re-verifies baseDir while pinned non-empty.
        public static string CreateProtectedQuarantineChildDirectory(string baseDir, bool applyAdminOnlyAcl = true)
        {
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                throw new ArgumentException("Quarantine base path must not be empty.", "baseDir");
            }
            string fullBase = Path.GetFullPath(baseDir);
            string baseLeaf = Path.GetFileName(fullBase.TrimEnd('\\', '/'));
            bool isDedicatedContainer = string.Equals(baseLeaf, "KeyKeyWin-PendingDelete", StringComparison.OrdinalIgnoreCase);

            for (int attempt = 0; attempt < 3; ++attempt)
            {
                try
                {
                    if (applyAdminOnlyAcl && isDedicatedContainer)
                    {
                        EnsureTrustedDedicatedQuarantineContainer(fullBase);
                    }
                    else
                    {
                        if (File.Exists(fullBase))
                        {
                            throw new IOException("Refusing quarantine base directory '" + fullBase + "' because a non-directory entry exists there.");
                        }
                        if (!Directory.Exists(fullBase))
                        {
                            Directory.CreateDirectory(fullBase);
                        }
                        FileAttributes baseAttrs = File.GetAttributes(fullBase);
                        if ((baseAttrs & FileAttributes.Directory) == 0)
                        {
                            throw new IOException("Refusing quarantine base directory '" + fullBase + "' because a non-directory entry exists there.");
                        }
                        if ((baseAttrs & FileAttributes.ReparsePoint) != 0)
                        {
                            throw new IOException("Refusing quarantine base directory '" + fullBase + "' because it is a reparse point.");
                        }
                    }
                }
                catch (IOException ex)
                {
                    if (attempt < 2 && IsMissingDirectoryRetryable(fullBase, ex))
                    {
                        continue;
                    }
                    throw;
                }

                string qDir = Path.Combine(fullBase, "KeyKeyWin-PendingDelete-" + Guid.NewGuid().ToString("N"));
                try
                {
                    if (applyAdminOnlyAcl)
                    {
                        CreateAdminOnlyDirectory(qDir);
                    }
                    else
                    {
                        Directory.CreateDirectory(qDir);
                        if ((File.GetAttributes(qDir) & FileAttributes.ReparsePoint) != 0)
                        {
                            throw new IOException("Newly created quarantine directory is unexpectedly a reparse point: " + qDir);
                        }
                    }
                }
                catch (IOException ex)
                {
                    if (attempt < 2 && IsMissingDirectoryRetryable(fullBase, ex))
                    {
                        continue;
                    }
                    throw;
                }

                try
                {
                    if ((File.GetAttributes(fullBase) & FileAttributes.ReparsePoint) != 0)
                    {
                        TryDeleteEmptyNonReparseDirectory(qDir);
                        throw new UnauthorizedAccessException("Refusing quarantine base directory '" + fullBase + "' because it resolved to a reparse point.");
                    }
                    if (applyAdminOnlyAcl && isDedicatedContainer)
                    {
                        string pinnedReason;
                        if (!IsStrictlyAdminAndSystemOwnedAndProtected(fullBase, out pinnedReason))
                        {
                            TryDeleteEmptyNonReparseDirectory(qDir);
                            if (!Directory.Exists(fullBase))
                            {
                                if (attempt < 2)
                                {
                                    continue;
                                }
                                throw new DirectoryNotFoundException("Dedicated quarantine base '" + fullBase + "' disappeared during post-pin verification.");
                            }
                            throw new UnauthorizedAccessException("Refusing dedicated quarantine base '" + fullBase + "': " + pinnedReason);
                        }
                    }
                }
                catch (IOException ex)
                {
                    TryDeleteEmptyNonReparseDirectory(qDir);
                    if (attempt < 2 && IsMissingDirectoryRetryable(fullBase, ex))
                    {
                        continue;
                    }
                    throw;
                }
                return qDir;
            }

            throw new IOException("Failed to create quarantine child directory under '" + fullBase + "' after retries.");
        }

        // Non-recursive, junction-safe stale KeyKeyWin-PendingDelete-* sweep shared by install and uninstall scripts.
        // When requireAdminOwner is true, validates strict Administrators/SYSTEM ownership and protected DACL on
        // dedicated KeyKeyWin-PendingDelete containers (not shared %SystemRoot%\Temp) and every child before deleting.
        public static void SweepStaleQuarantineDirectories(string baseDir, string excludeDir = null, bool requireAdminOwner = true)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(baseDir))
                {
                    string sysRoot = Environment.GetEnvironmentVariable("SystemRoot");
                    if (string.IsNullOrWhiteSpace(sysRoot)) sysRoot = @"C:\Windows";
                    baseDir = Path.Combine(sysRoot, "Temp");
                }
                string fullBase = Path.GetFullPath(baseDir);
                if (!Directory.Exists(fullBase) || File.Exists(fullBase))
                {
                    return;
                }
                FileAttributes baseAttrs = File.GetAttributes(fullBase);
                if ((baseAttrs & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                {
                    return;
                }
                string baseLeaf = Path.GetFileName(fullBase.TrimEnd('\\', '/'));
                bool isDedicatedContainer = string.Equals(baseLeaf, "KeyKeyWin-PendingDelete", StringComparison.OrdinalIgnoreCase);
                if (requireAdminOwner && isDedicatedContainer)
                {
                    string baseReason;
                    if (!IsStrictlyAdminAndSystemOwnedAndProtected(fullBase, out baseReason))
                    {
                        return;
                    }
                }
                string normExclude = string.IsNullOrWhiteSpace(excludeDir)
                    ? ""
                    : Path.GetFullPath(excludeDir).TrimEnd('\\', '/');

                SweepChildQuarantineDirectories(fullBase, normExclude, requireAdminOwner);

                if (isDedicatedContainer)
                {
                    string outerReason;
                    if (!requireAdminOwner || IsStrictlyAdminAndSystemOwnedAndProtected(fullBase, out outerReason))
                    {
                        TryDeleteEmptyNonReparseDirectory(fullBase);
                    }
                }
            }
            catch { }
        }

        // Atomically retires a locked/memory-mapped file onto the same NTFS volume into an admin-only
        // %SystemRoot%\Temp\KeyKeyWin-PendingDelete-* (or <DriveRoot>\KeyKeyWin-PendingDelete on other
        // ready fixed NTFS volumes) quarantine folder and schedules reboot deletion,
        // preventing in-place Copy-Item overwrites of mapped files (such as top-level KeyKeyLexicon.klm).
        public static bool TryRetireLockedFileOnVolume(string filePath)
        {
            return TryRetireLockedFileOnVolume(filePath, null, true, false);
        }

        public static bool TryRetireLockedFileOnVolume(
            string filePath,
            string overrideCrossDriveBaseForTest,
            bool applyAdminOnlyAcl,
            bool skipRebootScheduleForTest)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return true;
            }
            try
            {
                string fullPath = Path.GetFullPath(filePath);
                string qBase;
                bool isDedicatedCrossDriveBase;
                if (!string.IsNullOrWhiteSpace(overrideCrossDriveBaseForTest))
                {
                    qBase = Path.GetFullPath(overrideCrossDriveBaseForTest);
                    isDedicatedCrossDriveBase = true;
                }
                else
                {
                    string sysRoot = Environment.GetEnvironmentVariable("SystemRoot");
                    if (string.IsNullOrWhiteSpace(sysRoot)) sysRoot = @"C:\Windows";
                    qBase = Path.Combine(sysRoot, "Temp");
                    string fileRoot = Path.GetPathRoot(fullPath);
                    string baseRoot = Path.GetPathRoot(qBase);
                    if (string.IsNullOrWhiteSpace(fileRoot))
                    {
                        return false;
                    }
                    isDedicatedCrossDriveBase = !string.Equals(fileRoot, baseRoot, StringComparison.OrdinalIgnoreCase);
                    if (isDedicatedCrossDriveBase)
                    {
                        if (!IsFixedReadyNtfsRoot(fileRoot))
                        {
                            return false;
                        }
                        // Same-volume fallback under file's own root when installed on a non-system ready fixed NTFS drive
                        qBase = Path.Combine(fileRoot, "KeyKeyWin-PendingDelete");
                    }
                }

                string qDir;
                bool retiredIntoDedicatedBase = isDedicatedCrossDriveBase;
                try
                {
                    qDir = CreateProtectedQuarantineChildDirectory(qBase, applyAdminOnlyAcl);
                }
                catch (Exception ex)
                {
                    if (!isDedicatedCrossDriveBase || !(ex is UnauthorizedAccessException || ex is IOException))
                    {
                        throw;
                    }
                    string parentDir = Path.GetDirectoryName(fullPath);
                    if (string.IsNullOrWhiteSpace(parentDir) || !Directory.Exists(parentDir) ||
                        (File.GetAttributes(parentDir) & FileAttributes.ReparsePoint) != 0)
                    {
                        throw;
                    }
                    retiredIntoDedicatedBase = false;
                    qBase = parentDir;
                    string fallbackQDir = Path.Combine(parentDir, "KeyKeyWin-PendingDelete-" + Guid.NewGuid().ToString("N"));
                    if (applyAdminOnlyAcl)
                    {
                        CreateAdminOnlyDirectory(fallbackQDir);
                    }
                    else
                    {
                        Directory.CreateDirectory(fallbackQDir);
                        if ((File.GetAttributes(fallbackQDir) & FileAttributes.ReparsePoint) != 0)
                        {
                            throw new IOException("Newly created fallback quarantine directory is unexpectedly a reparse point: " + fallbackQDir);
                        }
                    }
                    qDir = fallbackQDir;
                }

                string destPath = Path.Combine(qDir, "locked-" + Path.GetFileName(fullPath) + ".pending");
                try { File.SetAttributes(fullPath, FileAttributes.Normal); } catch { }
                if (MoveFileExRename(fullPath, destPath, 0x1 /*MOVEFILE_REPLACE_EXISTING*/))
                {
                    if (!skipRebootScheduleForTest)
                    {
                        MoveFileExDeleteOnReboot(destPath, IntPtr.Zero, 0x4 /*MOVEFILE_DELAY_UNTIL_REBOOT*/);
                        MoveFileExDeleteOnReboot(qDir, IntPtr.Zero, 0x4 /*MOVEFILE_DELAY_UNTIL_REBOOT*/);
                        if (retiredIntoDedicatedBase)
                        {
                            MoveFileExDeleteOnReboot(qBase, IntPtr.Zero, 0x4 /*MOVEFILE_DELAY_UNTIL_REBOOT*/);
                        }
                    }
                    return true;
                }
                TryDeleteEmptyNonReparseDirectory(qDir);
                if (retiredIntoDedicatedBase)
                {
                    string outerReason;
                    if (!applyAdminOnlyAcl || IsStrictlyAdminAndSystemOwnedAndProtected(qBase, out outerReason))
                    {
                        TryDeleteEmptyNonReparseDirectory(qBase);
                    }
                }
            }
            catch { }
            return !File.Exists(filePath);
        }

        private static bool HasNonKeyKeyTipValues(RegistryKey subKey)
        {
            if (subKey == null) return false;
            foreach (string valName in subKey.GetValueNames())
            {
                if (!Regex.IsMatch(valName, @"^[0-9A-Fa-f]{4}:")) continue;
                if (ContainsKeyKeyOrExperimentalClsid(valName)) continue;
                return true;
            }
            return false;
        }

        // Captures whether a genuine Taiwan profile existed BEFORE any TIP teardown (either having
        // non-KeyKey TIPs in primary/mirror subkeys or a pre-existing CachedLanguageName).
        public static bool HasGenuineTwProfile(RegistryKey userHiveRoot)
        {
            if (userHiveRoot == null) return false;
            try
            {
                using (RegistryKey upKey = userHiveRoot.OpenSubKey(@"Control Panel\International\User Profile", false))
                {
                    if (upKey == null) return false;
                    var twTags = new List<string>();
                    object rawLangs = upKey.GetValue("Languages", null);
                    if (rawLangs is string[])
                    {
                        foreach (string s in (string[])rawLangs)
                        {
                            if (IsTwFamilyLangTag(s) && !ContainsIgnoreCase(twTags, s)) twTags.Add(s);
                        }
                    }
                    else if (rawLangs is string && IsTwFamilyLangTag((string)rawLangs))
                    {
                        twTags.Add((string)rawLangs);
                    }
                    foreach (string twName in twTags)
                    {
                        using (RegistryKey twSub = upKey.OpenSubKey(twName, false))
                        {
                            if (twSub != null)
                            {
                                if (HasNonKeyKeyTipValues(twSub)) return true;
                                string cachedName = twSub.GetValue("CachedLanguageName", "") as string;
                                if (!string.IsNullOrWhiteSpace(cachedName)) return true;
                            }
                        }
                        string mirrorPath = @"Software\Microsoft\Windows\CurrentVersion\Control Panel\International\User Profile\" + twName;
                        using (RegistryKey mirrorSub = userHiveRoot.OpenSubKey(mirrorPath, false))
                        {
                            if (HasNonKeyKeyTipValues(mirrorSub)) return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        // Prunes a phantom zh-Hant-TW profile synthesized by Windows input.dll!InstallLayoutOrTip("0404:...", 0)
        // when an active HK-family profile already owns KeyKey's 0x0404 TIP (TransientLangId = 0x0404).
        // Inspects BOTH primary and mirrored TW subkeys BEFORE deleting anything, strictly preserving standalone
        // zh-Hant-TW users and any genuine TW profile with other TIPs or a pre-teardown CachedLanguageName.
        public static bool PruneSynthesizedDuplicateTwProfile(RegistryKey userHiveRoot, bool hadGenuineTwBefore = false)
        {
            if (userHiveRoot == null) return false;
            try
            {
                using (RegistryKey upKey = userHiveRoot.OpenSubKey(@"Control Panel\International\User Profile", true))
                {
                    if (upKey == null) return false;

                    var languages = new List<string>();
                    object rawLangs = upKey.GetValue("Languages", null);
                    if (rawLangs is string[])
                    {
                        foreach (string s in (string[])rawLangs)
                        {
                            if (!string.IsNullOrWhiteSpace(s)) languages.Add(s);
                        }
                    }
                    else if (rawLangs is string && !string.IsNullOrWhiteSpace((string)rawLangs))
                    {
                        languages.Add((string)rawLangs);
                    }

                    string activeHkSub = null;
                    foreach (string l in languages)
                    {
                        if (IsHkFamilyLangTag(l))
                        {
                            activeHkSub = l;
                            break;
                        }
                    }
                    if (string.IsNullOrEmpty(activeHkSub))
                    {
                        return false;
                    }

                    bool hkOwnsTip = false;
                    using (RegistryKey hkSub = upKey.OpenSubKey(activeHkSub, false))
                    {
                        if (hkSub != null && hkSub.GetValue(TipId, null) != null)
                        {
                            hkOwnsTip = true;
                        }
                    }
                    if (!hkOwnsTip)
                    {
                        return false;
                    }

                    var candidateTwNames = new List<string>();
                    foreach (string subName in upKey.GetSubKeyNames())
                    {
                        if (IsTwFamilyLangTag(subName) && !ContainsIgnoreCase(candidateTwNames, subName))
                        {
                            candidateTwNames.Add(subName);
                        }
                    }
                    foreach (string l in languages)
                    {
                        if (IsTwFamilyLangTag(l) && !ContainsIgnoreCase(candidateTwNames, l))
                        {
                            candidateTwNames.Add(l);
                        }
                    }
                    if (candidateTwNames.Count == 0)
                    {
                        return false;
                    }

                    var prunedTwNames = new List<string>();
                    foreach (string twName in candidateTwNames)
                    {
                        bool canPrune = true;
                        string mirrorPath = @"Software\Microsoft\Windows\CurrentVersion\Control Panel\International\User Profile\" + twName;

                        using (RegistryKey twSub = upKey.OpenSubKey(twName, false))
                        {
                            if (twSub != null)
                            {
                                bool hasOtherTip = HasNonKeyKeyTipValues(twSub);
                                string cachedName = twSub.GetValue("CachedLanguageName", "") as string;
                                if (hasOtherTip || (hadGenuineTwBefore && !string.IsNullOrWhiteSpace(cachedName)))
                                {
                                    canPrune = false;
                                }
                            }
                        }

                        if (canPrune)
                        {
                            using (RegistryKey mirrorSub = userHiveRoot.OpenSubKey(mirrorPath, false))
                            {
                                if (HasNonKeyKeyTipValues(mirrorSub))
                                {
                                    canPrune = false;
                                }
                            }
                        }

                        if (!canPrune)
                        {
                            continue;
                        }

                        try { upKey.DeleteSubKeyTree(twName, false); } catch { }
                        try { userHiveRoot.DeleteSubKeyTree(mirrorPath, false); } catch { }
                        prunedTwNames.Add(twName);
                    }

                    if (prunedTwNames.Count == 0)
                    {
                        return false;
                    }

                    var filtered = new List<string>();
                    foreach (string l in languages)
                    {
                        if (!ContainsIgnoreCase(prunedTwNames, l))
                        {
                            filtered.Add(l);
                        }
                    }
                    if (filtered.Count >= 1 && filtered.Count < languages.Count)
                    {
                        upKey.SetValue("Languages", filtered.ToArray(), RegistryValueKind.MultiString);
                    }
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static void EnsureCanonicalTipEnabledInTsf()
        {
            RunSta(() =>
            {
                object rawMgr = null;
                try
                {
                    Type comType = Type.GetTypeFromCLSID(ClsidTfInputProcessorProfiles, false);
                    if (comType == null) return;
                    rawMgr = Activator.CreateInstance(comType);
                    var profMgr = rawMgr as ITfInputProcessorProfileMgr;
                    Guid clsid = ClsidKeyKeyTextService;
                    Guid guidProfile = GuidKeyKeyProfile;
                    bool alreadyEnabled = false;
                    if (profMgr != null)
                    {
                        TF_INPUTPROCESSORPROFILE prof;
                        if (profMgr.GetProfile(TfProfileTypeInputProcessor, 0x0404, ref clsid, ref guidProfile, IntPtr.Zero, out prof) == 0 &&
                            (prof.dwFlags & TfIppFlagEnabled) != 0)
                        {
                            alreadyEnabled = true;
                        }
                    }
                    if (!alreadyEnabled)
                    {
                        var profiles = rawMgr as ITfInputProcessorProfiles;
                        if (profiles != null)
                        {
                            profiles.EnableLanguageProfile(ref clsid, 0x0404, ref guidProfile, 1);
                        }
                    }
                }
                catch { }
                finally
                {
                    if (rawMgr != null) { try { Marshal.ReleaseComObject(rawMgr); } catch { } }
                }
            });
        }

        // Canonical SSOT additive TIP enablement for both current interactive user and loaded foreign SIDs.
        public static bool EnableKeyKeyTipForUser(
            string resolvedSid,
            bool isCurrentUser,
            string userKeyKeyDir = null,
            TipSessionSnapshot preSnap = null)
        {
            if (isCurrentUser)
            {
                bool hadGenuineTwBefore = (preSnap != null && preSnap.HadGenuineTwProfile) ||
                                          HasGenuineTwProfile(Registry.CurrentUser);
                string priorLangTag = DetectActiveTraditionalChineseLang(Registry.CurrentUser);
                if (string.IsNullOrWhiteSpace(priorLangTag) && preSnap != null && !string.IsNullOrWhiteSpace(preSnap.PreferredLangTag))
                {
                    priorLangTag = preSnap.PreferredLangTag;
                }
                TipSessionSnapshot snap = null;
                try
                {
                    snap = ReleaseActiveKeyKeyTipWithSnapshot(LegacyTipIdHk, TipId, userKeyKeyDir, preSnap);
                }
                catch { }
                if (snap != null && snap.HadGenuineTwProfile)
                {
                    hadGenuineTwBefore = true;
                }

                if (snap != null && snap.ReleaseTimedOut)
                {
                    return false;
                }

                if (string.IsNullOrWhiteSpace(priorLangTag) && snap != null && !string.IsNullOrWhiteSpace(snap.PreferredLangTag))
                {
                    priorLangTag = snap.PreferredLangTag;
                }

                bool hadLegacy0C04 = (snap != null && snap.HadHkTip);
                if (string.IsNullOrWhiteSpace(priorLangTag) && hadLegacy0C04)
                {
                    priorLangTag = "zh-Hant-HK";
                }
                bool addedZhHk = false;
                bool hiveHadLegacy = false;
                PrepareUserProfileHiveForAdditive0404(Registry.CurrentUser, out hiveHadLegacy, out addedZhHk, priorLangTag);
                if (hiveHadLegacy) hadLegacy0C04 = true;

                if (hadLegacy0C04)
                {
                    InstallLayoutOrTipSafe(LegacyTipIdHk, IlotUninstall);
                    // Re-ensure Languages + TransientLangId = 0x0404 + TipId in case ILOT_UNINSTALL cleared zh-Hant-HK.
                    bool unusedLegacy;
                    bool unusedAdded;
                    string restoreTag = !string.IsNullOrWhiteSpace(priorLangTag) ? priorLangTag : "zh-Hant-HK";
                    PrepareUserProfileHiveForAdditive0404(Registry.CurrentUser, out unusedLegacy, out unusedAdded, restoreTag);
                }

                bool nativeOk = InstallLayoutOrTipSafe(TipId, 0);
                if (nativeOk)
                {
                    PruneSynthesizedDuplicateTwProfile(Registry.CurrentUser, hadGenuineTwBefore);
                    EnsureCanonicalTipEnabledInTsf();
                    if (snap != null && snap.ActiveLangId != 0)
                    {
                        try { ReactivateKeyKeyTip(0x0404); } catch { }
                    }
                }
                return nativeOk;
            }

            if (string.IsNullOrWhiteSpace(resolvedSid))
            {
                return false;
            }

            using (RegistryKey userHive = Registry.Users.OpenSubKey(resolvedSid, true))
            {
                if (userHive == null)
                {
                    throw new InvalidOperationException(
                        "Cannot enable KeyKey TIP ('" + TipId + "') for user SID '" + resolvedSid +
                        "' because registry hive HKEY_USERS\\" + resolvedSid +
                        " is not loaded. Sign in as that user and re-run installation.");
                }

                bool foreignHadGenuineTwBefore = HasGenuineTwProfile(userHive);
                string priorLangTag = DetectActiveTraditionalChineseLang(userHive);
                var subsWithTipBefore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var origTransientLangIds = new Dictionary<string, KeyValuePair<object, RegistryValueKind>>(StringComparer.OrdinalIgnoreCase);
                var subsWithoutTransientBefore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var subsWithoutCachedLangNameBefore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool hadLanguagesValBefore = false;
                RegistryValueKind origLanguagesKind = RegistryValueKind.MultiString;
                string[] origLanguages = null;
                string origImo = null;
                bool hadImoBefore = false;
                bool hadZhHkSubBefore = false;
                bool hadAddedMarkerBefore = false;
                object origAddedMarker = null;
                var origLegacyEntries = new List<KeyValuePair<string, KeyValuePair<string, object>>>();

                using (RegistryKey stateCheck = userHive.OpenSubKey(@"Software\KeyKeyWin", false))
                {
                    if (stateCheck != null)
                    {
                        origAddedMarker = stateCheck.GetValue("AddedZhHkLanguageEntry", null);
                        hadAddedMarkerBefore = (origAddedMarker != null);
                    }
                }
                using (RegistryKey upCheck = userHive.OpenSubKey(@"Control Panel\International\User Profile", false))
                {
                    if (upCheck != null)
                    {
                        object rawLangsBefore = upCheck.GetValue("Languages", null);
                        if (rawLangsBefore is string[])
                        {
                            hadLanguagesValBefore = true;
                            origLanguagesKind = upCheck.GetValueKind("Languages");
                            origLanguages = (string[])rawLangsBefore;
                        }
                        else if (rawLangsBefore is string)
                        {
                            hadLanguagesValBefore = true;
                            origLanguagesKind = upCheck.GetValueKind("Languages");
                            origLanguages = new string[] { (string)rawLangsBefore };
                        }
                        object rawImoBefore = upCheck.GetValue("InputMethodOverride", null);
                        if (rawImoBefore is string)
                        {
                            hadImoBefore = true;
                            origImo = (string)rawImoBefore;
                        }
                        foreach (string subName in upCheck.GetSubKeyNames())
                        {
                            if (string.Equals(subName, "zh-Hant-HK", StringComparison.OrdinalIgnoreCase))
                            {
                                hadZhHkSubBefore = true;
                            }
                            if (!IsHkFamilyLangTag(subName) && !IsTwFamilyLangTag(subName)) continue;
                            using (RegistryKey sub = upCheck.OpenSubKey(subName, false))
                            {
                                if (sub == null) continue;
                                if (sub.GetValue(TipId, null) != null)
                                {
                                    subsWithTipBefore.Add(subName);
                                }
                                object rawTrans = sub.GetValue("TransientLangId", null);
                                if (rawTrans != null)
                                {
                                    origTransientLangIds[subName] = new KeyValuePair<object, RegistryValueKind>(
                                        rawTrans, sub.GetValueKind("TransientLangId"));
                                }
                                else
                                {
                                    subsWithoutTransientBefore.Add(subName);
                                }
                                if (sub.GetValue("CachedLanguageName", null) == null)
                                {
                                    subsWithoutCachedLangNameBefore.Add(subName);
                                }
                                foreach (string valName in sub.GetValueNames())
                                {
                                    if (ContainsKeyKeyOrExperimentalClsid(valName) &&
                                        !string.Equals(valName, TipId, StringComparison.OrdinalIgnoreCase))
                                    {
                                        origLegacyEntries.Add(new KeyValuePair<string, KeyValuePair<string, object>>(
                                            subName, new KeyValuePair<string, object>(valName, sub.GetValue(valName, 1))));
                                    }
                                }
                            }
                        }
                    }
                }

                bool hadLegacy0C04 = false;
                bool addedZhHk = false;
                bool uninstalledLegacy0C04 = false;

                Func<string> rollbackForeignHive = () =>
                {
                    string rollbackNote = "";
                    try
                    {
                        using (RegistryKey upRollback = userHive.OpenSubKey(@"Control Panel\International\User Profile", true))
                        {
                            if (upRollback != null)
                            {
                                foreach (string subName in upRollback.GetSubKeyNames())
                                {
                                    if (!IsHkFamilyLangTag(subName) && !IsTwFamilyLangTag(subName)) continue;
                                    using (RegistryKey sub = upRollback.OpenSubKey(subName, true))
                                    {
                                        if (sub == null) continue;
                                        if (!subsWithTipBefore.Contains(subName))
                                        {
                                            sub.DeleteValue(TipId, false);
                                        }
                                        KeyValuePair<object, RegistryValueKind> savedTrans;
                                        if (origTransientLangIds.TryGetValue(subName, out savedTrans))
                                        {
                                            sub.SetValue("TransientLangId", savedTrans.Key, savedTrans.Value);
                                        }
                                        else if (subsWithoutTransientBefore.Contains(subName))
                                        {
                                            sub.DeleteValue("TransientLangId", false);
                                        }
                                        if (subsWithoutCachedLangNameBefore.Contains(subName))
                                        {
                                            sub.DeleteValue("CachedLanguageName", false);
                                        }
                                    }
                                }
                                if (hadLanguagesValBefore)
                                {
                                    if (origLanguagesKind == RegistryValueKind.String || origLanguagesKind == RegistryValueKind.ExpandString)
                                    {
                                        string singleLang = (origLanguages != null && origLanguages.Length > 0) ? origLanguages[0] : "";
                                        upRollback.SetValue("Languages", singleLang, origLanguagesKind);
                                    }
                                    else
                                    {
                                        upRollback.SetValue("Languages", origLanguages ?? new string[0], origLanguagesKind);
                                    }
                                }
                                else
                                {
                                    upRollback.DeleteValue("Languages", false);
                                }
                                if (!hadZhHkSubBefore)
                                {
                                    try { upRollback.DeleteSubKeyTree("zh-Hant-HK", false); } catch { }
                                }
                                if (hadImoBefore)
                                {
                                    upRollback.SetValue("InputMethodOverride", origImo, RegistryValueKind.String);
                                }
                                else
                                {
                                    upRollback.DeleteValue("InputMethodOverride", false);
                                }
                                foreach (KeyValuePair<string, KeyValuePair<string, object>> leg in origLegacyEntries)
                                {
                                    using (RegistryKey sub = upRollback.CreateSubKey(leg.Key))
                                    {
                                        if (sub != null)
                                        {
                                            sub.SetValue(leg.Value.Key, leg.Value.Value ?? 1, RegistryValueKind.DWord);
                                        }
                                    }
                                }
                            }
                        }
                        using (RegistryKey stateRollback = userHive.OpenSubKey(@"Software\KeyKeyWin", true))
                        {
                            if (stateRollback != null)
                            {
                                if (hadAddedMarkerBefore)
                                {
                                    stateRollback.SetValue("AddedZhHkLanguageEntry", origAddedMarker, RegistryValueKind.DWord);
                                }
                                else
                                {
                                    stateRollback.DeleteValue("AddedZhHkLanguageEntry", false);
                                }
                            }
                        }
                        if (uninstalledLegacy0C04)
                        {
                            bool legRestored = InstallLayoutOrTipUserRegSafe(resolvedSid, LegacyTipIdHk, IlotNoApplyToCurrentSession);
                            if (!legRestored)
                            {
                                rollbackNote = " Restoring legacy 0C04 KeyKey profile also failed.";
                            }
                        }
                    }
                    catch (Exception rbEx)
                    {
                        rollbackNote = " Rollback error: " + rbEx.Message;
                    }
                    return rollbackNote;
                };

                bool nativeUserOk = false;
                try
                {
                    PrepareUserProfileHiveForAdditive0404(userHive, out hadLegacy0C04, out addedZhHk, priorLangTag);

                    if (hadLegacy0C04)
                    {
                        uninstalledLegacy0C04 = true;
                        InstallLayoutOrTipUserRegSafe(resolvedSid, LegacyTipIdHk, IlotUninstall | IlotNoApplyToCurrentSession);
                        bool unusedLegacy;
                        bool unusedAdded;
                        string restoreTag = !string.IsNullOrWhiteSpace(priorLangTag) ? priorLangTag : "zh-Hant-HK";
                        PrepareUserProfileHiveForAdditive0404(userHive, out unusedLegacy, out unusedAdded, restoreTag);
                    }

                    nativeUserOk = InstallLayoutOrTipUserRegSafe(resolvedSid, TipId, IlotNoApplyToCurrentSession);
                    if (nativeUserOk)
                    {
                        PruneSynthesizedDuplicateTwProfile(userHive, foreignHadGenuineTwBefore);
                    }
                }
                catch (Exception mutEx)
                {
                    string rollbackNote = rollbackForeignHive();
                    throw new InvalidOperationException(
                        "Failed while preparing/enabling KeyKey TIP ('" + TipId + "') for user SID '" + resolvedSid +
                        "': " + mutEx.Message + rollbackNote,
                        mutEx);
                }

                if (!nativeUserOk)
                {
                    string rollbackNote = rollbackForeignHive();
                    throw new InvalidOperationException(
                        "Failed to enable KeyKey TIP ('" + TipId + "') for user SID '" + resolvedSid +
                        "' via InstallLayoutOrTipUserReg." + rollbackNote +
                        " Sign in as that user and add KeyKey in Settings > Time & language > Language & region.");
                }
                return true;
            }
        }

        public static void ReactivateKeyKeyTip(ushort langId)
        {
            RunSta(() =>
            {
                object rawMgr = null;
                try
                {
                    Type comType = Type.GetTypeFromCLSID(ClsidTfInputProcessorProfiles, false);
                    if (comType != null)
                    {
                        rawMgr = Activator.CreateInstance(comType);
                        var profMgr = rawMgr as ITfInputProcessorProfileMgr;
                        if (profMgr != null)
                        {
                            Guid clsid = ClsidKeyKeyTextService;
                            Guid guidProfile = GuidKeyKeyProfile;
                            profMgr.ActivateProfile(
                                TfProfileTypeInputProcessor,
                                langId,
                                ref clsid,
                                ref guidProfile,
                                IntPtr.Zero,
                                TfIppmfForSession | TfIppmfEnableProfile);
                        }
                    }
                }
                catch { }
                finally
                {
                    if (rawMgr != null) { try { Marshal.ReleaseComObject(rawMgr); } catch { } }
                }
            });
        }

        public static DirectorySecurity BuildAdminOnlyDirectorySecurity()
        {
            return BuildAdminOnlyDirectorySecurity(false);
        }

        public static DirectorySecurity BuildAdminOnlyDirectorySecurity(bool includeExplicitOwner)
        {
            var sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(true, false);
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            if (includeExplicitOwner)
            {
                bool isSystem = false;
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    if (id != null && id.User != null && id.User.Equals(system))
                    {
                        isSystem = true;
                    }
                }
                sec.SetOwner(isSystem ? system : admins);
            }
            sec.AddAccessRule(new FileSystemAccessRule(
                admins,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(
                system,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
            return sec;
        }

        private static bool TryCreateNewDirectoryWithSecurity(string dirPath, DirectorySecurity security, out int win32Error)
        {
            win32Error = 0;
            byte[] sdBytes = security.GetSecurityDescriptorBinaryForm();
            IntPtr pSd = Marshal.AllocHGlobal(sdBytes.Length);
            try
            {
                Marshal.Copy(sdBytes, 0, pSd, sdBytes.Length);
                var sa = new SECURITY_ATTRIBUTES
                {
                    nLength = Marshal.SizeOf(typeof(SECURITY_ATTRIBUTES)),
                    lpSecurityDescriptor = pSd,
                    bInheritHandle = 0
                };
                if (!CreateDirectoryW(dirPath, ref sa))
                {
                    win32Error = Marshal.GetLastWin32Error();
                    return false;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(pSd);
            }

            if ((File.GetAttributes(dirPath) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Newly created directory is unexpectedly a reparse point: " + dirPath);
            }
            return true;
        }

        // Atomically creates a brand-new directory via Win32 CreateDirectoryW with the supplied
        // SECURITY_DESCRIPTOR. Unlike Directory.CreateDirectory(path, ds), CreateDirectoryW fails
        // with ERROR_ALREADY_EXISTS (183) if an unprivileged user pre-created or planted a junction
        // at dirPath, eliminating pre-creation TOCTOU in %ProgramData%.
        public static void CreateNewDirectoryWithSecurity(string dirPath, DirectorySecurity security)
        {
            if (string.IsNullOrWhiteSpace(dirPath))
            {
                throw new ArgumentException("Directory path must not be empty.", "dirPath");
            }
            if (security == null)
            {
                throw new ArgumentNullException("security");
            }
            int err;
            if (!TryCreateNewDirectoryWithSecurity(dirPath, security, out err))
            {
                throw new IOException("CreateDirectoryW failed for '" + dirPath + "' (Win32 " + err + ").");
            }
        }

        public static void CreateAdminOnlyDirectory(string dirPath)
        {
            if (string.IsNullOrWhiteSpace(dirPath))
            {
                throw new ArgumentException("Directory path must not be empty.", "dirPath");
            }
            if (IsCurrentProcessElevatedAdminOrSystem())
            {
                int err;
                if (TryCreateNewDirectoryWithSecurity(dirPath, BuildAdminOnlyDirectorySecurity(true), out err))
                {
                    return;
                }
                if (err != 1307 /*ERROR_INVALID_OWNER*/)
                {
                    throw new IOException("CreateDirectoryW failed for '" + dirPath + "' (Win32 " + err + ").");
                }
            }
            CreateNewDirectoryWithSecurity(dirPath, BuildAdminOnlyDirectorySecurity(false));
        }

        // Canonical Win32 CommandLineToArgvW argument quoter (handles spaces, embedded quotes, and
        // trailing backslashes like C:\KeyKey\ without escaping the closing quote).
        public static string QuoteCommandLineArg(string val)
        {
            if (string.IsNullOrEmpty(val)) return "\"\"";
            var sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            for (int i = 0; i < val.Length; ++i)
            {
                char ch = val[i];
                if (ch == '\\')
                {
                    backslashes++;
                }
                else if (ch == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                }
                else
                {
                    if (backslashes > 0)
                    {
                        sb.Append('\\', backslashes);
                        backslashes = 0;
                    }
                    sb.Append(ch);
                }
            }
            if (backslashes > 0)
            {
                sb.Append('\\', backslashes * 2);
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
