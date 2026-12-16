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

        private static readonly Guid ClsidTfInputProcessorProfiles = new Guid("33C53A50-F456-4884-B049-85FD643ECFED");
        private static readonly Guid ClsidKeyKeyTextService = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C101");
        private static readonly Guid GuidKeyKeyProfile = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C102");
        private static readonly Guid GuidTfcatTipKeyboard = new Guid("34745C63-B2F0-4784-8B67-5E12C8701A31");

        private const uint TfProfileTypeInputProcessor = 0x0001;
        private const uint TfRipFlagFreeUnusedLibraries = 0x00000001;
        private const uint TfIppmfForSession = 0x20000000;
        private const uint TfIppmfEnableProfile = 0x00000001;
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

        [DllImport("input.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool InstallLayoutOrTipUserReg(
            string pszUserReg,
            string pszSystemReg,
            string pszSoftwareReg,
            string psz,
            uint dwFlags);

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
                    // Derive HadHkTip/HadTwTip strictly from HKCU\Control Panel\International\User Profile
                    // + GetActiveProfile (Registrar.cpp registers only 0x0404 with bEnabledByDefault=FALSE,
                    // while pre-v1.0.4 upgrades may still hold legacy 0C04 entries in HKCU).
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

                            if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                            try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0C04, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
                            if (Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) != 0) return;
                            try { profMgr.DeactivateProfile(TfProfileTypeInputProcessor, 0x0404, ref clsid, ref guidProfile, IntPtr.Zero, TfIppmfForSession); } catch { }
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

                        if (profMgr != null && Interlocked.CompareExchange(ref fallbackClaimed, 0, 0) == 0)
                        {
                            try { profMgr.ReleaseInputProcessor(ref clsid, TfRipFlagFreeUnusedLibraries); } catch { }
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
                    imo.StartsWith("0C04:", StringComparison.OrdinalIgnoreCase) &&
                    imo.IndexOf(TipClsidStr, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    upKey.SetValue("InputMethodOverride", TipId, RegistryValueKind.String);
                    hadLegacy0C04 = true;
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

                // Sweep legacy 0C04:{CLSID} values from ALL HK/TW subkeys (including unlisted residuals).
                string legacyOwnedHkSub = null;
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
                            if (valName.StartsWith("0C04:", StringComparison.OrdinalIgnoreCase) &&
                                valName.IndexOf(TipClsidStr, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                langSub.DeleteValue(valName, false);
                                hadLegacy0C04 = true;
                                if (isHk && legacyOwnedHkSub == null) legacyOwnedHkSub = subName;
                            }
                        }
                    }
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
                    // Restore a saved HK-family tag if ILOT_UNINSTALL removed zh-Hant-HK even when zh-Hant-TW remained.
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
                    // Restore the exact pre-release zh-TW tag if ILOT_UNINSTALL removed it.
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

                        // Preserve existing TIP order if already present; otherwise append at maxOrder + 1
                        // so built-in MS Quick (=1) and modded XP Quick (=2) retain their exact positions.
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

        // Canonical SSOT additive TIP enablement for both current interactive user and loaded foreign SIDs.
        public static bool EnableKeyKeyTipForUser(
            string resolvedSid,
            bool isCurrentUser,
            string userKeyKeyDir = null,
            TipSessionSnapshot preSnap = null)
        {
            if (isCurrentUser)
            {
                string priorLangTag = DetectActiveTraditionalChineseLang(Registry.CurrentUser);
                TipSessionSnapshot snap = null;
                try
                {
                    snap = ReleaseActiveKeyKeyTipWithSnapshot(LegacyTipIdHk, TipId, userKeyKeyDir, preSnap);
                }
                catch { }

                if (snap != null && snap.ReleaseTimedOut)
                {
                    return false;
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
                if (nativeOk && snap != null && snap.ActiveLangId != 0)
                {
                    try { ReactivateKeyKeyTip(0x0404); } catch { }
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

                string priorLangTag = DetectActiveTraditionalChineseLang(userHive);
                var subsWithTipBefore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool hadLanguagesValBefore = false;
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
                            origLanguages = (string[])rawLangsBefore;
                        }
                        else if (rawLangsBefore is string)
                        {
                            hadLanguagesValBefore = true;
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
                                foreach (string valName in sub.GetValueNames())
                                {
                                    if (valName.StartsWith("0C04:", StringComparison.OrdinalIgnoreCase) &&
                                        valName.IndexOf(TipClsidStr, StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        origLegacyEntries.Add(new KeyValuePair<string, KeyValuePair<string, object>>(
                                            subName, new KeyValuePair<string, object>(valName, sub.GetValue(valName, 1))));
                                    }
                                }
                            }
                        }
                    }
                }
                bool hadLegacy0C04;
                bool addedZhHk;
                PrepareUserProfileHiveForAdditive0404(userHive, out hadLegacy0C04, out addedZhHk, priorLangTag);

                if (hadLegacy0C04)
                {
                    InstallLayoutOrTipUserRegSafe(resolvedSid, LegacyTipIdHk, IlotUninstall | IlotNoApplyToCurrentSession);
                    bool unusedLegacy;
                    bool unusedAdded;
                    string restoreTag = !string.IsNullOrWhiteSpace(priorLangTag) ? priorLangTag : "zh-Hant-HK";
                    PrepareUserProfileHiveForAdditive0404(userHive, out unusedLegacy, out unusedAdded, restoreTag);
                }

                bool nativeUserOk = InstallLayoutOrTipUserRegSafe(resolvedSid, TipId, IlotNoApplyToCurrentSession);
                if (!nativeUserOk)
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
                                    if (subsWithTipBefore.Contains(subName)) continue;
                                    using (RegistryKey sub = upRollback.OpenSubKey(subName, true))
                                    {
                                        if (sub != null) sub.DeleteValue(TipId, false);
                                    }
                                }
                                if (hadLanguagesValBefore)
                                {
                                    upRollback.SetValue("Languages", origLanguages ?? new string[0], RegistryValueKind.MultiString);
                                }
                                else if (addedZhHk)
                                {
                                    upRollback.DeleteValue("Languages", false);
                                }
                                if (addedZhHk && !hadZhHkSubBefore)
                                {
                                    try { upRollback.DeleteSubKeyTree("zh-Hant-HK", false); } catch { }
                                }
                                if (hadImoBefore)
                                {
                                    upRollback.SetValue("InputMethodOverride", origImo, RegistryValueKind.String);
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
                        if (hadLegacy0C04)
                        {
                            bool legRestored = InstallLayoutOrTipUserRegSafe(resolvedSid, LegacyTipIdHk, IlotNoApplyToCurrentSession);
                            if (!legRestored)
                            {
                                rollbackNote = " Restoring the prior 0x0C04 profile also failed.";
                            }
                        }
                    }
                    catch (Exception rbEx)
                    {
                        rollbackNote = " Rollback error: " + rbEx.Message;
                    }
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
