<#
.SYNOPSIS
    Installs and registers KeyKey for Windows 11 (x64 & x86 TSF TIP).
.DESCRIPTION
    Copies KeyKeyWin binaries and KeyKeyLexicon.klm into Program Files\KeyKeyWin,
    configures ALL APPLICATION PACKAGES (AppContainer) ACLs on %APPDATA%\KeyKey
    so UWP / WinUI 3 / Start Menu / Edge / New Notepad share preferences and user phrases,
    registers both 64-bit and 32-bit TSF COM servers via regsvr32, and creates a Start Menu shortcut.
#>
[CmdletBinding()]
param(
    [string]$InstallDir = "$env:ProgramFiles\KeyKeyWin",
    [switch]$NoElevate,
    [string]$TargetUserSid = "",
    [string]$TargetUserAppData = "",
    [switch]$SkipLanguageListUpdate
)

$ErrorActionPreference = "Stop"

$tipClsid = "{B87C6A12-3D49-4B7E-9A51-7F2B4E91C101}"
$tipProfileGuid = "{B87C6A12-3D49-4B7E-9A51-7F2B4E91C102}"
$tipIdHk = "0C04:$tipClsid$tipProfileGuid"
$tipIdTw = "0404:$tipClsid$tipProfileGuid"

if (-not ("KeyKeyWinNative.InputTipInterop" -as [type])) {
    Add-Type -Namespace "KeyKeyWinNative" -Name "InputTipInterop" -MemberDefinition @"
[System.Runtime.InteropServices.DllImport("input.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
public static extern bool InstallLayoutOrTip(string psz, uint dwFlags);

[System.Runtime.InteropServices.DllImport("input.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
public static extern bool InstallLayoutOrTipUserReg(
    string pszUserReg,
    string pszSystemReg,
    string pszSoftwareReg,
    string psz,
    uint dwFlags);
"@
}

if (-not ("KeyKeyWinNative.TsfHotSwapInterop" -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace KeyKeyWinNative
{
    public static class TsfHotSwapInterop
    {
        private static readonly Guid ClsidTfInputProcessorProfiles = new Guid("33C53A50-F456-4884-B049-85FD643ECFED");
        private static readonly Guid ClsidKeyKeyTextService = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C101");
        private static readonly Guid GuidKeyKeyProfile = new Guid("B87C6A12-3D49-4B7E-9A51-7F2B4E91C102");
        private static readonly Guid GuidTfcatTipKeyboard = new Guid("34745C63-B2F0-4784-8B67-5E12C8701A31");

        private const uint TfProfileTypeInputProcessor = 0x0001;
        private const uint TfRipFlagFreeUnusedLibraries = 0x00000001;
        private const uint TfIppmfForSession = 0x20000000;
        private const uint TfIppmfEnableProfile = 0x00000001;
        private const uint IlotUninstall = 0x00000001;

        [StructLayout(LayoutKind.Sequential)]
        private struct TF_INPUTPROCESSORPROFILE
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

        [ComImport]
        [Guid("71C6E74C-0F28-11D8-A82A-00065B84435C")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITfInputProcessorProfileMgr
        {
            [PreserveSig] int ActivateProfile(uint dwProfileType, ushort langid, ref Guid clsid, ref Guid guidProfile, IntPtr hkl, uint dwFlags);
            [PreserveSig] int DeactivateProfile(uint dwProfileType, ushort langid, ref Guid clsid, ref Guid guidProfile, IntPtr hkl, uint dwFlags);
            [PreserveSig] int GetProfile(uint dwProfileType, ushort langid, ref Guid clsid, ref Guid guidProfile, IntPtr hkl, out TF_INPUTPROCESSORPROFILE pProfile);
            [PreserveSig] int EnumProfiles(ushort langid, out IntPtr ppEnum);
            [PreserveSig] int ReleaseInputProcessor(ref Guid rclsid, uint dwFlags);
            [PreserveSig] int RegisterProfile(ref Guid rclsid, ushort langid, ref Guid guidProfile, [MarshalAs(UnmanagedType.LPWStr)] string pchDesc, uint cchDesc, [MarshalAs(UnmanagedType.LPWStr)] string pchIconFile, uint cchFile, uint uIconIndex, IntPtr hklsubstitute, uint dwPreferredLayout, int bEnabledByDefault, uint dwFlags);
            [PreserveSig] int UnregisterProfile(ref Guid rclsid, ushort langid, ref Guid guidProfile, uint dwFlags);
            [PreserveSig] int GetActiveProfile(ref Guid catid, out TF_INPUTPROCESSORPROFILE pProfile);
        }

        [DllImport("input.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool InstallLayoutOrTip(string psz, uint dwFlags);

        private static void RunSta(Action action)
        {
            Thread t = new Thread(() => { try { action(); } catch { } });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join(5000);
        }

        // Returns 0 if KeyKey was not active, or the active LANGID (0x0C04 / 0x0404) if it was active.
        public static int ReleaseActiveKeyKeyTip(string tipIdHk, string tipIdTw)
        {
            int activeLang = 0;
            EventWaitHandle evictEvent = null;
            try
            {
                try
                {
                    var evSec = new EventWaitHandleSecurity();
                    var curUser = WindowsIdentity.GetCurrent().User;
                    if (curUser != null)
                    {
                        evSec.AddAccessRule(new EventWaitHandleAccessRule(
                            curUser, EventWaitHandleRights.FullControl, AccessControlType.Allow));
                    }
                    evSec.AddAccessRule(new EventWaitHandleAccessRule(
                        new SecurityIdentifier("S-1-15-2-1"), EventWaitHandleRights.Synchronize, AccessControlType.Allow));
                    bool createdNew;
                    evictEvent = new EventWaitHandle(
                        true, EventResetMode.ManualReset, @"Local\KeyKeyWin_EvictRuntimeEvent", out createdNew, evSec);
                    evictEvent.Set();
                }
                catch
                {
                    try
                    {
                        evictEvent = new EventWaitHandle(
                            true, EventResetMode.ManualReset, @"Local\KeyKeyWin_EvictRuntimeEvent");
                        evictEvent.Set();
                    }
                    catch { }
                }

                object hotSwapGate = new object();
                int fallbackClaimed = 0;
                int tipHkUninstalled = 0;
                int tipTwUninstalled = 0;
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
                                    Interlocked.Exchange(ref activeLang, detectedLang);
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
            }
            finally
            {
                if (evictEvent != null)
                {
                    try { evictEvent.Reset(); } catch { }
                    try { evictEvent.Dispose(); } catch { }
                }
            }
            return Interlocked.CompareExchange(ref activeLang, 0, 0);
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
    }
}
"@
}

function Resolve-RoamingAppDataForSid {
    param(
        [string]$Sid
    )
    if ([string]::IsNullOrWhiteSpace($Sid)) {
        return $null
    }

    $callerTokenSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $isSameSid = [string]::Equals($Sid, $callerTokenSid, [StringComparison]::OrdinalIgnoreCase)
    $userScopedVars = if ($isSameSid) {
        @('USERPROFILE', 'APPDATA', 'LOCALAPPDATA', 'HOME', 'TEMP', 'TMP')
    } else {
        @('USERPROFILE', 'APPDATA', 'LOCALAPPDATA', 'HOME', 'HOMEDRIVE', 'HOMEPATH', 'USERNAME', 'TEMP', 'TMP')
    }
    $rawProfilePath = $null
    $hklm64 = $null
    $profRegKey = $null
    try {
        $hklm64 = [Microsoft.Win32.RegistryKey]::OpenBaseKey(
            [Microsoft.Win32.RegistryHive]::LocalMachine,
            [Microsoft.Win32.RegistryView]::Registry64)
        $profRegKey = $hklm64.OpenSubKey("SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\$Sid", $false)
        if ($profRegKey) {
            $rawProfilePath = [string]$profRegKey.GetValue(
                "ProfileImagePath", $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        }
    } finally {
        if ($profRegKey) { $profRegKey.Dispose() }
        if ($hklm64) { $hklm64.Dispose() }
    }
    if ([string]::IsNullOrWhiteSpace($rawProfilePath)) {
        return $null
    }

    $expandedProfile = [regex]::Replace(
        $rawProfilePath,
        '%([^%]+)%',
        [System.Text.RegularExpressions.MatchEvaluator]{
            param($m)
            $varName = $m.Groups[1].Value
            if ($userScopedVars -contains $varName.ToUpperInvariant()) {
                return $m.Value
            }
            $val = [Environment]::GetEnvironmentVariable($varName)
            if ($null -ne $val) { return $val }
            return $m.Value
        }
    )
    if ([string]::IsNullOrWhiteSpace($expandedProfile) -or
        ($expandedProfile -match '%') -or
        ($expandedProfile -notmatch '^([A-Za-z]:[\\/]|\\\\[^\\/])')) {
        return $null
    }

    $candidateAppData = $null
    $usfRegKey = [Microsoft.Win32.Registry]::Users.OpenSubKey(
        "$Sid\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", $false)
    if ($null -eq $usfRegKey -and $isSameSid) {
        $usfRegKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey(
            "Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", $false)
    }
    try {
        if ($usfRegKey) {
            $rawAppData = [string]$usfRegKey.GetValue(
                "AppData", $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            if (-not [string]::IsNullOrWhiteSpace($rawAppData)) {
                $expandedAppData = [regex]::Replace(
                    $rawAppData,
                    '%([^%]+)%',
                    [System.Text.RegularExpressions.MatchEvaluator]{
                        param($m)
                        $varName = $m.Groups[1].Value
                        if ([string]::Equals($varName, 'USERPROFILE', [StringComparison]::OrdinalIgnoreCase)) {
                            return $expandedProfile
                        }
                        if ($userScopedVars -contains $varName.ToUpperInvariant()) {
                            return $m.Value
                        }
                        $val = [Environment]::GetEnvironmentVariable($varName)
                        if ($null -ne $val) { return $val }
                        return $m.Value
                    }
                )
                if (-not [string]::IsNullOrWhiteSpace($expandedAppData) -and
                    ($expandedAppData -notmatch '%') -and
                    ($expandedAppData -match '^([A-Za-z]:[\\/]|\\\\[^\\/])') -and
                    (Test-Path -LiteralPath $expandedAppData)) {
                    $candidateAppData = $expandedAppData
                }
            }
        }
    } finally {
        if ($usfRegKey) { $usfRegKey.Dispose() }
    }

    if ([string]::IsNullOrWhiteSpace($candidateAppData)) {
        $fallbackAppData = Join-Path $expandedProfile "AppData\Roaming"
        if (Test-Path -LiteralPath $fallbackAppData) {
            $candidateAppData = $fallbackAppData
        }
    }
    return $candidateAppData
}

function Resolve-TargetUserContext {
    param(
        [string]$RequestedSid,
        [string]$RequestedAppData
    )
    $currentSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value

    if (-not [string]::IsNullOrWhiteSpace($RequestedSid)) {
        if (-not [string]::IsNullOrWhiteSpace($RequestedAppData)) {
            return [pscustomobject]@{
                CurrentSid = $currentSid
                Sid        = $RequestedSid
                AppData    = $RequestedAppData
            }
        }
        if ([string]::Equals($RequestedSid, $currentSid, [StringComparison]::OrdinalIgnoreCase)) {
            $canonicalCurrentAppData = Resolve-RoamingAppDataForSid -Sid $currentSid
            return [pscustomobject]@{
                CurrentSid = $currentSid
                Sid        = $currentSid
                AppData    = $(if (-not [string]::IsNullOrWhiteSpace($canonicalCurrentAppData)) { $canonicalCurrentAppData } else { $env:APPDATA })
            }
        }
        $resolvedForeignAppData = Resolve-RoamingAppDataForSid -Sid $RequestedSid
        if ([string]::IsNullOrWhiteSpace($resolvedForeignAppData)) {
            throw "Cannot resolve Roaming AppData directory for TargetUserSid '$RequestedSid'. Supply -TargetUserAppData explicitly."
        }
        return [pscustomobject]@{
            CurrentSid = $currentSid
            Sid        = $RequestedSid
            AppData    = $resolvedForeignAppData
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($RequestedAppData)) {
        return [pscustomobject]@{
            CurrentSid = $currentSid
            Sid        = $currentSid
            AppData    = $RequestedAppData
        }
    }

    $resolvedSid = $currentSid
    $canonicalCurrentAppData = Resolve-RoamingAppDataForSid -Sid $currentSid
    $resolvedAppData = if (-not [string]::IsNullOrWhiteSpace($canonicalCurrentAppData)) { $canonicalCurrentAppData } else { $env:APPDATA }

    try {
        $mySessionId = [System.Diagnostics.Process]::GetCurrentProcess().SessionId
        $explorer = Get-CimInstance Win32_Process -Filter "Name='explorer.exe' AND SessionId=$mySessionId" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($explorer) {
            $owner = Invoke-CimMethod -InputObject $explorer -MethodName GetOwnerSid -ErrorAction SilentlyContinue
            if ($owner -and -not [string]::IsNullOrWhiteSpace($owner.Sid) -and $owner.Sid -ne $currentSid) {
                $candidateAppData = Resolve-RoamingAppDataForSid -Sid $owner.Sid
                if (-not [string]::IsNullOrWhiteSpace($candidateAppData)) {
                    $resolvedSid = $owner.Sid
                    $resolvedAppData = $candidateAppData
                }
            }
        }
    } catch {
        # Fall back to the current process token when desktop shell probing is unavailable.
    }

    return [pscustomobject]@{
        CurrentSid = $currentSid
        Sid        = $resolvedSid
        AppData    = $resolvedAppData
    }
}

function Enable-KeyKeyUserTip {
    param(
        [string]$ResolvedSid
    )
    $currentSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    if ([string]::Equals($currentSid, $ResolvedSid, [StringComparison]::OrdinalIgnoreCase)) {
        $prevActiveLang = 0
        try {
            $prevActiveLang = [KeyKeyWinNative.TsfHotSwapInterop]::ReleaseActiveKeyKeyTip($tipIdHk, $tipIdTw)
        } catch { }

        $stateKey = "HKCU:\Software\KeyKeyWin"
        $existingMarker = $null
        if (Test-Path $stateKey) {
            $props = Get-ItemProperty -Path $stateKey -Name "AddedZhHkLanguageEntry" -ErrorAction SilentlyContinue
            if ($props -and $null -ne $props.AddedZhHkLanguageEntry) {
                $existingMarker = [int]$props.AddedZhHkLanguageEntry
            }
        }

        $targetTipId = $tipIdHk
        if (Get-Command Get-WinUserLanguageList -ErrorAction SilentlyContinue) {
            $langList = Get-WinUserLanguageList
            $zhHk = $langList | Where-Object { $_.LanguageTag -match '^zh-(Hant-)?(HK|MO)$' } | Select-Object -First 1
            $zhTw = $langList | Where-Object { $_.LanguageTag -match '^zh-(Hant-)?TW$' } | Select-Object -First 1
            if ($null -ne $zhHk) {
                $targetTipId = $tipIdHk
                if ($null -eq $existingMarker) {
                    New-Item -Path $stateKey -Force | Out-Null
                    Set-ItemProperty -Path $stateKey -Name "AddedZhHkLanguageEntry" -Type DWord -Value 0
                }
                $already = $zhHk.InputMethodTips | Where-Object {
                    [string]::Equals($_, $tipIdHk, [StringComparison]::OrdinalIgnoreCase)
                }
                if (-not $already) {
                    $zhHk.InputMethodTips.Add($tipIdHk)
                }
            } elseif ($null -ne $zhTw) {
                $targetTipId = $tipIdTw
                if ($null -eq $existingMarker) {
                    New-Item -Path $stateKey -Force | Out-Null
                    Set-ItemProperty -Path $stateKey -Name "AddedZhHkLanguageEntry" -Type DWord -Value 0
                }
                $already = $zhTw.InputMethodTips | Where-Object {
                    [string]::Equals($_, $tipIdTw, [StringComparison]::OrdinalIgnoreCase)
                }
                if (-not $already) {
                    $zhTw.InputMethodTips.Add($tipIdTw)
                }
            } else {
                $targetTipId = $tipIdHk
                if ($null -eq $existingMarker) {
                    New-Item -Path $stateKey -Force | Out-Null
                    Set-ItemProperty -Path $stateKey -Name "AddedZhHkLanguageEntry" -Type DWord -Value 1
                }
                $newZh = (New-WinUserLanguageList -Language 'zh-HK')[0]
                $newZh.InputMethodTips.Clear()
                $newZh.InputMethodTips.Add($tipIdHk)
                $langList.Add($newZh)
            }
            Set-WinUserLanguageList -LanguageList $langList -Force -WarningAction SilentlyContinue
        }
        $nativeOk = [KeyKeyWinNative.InputTipInterop]::InstallLayoutOrTip($targetTipId, 0)
        if (-not $nativeOk) {
            Write-Warning "[Install-KeyKeyWin] input.dll!InstallLayoutOrTip returned FALSE for '$targetTipId'; WinUserLanguageList entry was still updated."
        }
        if ($prevActiveLang -gt 0) {
            try {
                [KeyKeyWinNative.TsfHotSwapInterop]::ReactivateKeyKeyTip([uint16]$prevActiveLang)
            } catch { }
        }
    } elseif (-not [string]::IsNullOrWhiteSpace($ResolvedSid)) {
        if (-not (Test-Path "Registry::HKEY_USERS\$ResolvedSid")) {
            throw "[Install-KeyKeyWin] Cannot enable KeyKey TIP ('$tipIdHk') for user SID '$ResolvedSid' because registry hive HKEY_USERS\$ResolvedSid is not loaded. Sign in as that user and re-run Install-KeyKeyWin.ps1."
        }
        $userHive = "Registry::HKEY_USERS\$ResolvedSid"
        $stateKey = "$userHive\Software\KeyKeyWin"
        $existingMarker = $null
        if (Test-Path $stateKey) {
            $props = Get-ItemProperty -Path $stateKey -Name "AddedZhHkLanguageEntry" -ErrorAction SilentlyContinue
            if ($props -and $null -ne $props.AddedZhHkLanguageEntry) {
                $existingMarker = [int]$props.AddedZhHkLanguageEntry
            }
        }
        $profileRoot = "$userHive\Control Panel\International\User Profile"
        $hadZhHk = (Test-Path "$profileRoot\zh-HK") -or (Test-Path "$profileRoot\zh-Hant-HK") -or (Test-Path "$profileRoot\zh-MO") -or (Test-Path "$profileRoot\zh-Hant-MO")
        $hadZhTw = (Test-Path "$profileRoot\zh-TW") -or (Test-Path "$profileRoot\zh-Hant-TW")
        $targetTipId = if ($hadZhHk -or (-not $hadZhTw)) { $tipIdHk } else { $tipIdTw }
        if ($null -eq $existingMarker) {
            New-Item -Path $stateKey -Force | Out-Null
            Set-ItemProperty -Path $stateKey -Name "AddedZhHkLanguageEntry" -Type DWord -Value ($(if ($hadZhHk -or $hadZhTw) { 0 } else { 1 }))
        }
        # input.dll!InstallLayoutOrTipUserReg expects bare hive-relative subkeys: <SID> under HKEY_USERS and SYSTEM/SOFTWARE under HKLM.
        # ILOT_NOAPPLYTOCURRENTSESSION (0x20) writes to the target user hive without mutating the elevated admin session.
        $nativeUserOk = [KeyKeyWinNative.InputTipInterop]::InstallLayoutOrTipUserReg($ResolvedSid, "SYSTEM", "SOFTWARE", $targetTipId, 0x00000020)
        if (-not $nativeUserOk) {
            throw "[Install-KeyKeyWin] Failed to enable KeyKey TIP ('$targetTipId') for user SID '$ResolvedSid' via InstallLayoutOrTipUserReg. Sign in as that user and add KeyKey in Settings > Time & language > Language & region, or re-run Install-KeyKeyWin.ps1 from that user's session."
        }
    }
}

if (-not [string]::IsNullOrWhiteSpace($InstallDir)) {
    $InstallDir = [System.IO.Path]::GetFullPath($InstallDir)
    if ($InstallDir.Length -gt 3) {
        $InstallDir = $InstallDir.TrimEnd('\', '/')
    }
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    if ($NoElevate) {
        throw "Administrator privileges are required to register Windows 11 TSF DLLs into HKCR/Program Files."
    }
    $callerSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $hasExplicitSid = -not [string]::IsNullOrWhiteSpace($TargetUserSid)
    $hasExplicitAppData = -not [string]::IsNullOrWhiteSpace($TargetUserAppData)
    $effectiveSid = if ($hasExplicitSid) { $TargetUserSid } else { $callerSid }
    $parentOwnsTarget = [string]::Equals($effectiveSid, $callerSid, [StringComparison]::OrdinalIgnoreCase)

    Write-Host "[Install-KeyKeyWin] Requesting Administrator elevation via UAC..."
    $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -InstallDir `"$InstallDir`" -TargetUserSid `"$effectiveSid`""
    if ($hasExplicitAppData) {
        $argList += " -TargetUserAppData `"$TargetUserAppData`""
    } elseif ($parentOwnsTarget) {
        $callerCanonicalAppData = Resolve-RoamingAppDataForSid -Sid $callerSid
        $effectiveCallerAppData = if (-not [string]::IsNullOrWhiteSpace($callerCanonicalAppData)) { $callerCanonicalAppData } else { $env:APPDATA }
        $argList += " -TargetUserAppData `"$effectiveCallerAppData`""
    }
    if ($SkipLanguageListUpdate -or $parentOwnsTarget) {
        $argList += " -SkipLanguageListUpdate"
    }
    $elevated = Start-Process -FilePath "powershell.exe" -Verb RunAs -ArgumentList $argList -Wait -PassThru
    if ($elevated.ExitCode -ne 0) {
        exit $elevated.ExitCode
    }
    if (-not $SkipLanguageListUpdate -and $parentOwnsTarget) {
        Enable-KeyKeyUserTip -ResolvedSid $effectiveSid
    }
    exit 0
}

$sourceDir = $PSScriptRoot
$required = @(
    "KeyKeyTSF64.dll",
    "KeyKeyTSF32.dll",
    "KeyKeyPhraseHelper.dll",
    "KeyKeyPreferences.exe",
    "Databases\KeyKeyLexicon.klm",
    "Uninstall-KeyKeyWin.ps1",
    "LICENSE.txt",
    "THIRD_PARTY_NOTICES.md"
)
foreach ($rel in $required) {
    $fullRel = Join-Path $sourceDir $rel
    if (-not (Test-Path $fullRel) -or ((Get-Item $fullRel).Length -le 0)) {
        throw "Missing or empty package file: $rel in $sourceDir"
    }
}

$uninstKey = "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\KeyKeyWin"
$prevRuntimeDir = $null
$prevDll64 = $null
$prevDll32 = $null
$existingCinSnapshot = @{}
$hklm64ReadUninst = $null
$uninstRegRead = $null
try {
    $hklm64ReadUninst = [Microsoft.Win32.RegistryKey]::OpenBaseKey(
        [Microsoft.Win32.RegistryHive]::LocalMachine,
        [Microsoft.Win32.RegistryView]::Registry64)
    $uninstRegRead = $hklm64ReadUninst.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Uninstall\KeyKeyWin", $false)
    if ($uninstRegRead) {
        $activeRt = [string]$uninstRegRead.GetValue("ActiveRuntimeDir", "")
        if (-not [string]::IsNullOrWhiteSpace($activeRt)) {
            $prevRuntimeDir = $activeRt
            $cand64 = Join-Path $prevRuntimeDir "KeyKeyTSF64.dll"
            $cand32 = Join-Path $prevRuntimeDir "KeyKeyTSF32.dll"
            if (Test-Path $cand64) { $prevDll64 = $cand64 }
            if (Test-Path $cand32) { $prevDll32 = $cand32 }
        }
        $noExpand = [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames
        foreach ($pair in @(
            @("PreviousCinSnapshotCaptured", "Captured", $true),
            @("PreviousCinKeyExisted", "KeyExisted", $true),
            @("PreviousCinProgId", "ProgId", $false),
            @("PreviousCinHadContentType", "HadContentType", $true),
            @("PreviousCinContentType", "ContentType", $false),
            @("PreviousCinContentTypeKind", "ContentTypeKind", $true),
            @("PreviousCinHadPerceivedType", "HadPerceivedType", $true),
            @("PreviousCinPerceivedType", "PerceivedType", $false),
            @("PreviousCinPerceivedTypeKind", "PerceivedTypeKind", $true),
            @("PreviousCinOpenWithExisted", "OpenWithExisted", $true)
        )) {
            $rawVal = $uninstRegRead.GetValue($pair[0], $null, $noExpand)
            if ($null -ne $rawVal) {
                $existingCinSnapshot[$pair[1]] = if ($pair[2]) { [int]$rawVal } else { [string]$rawVal }
            }
        }
    }
} finally {
    if ($uninstRegRead) { $uninstRegRead.Dispose() }
    if ($hklm64ReadUninst) { $hklm64ReadUninst.Dispose() }
}

# Use a versioned runtime folder inside InstallDir so upgrading never collides with DLLs locked by open apps.
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$runtimeDir = Join-Path $InstallDir "runtime-$stamp"
if (Test-Path $runtimeDir) {
    $runtimeDir = "$runtimeDir-$PID"
}
New-Item -ItemType Directory -Path (Join-Path $runtimeDir "Databases") -Force | Out-Null

Copy-Item (Join-Path $sourceDir "KeyKeyTSF64.dll") -Destination $runtimeDir -Force
Copy-Item (Join-Path $sourceDir "KeyKeyTSF32.dll") -Destination $runtimeDir -Force
Copy-Item (Join-Path $sourceDir "KeyKeyPhraseHelper.dll") -Destination $runtimeDir -Force
Copy-Item (Join-Path $sourceDir "KeyKeyPreferences.exe") -Destination $runtimeDir -Force
if (Test-Path (Join-Path $sourceDir "Databases\KeyKey.db")) {
    Copy-Item (Join-Path $sourceDir "Databases\KeyKey.db") -Destination (Join-Path $runtimeDir "Databases\KeyKey.db") -Force
}
Copy-Item (Join-Path $sourceDir "Databases\KeyKeyLexicon.klm") -Destination (Join-Path $runtimeDir "Databases\KeyKeyLexicon.klm") -Force
Copy-Item (Join-Path $sourceDir "LICENSE.txt") -Destination $runtimeDir -Force
Copy-Item (Join-Path $sourceDir "THIRD_PARTY_NOTICES.md") -Destination $runtimeDir -Force
# Pre-stage top-level uninstaller and legal notices before switching COM registration
# so copy failures leave the previous runtime active and registered.
Copy-Item (Join-Path $sourceDir "Uninstall-KeyKeyWin.ps1") -Destination $InstallDir -Force
if (Test-Path (Join-Path $sourceDir "KeyKeyUninstall.exe")) {
    Copy-Item (Join-Path $sourceDir "KeyKeyUninstall.exe") -Destination $InstallDir -Force
}
Copy-Item (Join-Path $sourceDir "LICENSE.txt") -Destination $InstallDir -Force
Copy-Item (Join-Path $sourceDir "THIRD_PARTY_NOTICES.md") -Destination $InstallDir -Force

# Grant Read+Execute on install tree to ALL APPLICATION PACKAGES (S-1-15-2-1) so Store/WinUI3/Edge apps can load the TSF DLL and KeyKeyLexicon.klm.
& icacls.exe $InstallDir /grant "*S-1-15-2-1:(OI)(CI)RX" /T /C /Q | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "icacls failed granting read/execute on '$InstallDir' (exit code $LASTEXITCODE)"
}

# Configure %APPDATA%\KeyKey ACLs before switching COM registration so any ACL failure leaves prior registration intact.
# Keep DataTables strictly read/execute-only so sandboxed apps cannot inject .cin tables.
function Initialize-KeyKeyUserDataPermissions {
    param(
        [Parameter(Mandatory = $true)]
        [string]$UserDataDir,
        [string]$TargetSid = "",
        [string]$CurrentSid = ""
    )
    $mandarinUserDir = Join-Path $UserDataDir "OVIMMandarinPackage"
    $dataTablesUserDir = Join-Path $UserDataDir "DataTables"
    New-Item -ItemType Directory -Path $mandarinUserDir -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $dataTablesUserDir "Generic") -Force | Out-Null

    if (-not [string]::IsNullOrWhiteSpace($TargetSid) -and
        -not [string]::Equals($TargetSid, $CurrentSid, [StringComparison]::OrdinalIgnoreCase)) {
        & icacls.exe $UserDataDir /grant "*${TargetSid}:(OI)(CI)F" /T /Q | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "icacls failed granting desktop user Full Control on '$UserDataDir' (exit code $LASTEXITCODE)"
        }
    }

    & icacls.exe $UserDataDir /remove "*S-1-15-2-1" /T /Q | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "icacls failed clearing existing AppContainer ACEs on '$UserDataDir' (exit code $LASTEXITCODE)"
    }
    & icacls.exe $UserDataDir /grant "*S-1-15-2-1:(OI)(CI)RX" "*S-1-15-2-1:(R,X,WD,DC)" "*S-1-15-2-1:(OI)(NP)(IO)M" /Q | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "icacls failed configuring narrowed root ACL on '$UserDataDir' (exit code $LASTEXITCODE)"
    }
    & icacls.exe $UserDataDir /setintegritylevel "(OI)(NP)L" /Q | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "icacls failed setting Low integrity level on '$UserDataDir' (exit code $LASTEXITCODE)"
    }
    Get-ChildItem -LiteralPath $UserDataDir -File -Force -ErrorAction Stop | ForEach-Object {
        & icacls.exe $_.FullName /setintegritylevel L /Q | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "icacls failed setting Low integrity level on root file '$($_.FullName)' (exit code $LASTEXITCODE)"
        }
    }
    & icacls.exe $dataTablesUserDir /setintegritylevel "(OI)(CI)M" /T /Q | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "icacls failed setting Medium integrity level on '$dataTablesUserDir' (exit code $LASTEXITCODE)"
    }
    Get-ChildItem -LiteralPath $dataTablesUserDir -Recurse -File -Force -ErrorAction Stop | ForEach-Object {
        & icacls.exe $_.FullName /setintegritylevel M /Q | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "icacls failed setting Medium integrity level on DataTables file '$($_.FullName)' (exit code $LASTEXITCODE)"
        }
    }
    & icacls.exe $mandarinUserDir /grant "*S-1-15-2-1:(OI)(CI)M" /Q | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "icacls failed configuring AppContainer Modify ACL on '$mandarinUserDir' (exit code $LASTEXITCODE)"
    }
    & icacls.exe $mandarinUserDir /setintegritylevel "(OI)(CI)L" /T /Q | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "icacls failed setting Low integrity level on '$mandarinUserDir' (exit code $LASTEXITCODE)"
    }
    # Windows icacls /setintegritylevel "(OI)(CI)L" /T silently skips preserved files that carry an explicit
    # Medium Mandatory Level:(NW) label after uninstall; lower every file under OVIMMandarinPackage explicitly.
    Get-ChildItem -LiteralPath $mandarinUserDir -Recurse -File -Force -ErrorAction Stop | ForEach-Object {
        & icacls.exe $_.FullName /setintegritylevel L /Q | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "icacls failed setting Low integrity level on user database file '$($_.FullName)' (exit code $LASTEXITCODE)"
        }
    }
}

function Ensure-SmartCantonesePlistDefaults {
    param([string]$UserDataDir)
    if ([string]::IsNullOrWhiteSpace($UserDataDir)) {
        return
    }
    try {
        New-Item -ItemType Directory -Path $UserDataDir -Force | Out-Null
        $plistPath = Join-Path $UserDataDir "com.keykeywin.KeyKey.SmartCantonese.plist"
        $doc = New-Object System.Xml.XmlDocument
        $doc.XmlResolver = $null
        $loaded = $false
        if (Test-Path -LiteralPath $plistPath) {
            try {
                $settings = New-Object System.Xml.XmlReaderSettings
                $settings.DtdProcessing = [System.Xml.DtdProcessing]::Ignore
                $settings.XmlResolver = $null
                $reader = [System.Xml.XmlReader]::Create($plistPath, $settings)
                try {
                    $doc.Load($reader)
                    $loaded = $true
                } finally {
                    $reader.Dispose()
                }
            } catch {
                $loaded = $false
            }
        }
        if (-not $loaded) {
            $doc.LoadXml('<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict></dict></plist>')
        }
        $dict = $doc.SelectSingleNode("/plist/dict")
        if ($null -eq $dict) {
            return
        }
        $hasUseSpace = $false
        $modified = (-not $loaded)
        $nodes = @($dict.ChildNodes)
        for ($i = 0; $i -lt $nodes.Count; $i++) {
            $n = $nodes[$i]
            if ($n.NodeType -eq [System.Xml.XmlNodeType]::Element -and $n.Name -eq "key") {
                if ($n.InnerText -eq "UseSpaceAsFirstCandidateSelectionKey") {
                    $hasUseSpace = $true
                } elseif ($n.InnerText -eq "ShowCandidateListWithSpace") {
                    $nextVal = $n.NextSibling
                    while ($nextVal -and $nextVal.NodeType -ne [System.Xml.XmlNodeType]::Element) {
                        $nextVal = $nextVal.NextSibling
                    }
                    if ($nextVal -and $nextVal.Name -ne "key") {
                        [void]$dict.RemoveChild($nextVal)
                    }
                    [void]$dict.RemoveChild($n)
                    $modified = $true
                }
            }
        }
        if (-not $hasUseSpace) {
            $k = $doc.CreateElement("key")
            $k.InnerText = "UseSpaceAsFirstCandidateSelectionKey"
            $v = $doc.CreateElement("string")
            $v.InnerText = "false"
            [void]$dict.AppendChild($k)
            [void]$dict.AppendChild($v)
            $modified = $true
        }
        if ($modified) {
            $tmpPath = "$plistPath.tmp.$PID"
            $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
            $ws = New-Object System.Xml.XmlWriterSettings
            $ws.Encoding = $utf8NoBom
            $ws.Indent = $true
            $ws.IndentChars = "`t"
            $writer = [System.Xml.XmlWriter]::Create($tmpPath, $ws)
            try {
                $doc.Save($writer)
            } finally {
                $writer.Dispose()
            }
            Move-Item -LiteralPath $tmpPath -Destination $plistPath -Force
        }
    } catch {
        Write-Warning "[Install-KeyKeyWin] Could not normalize SmartCantonese.plist defaults: $($_.Exception.Message)"
    }
}

$targetCtx = Resolve-TargetUserContext -RequestedSid $TargetUserSid -RequestedAppData $TargetUserAppData
$userDataDir = Join-Path $targetCtx.AppData "KeyKey"
Ensure-SmartCantonesePlistDefaults -UserDataDir $userDataDir
Initialize-KeyKeyUserDataPermissions -UserDataDir $userDataDir -TargetSid $targetCtx.Sid -CurrentSid $targetCtx.CurrentSid

# Register 64-bit and 32-bit (WOW64) TSF COM servers and verify InprocServer32 before switching active runtime.
$dll64 = Join-Path $runtimeDir "KeyKeyTSF64.dll"
$dll32 = Join-Path $runtimeDir "KeyKeyTSF32.dll"
$regsvr64 = Join-Path $env:SystemRoot "System32\regsvr32.exe"
$regsvr32 = Join-Path $env:SystemRoot "SysWOW64\regsvr32.exe"

function Test-RegisteredInprocServer {
    param(
        [Microsoft.Win32.RegistryView]$View,
        [string]$ExpectedPath
    )
    $root = $null
    $sub = $null
    try {
        $root = [Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]::ClassesRoot, $View)
        $sub = $root.OpenSubKey("CLSID\$tipClsid\InprocServer32", $false)
        if (-not $sub) {
            return $false
        }
        $actual = [string]$sub.GetValue("")
        return [string]::Equals($actual, $ExpectedPath, [StringComparison]::OrdinalIgnoreCase)
    } finally {
        if ($sub) { $sub.Dispose() }
        if ($root) { $root.Dispose() }
    }
}

try {
    Write-Host "[Install-KeyKeyWin] Registering 64-bit TSF TIP: $dll64"
    $p64 = Start-Process -FilePath $regsvr64 -ArgumentList "/s `"$dll64`"" -Wait -PassThru
    if ($p64.ExitCode -ne 0) {
        throw "regsvr32 (x64) failed with exit code $($p64.ExitCode)"
    }
    if (-not (Test-RegisteredInprocServer -View ([Microsoft.Win32.RegistryView]::Registry64) -ExpectedPath $dll64)) {
        throw "HKCR\CLSID\$tipClsid\InprocServer32 (x64) verification failed for '$dll64'"
    }

    if (Test-Path $regsvr32) {
        Write-Host "[Install-KeyKeyWin] Registering 32-bit (WOW64) TSF TIP: $dll32"
        $p32 = Start-Process -FilePath $regsvr32 -ArgumentList "/s `"$dll32`"" -Wait -PassThru
        if ($p32.ExitCode -ne 0) {
            throw "regsvr32 (x86) failed with exit code $($p32.ExitCode)"
        }
        if (-not (Test-RegisteredInprocServer -View ([Microsoft.Win32.RegistryView]::Registry32) -ExpectedPath $dll32)) {
            throw "HKCR\CLSID\$tipClsid\InprocServer32 (x86) verification failed for '$dll32'"
        }
    }
} catch {
    $regErr = $_
    Write-Warning "[Install-KeyKeyWin] TSF registration failed ($($regErr.Exception.Message)). Rolling back to previous runtime if present..."
    if ($prevDll64 -and (Test-Path $prevDll64)) {
        Start-Process -FilePath $regsvr64 -ArgumentList "/s `"$prevDll64`"" -Wait -PassThru | Out-Null
    }
    if ($prevDll32 -and (Test-Path $prevDll32) -and (Test-Path $regsvr32)) {
        Start-Process -FilePath $regsvr32 -ArgumentList "/s `"$prevDll32`"" -Wait -PassThru | Out-Null
    }
    if (Test-Path $runtimeDir) {
        Remove-Item -Path $runtimeDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    throw $regErr
}

# Create Start Menu shortcut for Preferences & Phrase Editor.
$prefExe = Join-Path $runtimeDir "KeyKeyPreferences.exe"
$startMenuDir = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\KeyKey"
New-Item -ItemType Directory -Path $startMenuDir -Force | Out-Null
$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut((Join-Path $startMenuDir "KeyKey Preferences.lnk"))
$shortcut.TargetPath = $prefExe
$shortcut.WorkingDirectory = $runtimeDir
$shortcut.IconLocation = "$prefExe,0"
$shortcut.Description = "KeyKey Preferences and User Phrase Editor (Windows 11)"
$shortcut.Save()

function Register-KeyKeyCinAssociation {
    param(
        [Parameter(Mandatory = $true)]
        [Microsoft.Win32.RegistryKey]$ClassesRoot,
        [Parameter(Mandatory = $true)]
        [string]$PrefExePath,
        [hashtable]$ExistingSnapshot = @{},
        [scriptblock]$OnBeforeMutate = $null
    )

    $snap = @{
        Captured          = 1
        KeyExisted        = 0
        ProgId            = ""
        HadContentType    = 0
        ContentType       = ""
        ContentTypeKind   = [int][Microsoft.Win32.RegistryValueKind]::String
        HadPerceivedType  = 0
        PerceivedType     = ""
        PerceivedTypeKind = [int][Microsoft.Win32.RegistryValueKind]::String
        OpenWithExisted   = 0
    }

    if ($ExistingSnapshot -and $ExistingSnapshot.ContainsKey("Captured") -and ([int]$ExistingSnapshot["Captured"] -eq 1)) {
        foreach ($k in @("KeyExisted", "ProgId", "HadContentType", "ContentType", "ContentTypeKind", "HadPerceivedType", "PerceivedType", "PerceivedTypeKind", "OpenWithExisted")) {
            if ($ExistingSnapshot.ContainsKey($k)) {
                $snap[$k] = $ExistingSnapshot[$k]
            }
        }
    } else {
        $priorProg = if ($ExistingSnapshot -and $ExistingSnapshot.ContainsKey("ProgId")) { [string]$ExistingSnapshot["ProgId"] } else { "" }
        $existingCinKey = $ClassesRoot.OpenSubKey(".cin", $false)
        if ($existingCinKey) {
            try {
                $noExpand = [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames
                $existingDefault = [string]$existingCinKey.GetValue("", "", $noExpand)
                $isAlreadyKeyKey = [string]::Equals($existingDefault, "KeyKeyWin.CinFile", [StringComparison]::OrdinalIgnoreCase)
                if ($isAlreadyKeyKey) {
                    $snap["ProgId"] = $priorProg
                    $snap["KeyExisted"] = if (-not [string]::IsNullOrWhiteSpace($priorProg)) { 1 } else { 0 }
                } else {
                    $snap["KeyExisted"] = 1
                    $snap["ProgId"] = if (-not [string]::IsNullOrWhiteSpace($existingDefault)) { $existingDefault } else { $priorProg }
                    $ctVal = $existingCinKey.GetValue("Content Type", $null, $noExpand)
                    if ($null -ne $ctVal) {
                        $snap["HadContentType"] = 1
                        $snap["ContentType"] = [string]$ctVal
                        $snap["ContentTypeKind"] = [int]$existingCinKey.GetValueKind("Content Type")
                    }
                    $ptVal = $existingCinKey.GetValue("PerceivedType", $null, $noExpand)
                    if ($null -ne $ptVal) {
                        $snap["HadPerceivedType"] = 1
                        $snap["PerceivedType"] = [string]$ptVal
                        $snap["PerceivedTypeKind"] = [int]$existingCinKey.GetValueKind("PerceivedType")
                    }
                    $owKey = $existingCinKey.OpenSubKey("OpenWithProgids", $false)
                    if ($owKey) {
                        try { $snap["OpenWithExisted"] = 1 } finally { $owKey.Dispose() }
                    }
                }
            } finally {
                $existingCinKey.Dispose()
            }
        } elseif (-not [string]::IsNullOrWhiteSpace($priorProg)) {
            $snap["KeyExisted"] = 1
            $snap["ProgId"] = $priorProg
        }
    }

    if ($null -ne $OnBeforeMutate) {
        & $OnBeforeMutate $snap
    }

    $progKey = $ClassesRoot.CreateSubKey("KeyKeyWin.CinFile")
    try {
        $progKey.SetValue("", "KeyKey Input Method Table")
        $progKey.SetValue("AlwaysShowExt", "")
        $iconKey = $progKey.CreateSubKey("DefaultIcon")
        try { $iconKey.SetValue("", "$PrefExePath,0") } finally { $iconKey.Dispose() }
        $cmdKey = $progKey.CreateSubKey("shell\open\command")
        try { $cmdKey.SetValue("", "`"$PrefExePath`" `"%1`"") } finally { $cmdKey.Dispose() }
    } finally {
        $progKey.Dispose()
    }

    $cinKey = $ClassesRoot.CreateSubKey(".cin")
    try {
        $cinKey.SetValue("", "KeyKeyWin.CinFile")
        $cinKey.SetValue("Content Type", "text/plain")
        $cinKey.SetValue("PerceivedType", "text")
        $owSub = $cinKey.CreateSubKey("OpenWithProgids")
        try { $owSub.SetValue("KeyKeyWin.CinFile", "") } finally { $owSub.Dispose() }
    } finally {
        $cinKey.Dispose()
    }

    return $snap
}

function Save-KeyKeyCinSnapshotToUninstallKey {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable]$Snapshot
    )
    $hklm64 = $null
    $uKey = $null
    try {
        $hklm64 = [Microsoft.Win32.RegistryKey]::OpenBaseKey(
            [Microsoft.Win32.RegistryHive]::LocalMachine,
            [Microsoft.Win32.RegistryView]::Registry64)
        $uKey = $hklm64.CreateSubKey("Software\Microsoft\Windows\CurrentVersion\Uninstall\KeyKeyWin")
        $uKey.SetValue("PreviousCinKeyExisted", [int]$Snapshot["KeyExisted"], [Microsoft.Win32.RegistryValueKind]::DWord)
        $uKey.SetValue("PreviousCinHadContentType", [int]$Snapshot["HadContentType"], [Microsoft.Win32.RegistryValueKind]::DWord)
        $uKey.SetValue("PreviousCinHadPerceivedType", [int]$Snapshot["HadPerceivedType"], [Microsoft.Win32.RegistryValueKind]::DWord)
        $uKey.SetValue("PreviousCinOpenWithExisted", [int]$Snapshot["OpenWithExisted"], [Microsoft.Win32.RegistryValueKind]::DWord)
        if (-not [string]::IsNullOrWhiteSpace([string]$Snapshot["ProgId"])) {
            $uKey.SetValue("PreviousCinProgId", [string]$Snapshot["ProgId"], [Microsoft.Win32.RegistryValueKind]::String)
        } else {
            $uKey.DeleteValue("PreviousCinProgId", $false)
        }
        if ([int]$Snapshot["HadContentType"] -eq 1) {
            $uKey.SetValue("PreviousCinContentType", [string]$Snapshot["ContentType"], [Microsoft.Win32.RegistryValueKind]::String)
            $uKey.SetValue("PreviousCinContentTypeKind", [int]$Snapshot["ContentTypeKind"], [Microsoft.Win32.RegistryValueKind]::DWord)
        } else {
            $uKey.DeleteValue("PreviousCinContentType", $false)
            $uKey.DeleteValue("PreviousCinContentTypeKind", $false)
        }
        if ([int]$Snapshot["HadPerceivedType"] -eq 1) {
            $uKey.SetValue("PreviousCinPerceivedType", [string]$Snapshot["PerceivedType"], [Microsoft.Win32.RegistryValueKind]::String)
            $uKey.SetValue("PreviousCinPerceivedTypeKind", [int]$Snapshot["PerceivedTypeKind"], [Microsoft.Win32.RegistryValueKind]::DWord)
        } else {
            $uKey.DeleteValue("PreviousCinPerceivedType", $false)
            $uKey.DeleteValue("PreviousCinPerceivedTypeKind", $false)
        }
        # Commit Captured=1 only AFTER every snapshot payload field is durable.
        $uKey.SetValue("PreviousCinSnapshotCaptured", [int]$Snapshot["Captured"], [Microsoft.Win32.RegistryValueKind]::DWord)
    } finally {
        if ($uKey) { $uKey.Dispose() }
        if ($hklm64) { $hklm64.Dispose() }
    }
}

# Register Windows Explorer .cin double-click association pointing to KeyKeyPreferences.exe "%1" via 64-bit HKLM.
# Persist the complete pre-install snapshot BEFORE modifying Software\Classes\.cin so interrupted installs never lose prior ProgId/metadata.
$cinSnapshot = $null
$hklm64ClassesRoot = $null
$classesSubKey = $null
try {
    $hklm64ClassesRoot = [Microsoft.Win32.RegistryKey]::OpenBaseKey(
        [Microsoft.Win32.RegistryHive]::LocalMachine,
        [Microsoft.Win32.RegistryView]::Registry64)
    $classesSubKey = $hklm64ClassesRoot.CreateSubKey("Software\Classes")
    $cinSnapshot = Register-KeyKeyCinAssociation `
        -ClassesRoot $classesSubKey `
        -PrefExePath $prefExe `
        -ExistingSnapshot $existingCinSnapshot `
        -OnBeforeMutate { param($s) Save-KeyKeyCinSnapshotToUninstallKey -Snapshot $s }
} finally {
    if ($classesSubKey) { $classesSubKey.Dispose() }
    if ($hklm64ClassesRoot) { $hklm64ClassesRoot.Dispose() }
}

if (-not ("KeyKeyWinNative.ShellAssocInterop" -as [type])) {
    Add-Type -Namespace "KeyKeyWinNative" -Name "ShellAssocInterop" -MemberDefinition @"
[System.Runtime.InteropServices.DllImport("shell32.dll")]
public static extern void SHChangeNotify(int wEventId, uint uFlags, System.IntPtr dwItem1, System.IntPtr dwItem2);
"@
}
[KeyKeyWinNative.ShellAssocInterop]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)

# Record complete Windows 11 Installed Apps metadata in HKLM only after both x64 and x86 registrations succeed.
$uninstallScript = Join-Path $InstallDir "Uninstall-KeyKeyWin.ps1"
$uninstallExe = Join-Path $InstallDir "KeyKeyUninstall.exe"
$runtimeBytes = (Get-ChildItem -LiteralPath $runtimeDir -Recurse -File -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
$estimatedSizeKb = [int][math]::Max(1, [math]::Ceiling($runtimeBytes / 1KB))
$uninstallCmd = if (Test-Path -LiteralPath $uninstallExe) {
    "`"$uninstallExe`""
} else {
    "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$uninstallScript`" -InstallDir `"$InstallDir`""
}
$quietUninstallCmd = if (Test-Path -LiteralPath $uninstallExe) {
    "`"$uninstallExe`" --quiet"
} else {
    "powershell.exe -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$uninstallScript`" -InstallDir `"$InstallDir`""
}

New-Item -Path $uninstKey -Force | Out-Null
Set-ItemProperty -Path $uninstKey -Name "DisplayName" -Value "KeyKey for Windows 11"
Set-ItemProperty -Path $uninstKey -Name "DisplayVersion" -Value "1.0.1"
Set-ItemProperty -Path $uninstKey -Name "Publisher" -Value "Keith Li"
Set-ItemProperty -Path $uninstKey -Name "DisplayIcon" -Value "$prefExe,0"
Set-ItemProperty -Path $uninstKey -Name "InstallLocation" -Value $InstallDir
Set-ItemProperty -Path $uninstKey -Name "InstallDate" -Value (Get-Date).ToString("yyyyMMdd")
Set-ItemProperty -Path $uninstKey -Name "EstimatedSize" -Type DWord -Value $estimatedSizeKb
Set-ItemProperty -Path $uninstKey -Name "NoModify" -Type DWord -Value 1
Set-ItemProperty -Path $uninstKey -Name "NoRepair" -Type DWord -Value 1
Set-ItemProperty -Path $uninstKey -Name "URLInfoAbout" -Value "https://github.com/keithligh/KeyKeyWin"
Set-ItemProperty -Path $uninstKey -Name "ActiveRuntimeDir" -Value $runtimeDir
Set-ItemProperty -Path $uninstKey -Name "UninstallString" -Value $uninstallCmd
Set-ItemProperty -Path $uninstKey -Name "QuietUninstallString" -Value $quietUninstallCmd
if ($cinSnapshot) {
    Save-KeyKeyCinSnapshotToUninstallKey -Snapshot $cinSnapshot
}

if (-not $SkipLanguageListUpdate) {
    Enable-KeyKeyUserTip -ResolvedSid $targetCtx.Sid
}

# Best-effort cleanup of completely unused retired runtime-* folders from prior upgrades so disk usage stays bounded.
# Never partially delete a runtime folder if any file inside is still open/mapped by a running app or Preferences instance.
function Test-RuntimeDirectoryUnused {
    param([string]$DirPath)
    if (-not (Test-Path -LiteralPath $DirPath)) {
        return $false
    }
    $files = Get-ChildItem -LiteralPath $DirPath -Recurse -File -ErrorAction SilentlyContinue
    foreach ($f in $files) {
        $stream = $null
        try {
            $stream = [System.IO.File]::Open(
                $f.FullName,
                [System.IO.FileMode]::Open,
                [System.IO.FileAccess]::ReadWrite,
                [System.IO.FileShare]::None)
        } catch {
            return $false
        } finally {
            if ($stream) { $stream.Dispose() }
        }
    }
    return $true
}

function Stop-InstalledKeyKeyPreferences {
    param([string]$RootInstallDir)
    if ([string]::IsNullOrWhiteSpace($RootInstallDir)) {
        return
    }
    $prefix = $RootInstallDir.TrimEnd('\', '/') + "\"
    Get-Process -Name "KeyKeyPreferences" -ErrorAction SilentlyContinue | ForEach-Object {
        $pPath = $null
        try { $pPath = $_.MainModule.FileName } catch { }
        if (-not [string]::IsNullOrWhiteSpace($pPath) -and
            $pPath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
            try {
                if ($_.CloseMainWindow()) {
                    [void]$_.WaitForExit(1500)
                }
                if (-not $_.HasExited) {
                    Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
                    [void]$_.WaitForExit(1000)
                }
            } catch { }
        }
    }
}

Stop-InstalledKeyKeyPreferences -RootInstallDir $InstallDir

Get-ChildItem -LiteralPath $InstallDir -Directory -Filter "runtime-*" -ErrorAction SilentlyContinue |
    Where-Object { -not [string]::Equals($_.FullName, $runtimeDir, [StringComparison]::OrdinalIgnoreCase) } |
    ForEach-Object {
        if (Test-RuntimeDirectoryUnused -DirPath $_.FullName) {
            Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

# Best-effort sweep of unlocked temporary pending-delete quarantine folders left by prior uninstalls.
try {
    $sysTemp = Join-Path $env:SystemRoot "Temp"
    if (Test-Path -LiteralPath $sysTemp) {
        Get-ChildItem -LiteralPath $sysTemp -Directory -Filter "KeyKeyWin-PendingDelete-*" -ErrorAction SilentlyContinue | ForEach-Object {
            foreach ($f in @(Get-ChildItem -LiteralPath $_.FullName -Recurse -File -Force -ErrorAction SilentlyContinue)) {
                try { [System.IO.File]::SetAttributes($f.FullName, [System.IO.FileAttributes]::Normal) } catch { }
                Remove-Item -LiteralPath $f.FullName -Force -ErrorAction SilentlyContinue
            }
            if (@(Get-ChildItem -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue).Count -eq 0) {
                Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
            }
        }
    }
} catch { }

Write-Host "[Install-KeyKeyWin] Installed successfully. Press Win+Space to select 'KeyKey'."
