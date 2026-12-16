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
    }

    public static class TsfHotSwapInterop
    {
        public const string TipClsidStr = "{B87C6A12-3D49-4B7E-9A51-7F2B4E91C101}";
        public const string TipProfileGuidStr = "{B87C6A12-3D49-4B7E-9A51-7F2B4E91C102}";
        public const string TipIdHk = "0C04:" + TipClsidStr + TipProfileGuidStr;
        public const string TipIdTw = "0404:" + TipClsidStr + TipProfileGuidStr;
        public const string EvictRuntimeEventName = @"Local\KeyKeyWin_EvictRuntimeEvent";
        public const string EvictActiveMarkerFileName = ".keykey_evict_active";

        private static readonly Guid ClsidTfInputProcessorProfiles = new Guid("33C53A50-F456-4884-B049-85FD643ECFED");
        private static readonly Guid ClsidKeyKeyTextService = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C101");
        private static readonly Guid GuidKeyKeyProfile = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C102");
        private static readonly Guid GuidTfcatTipKeyboard = new Guid("34745C63-B2F0-4784-8B67-5E12C8701A31");

        private const uint TfProfileTypeInputProcessor = 0x0001;
        private const uint TfRipFlagFreeUnusedLibraries = 0x00000001;
        private const uint TfIppmfForSession = 0x20000000;
        private const uint TfIppmfEnableProfile = 0x00000001;
        private const uint IlotUninstall = 0x00000001;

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

        [StructLayout(LayoutKind.Sequential)]
        private struct SECURITY_ATTRIBUTES
        {
            public int nLength;
            public IntPtr lpSecurityDescriptor;
            public int bInheritHandle;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern bool CreateDirectoryW(string lpPathName, ref SECURITY_ATTRIBUTES lpSecurityAttributes);

        [DllImport("input.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool InstallLayoutOrTip(string psz, uint dwFlags);

        public static bool InstallLayoutOrTipSafe(string tipId, uint dwFlags)
        {
            if (string.IsNullOrWhiteSpace(tipId)) return false;
            try
            {
                return InstallLayoutOrTip(tipId, dwFlags);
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
            // Grant Authenticated Users Synchronize | Modify so Over-the-Shoulder UAC standard users
            // and separate admin accounts in the same interactive session can synchronize and signal.
            evSec.AddAccessRule(new EventWaitHandleAccessRule(
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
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
                                if (valName.IndexOf(TipClsidStr, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    if (isHk) snap.HadHkTip = true;
                                    if (isTw) snap.HadTwTip = true;
                                    break;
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
                    // Deliberately do NOT query profMgr.GetProfile(..., 0x0C04/0x0404) for TF_IPP_FLAG_ENABLED:
                    // Registrar.cpp registers both profiles with bEnabledByDefault=TRUE in HKLM, so msctf.dll
                    // reports both enabled immediately after regsvr32 even on a fresh install, which would
                    // falsely install duplicate zh-HK + zh-TW KeyKey entries. HadHkTip/HadTwTip therefore
                    // come strictly from HKCU\Control Panel\International\User Profile + GetActiveProfile.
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
        // BEFORE UAC elevation (WITHOUT calling ILOT_UNINSTALL), so:
        //   1. If UAC is approved, prior runtime-* DLLs are already unlocked for immediate cleanup.
        //   2. If UAC is cancelled or fails, RestorePreEvictedSession() cleanly restores active KeyKey.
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
                        try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0C04, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                        try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0404, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                        try { profMgr.ReleaseInputProcessor(ref clsid, TfRipFlagFreeUnusedLibraries); } catch { }
                    }
                    catch { }
                    finally
                    {
                        if (rawMgr != null) { try { Marshal.ReleaseComObject(rawMgr); } catch { } }
                    }
                });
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
                HadTwTip = priorSnapshot != null && priorSnapshot.HadTwTip
            };
            ProbeUserProfileRegistry(merged);

            int activeLang = merged.ActiveLangId;
            EventWaitHandle evictEvent = null;
            string markerPath = null;
            try
            {
                BeginEvictionSignal(userKeyKeyDir, out evictEvent, out markerPath);

                object hotSwapGate = new object();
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

                        bool workerGateTaken = false;
                        try
                        {
                            Monitor.TryEnter(hotSwapGate, 1000, ref workerGateTaken);
                            if (!workerGateTaken || Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0)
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

                                if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                                try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0C04, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                                if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                                try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0404, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                            }

                            if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                            if (Interlocked.CompareExchange(ref tipHkUninstalled, 1, 0) == 0)
                            {
                                try { InstallLayoutOrTip(tipIdHk, IlotUninstall); } catch { }
                            }

                            if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                            if (Interlocked.CompareExchange(ref tipTwUninstalled, 1, 0) == 0)
                            {
                                try { InstallLayoutOrTip(tipIdTw, IlotUninstall); } catch { }
                            }

                            if (profMgr != null && Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) == 0)
                            {
                                try { profMgr.ReleaseInputProcessor(ref clsid, TfRipFlagFreeUnusedLibraries); } catch { }
                            }
                        }
                        finally
                        {
                            if (workerGateTaken)
                            {
                                Monitor.Exit(hotSwapGate);
                            }
                        }
                    }
                    catch { }
                    finally
                    {
                        if (rawMgr != null) { try { Marshal.ReleaseComObject(rawMgr); } catch { } }
                    }
                });

                Interlocked.Exchange(ref fallbackClaimed, 1);
                bool fallbackGateTaken = false;
                try
                {
                    Monitor.TryEnter(hotSwapGate, 1000, ref fallbackGateTaken);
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
                }
                finally
                {
                    if (fallbackGateTaken)
                    {
                        Monitor.Exit(hotSwapGate);
                    }
                }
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

        public static void FlushUninstalledTipFromLiveSession(string tipIdHk, string tipIdTw, string userKeyKeyDir = null)
        {
            ReleaseActiveKeyKeyTipWithSnapshot(tipIdHk, tipIdTw, userKeyKeyDir, null);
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
            var sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(true, false);
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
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
                    int err = Marshal.GetLastWin32Error();
                    throw new IOException("CreateDirectoryW failed for '" + dirPath + "' (Win32 " + err + ").");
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
        }

        public static void CreateAdminOnlyDirectory(string dirPath)
        {
            CreateNewDirectoryWithSecurity(dirPath, BuildAdminOnlyDirectorySecurity());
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
